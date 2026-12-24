using System.IO.Compression;
using System.Text.Json;
using Telegram.Bot;
using Telegram.Bot.Types;
using TelegramBot.Services;

namespace TelegramBot.Handlers;

internal class DownloadStickerSetMessageHandler : IUpdateHandler
{
    private readonly ITelegramBotClient _client;
    private readonly ILogger<DownloadStickerSetMessageHandler> _logger;
    private readonly MessageTemplateService _templates;

    public DownloadStickerSetMessageHandler(ITelegramBotClient client, MessageTemplateService templates, ILogger<DownloadStickerSetMessageHandler> logger)
    {
        _client = client;
        _logger = logger;
        _templates = templates;
    }

    private async Task DownloadStickers(StickerSet stickerSet, ZipArchive archive, IProgress<int> progress)
    {
        var stickerSetEntry = archive.CreateEntry("StickerSet.json");
        var stickerSetEntryStream = await stickerSetEntry.OpenAsync().ConfigureAwait(false);
        await using (stickerSetEntryStream.ConfigureAwait(false))
        {
            var typeInfo = JsonBotAPI.Options.GetTypeInfo(typeof(StickerSet));
            await JsonSerializer.SerializeAsync(stickerSetEntryStream, stickerSet, typeInfo).ConfigureAwait(false);
            await stickerSetEntryStream.FlushAsync().ConfigureAwait(false);
        }

        var thumbnail = stickerSet.Thumbnail;
        if (thumbnail is not null)
        {
            var fileInfo = await _client.GetFile(thumbnail.FileId).ConfigureAwait(false);
            var fileName = Path.GetFileName(fileInfo.FilePath) ?? "Thumbnail.webp";

            var thumbnailEntry = archive.CreateEntry(fileName);
            var thumbnailEntryStream = await thumbnailEntry.OpenAsync().ConfigureAwait(false);
            await using (thumbnailEntryStream.ConfigureAwait(false))
            {
                await _client.DownloadFile(fileInfo, thumbnailEntryStream).ConfigureAwait(false);
                await thumbnailEntryStream.FlushAsync().ConfigureAwait(false);
            }
        }

        var stickers = stickerSet.Stickers;
        for (int i = 0; i < stickers.Length; i++)
        {
            progress.Report(i);

            var sticker = stickerSet.Stickers[i];
            var fileInfo = await _client.GetFile(sticker.FileId).ConfigureAwait(false);
            var fileName = Path.GetFileName(fileInfo.FilePath) ?? $"{sticker.FileId}.webp";
            var stickerEntry = archive.CreateEntry(fileName);
            var stickerEntryStream = await stickerEntry.OpenAsync().ConfigureAwait(false);
            await using (stickerEntryStream.ConfigureAwait(false))
            {
                await _client.DownloadFile(fileInfo, stickerEntryStream).ConfigureAwait(false);
                await stickerEntryStream.FlushAsync().ConfigureAwait(false);
            }
        }

        progress.Report(stickers.Length);
    }

    private async Task<Message> ReportProgress(long chatId, int stickersCount, InnerProgress progress)
    {
        string GetProgressText(int current, int total) => _templates.Format("StickerDownloadProgress", match => match.Value switch
        {
            "{{current}}" => current.ToString(),
            "{{total}}" => total.ToString(),
            _ => match.Value
        });
        int value = 0;
        var message = await _client.SendMessage(chatId, GetProgressText(0, stickersCount)).ConfigureAwait(false);

        using (var timer = new PeriodicTimer(TimeSpan.FromSeconds(5)))
        {
            while (await timer.WaitForNextTickAsync().ConfigureAwait(false))
            {
                var newValue = progress.Value;
                if (newValue != value)
                {
                    value = newValue;
                    var newMessage = GetProgressText(value, stickersCount);
                    await _client.EditMessageText(chatId, message.MessageId, newMessage).ConfigureAwait(false);

                    if (value == stickersCount) break;
                }
            }
        }

        await _client.EditMessageText(chatId, message.MessageId, _templates.Get("StickerUploadProgress")).ConfigureAwait(false);
        return message;
    }

    public async ValueTask<bool> Handle(Update update)
    {
        var callbackQuery = update.CallbackQuery;
        if (callbackQuery is null) return false;
        if (callbackQuery.Data != "download_sticker_set") return false;

        var message = callbackQuery.Message;
        if (message is null) return false;
        var chatId = message.Chat.Id;

        var replyToMessage = message.ReplyToMessage;
        if (replyToMessage is null) return false;

        var sampleSticker = replyToMessage.Sticker;
        if (sampleSticker is null) return false;

        var stickerSetName = sampleSticker.SetName;

        try
        {
            await _client.EditMessageReplyMarkup(chatId, message.MessageId, null).ConfigureAwait(false);

            if (string.IsNullOrEmpty(stickerSetName))
            {
                await _client.SendMessage(chatId, _templates.Get("StickerSetNameError"));
                return true;
            }

            var stickerSet = await _client.GetStickerSet(stickerSetName).ConfigureAwait(false);

            var tempFilePath = Path.GetTempFileName();
            var zipStream = new FileStream(tempFilePath, FileMode.Truncate,
                FileAccess.ReadWrite, FileShare.None, 4096, FileOptions.DeleteOnClose | FileOptions.Asynchronous);
            await using (zipStream.ConfigureAwait(false))
            {
                var archive = new ZipArchive(zipStream, ZipArchiveMode.Create, true);
                int progressMessageId;
                await using (archive.ConfigureAwait(false))
                {
                    var progress = new InnerProgress();
                    var downloadTask = DownloadStickers(stickerSet, archive, progress);
                    var reportTask = ReportProgress(chatId, stickerSet.Stickers.Length, progress);

                    await downloadTask.ConfigureAwait(false);
                    var progressMessage = await reportTask.ConfigureAwait(false);
                    progressMessageId = progressMessage.MessageId;
                }

                zipStream.Seek(0, SeekOrigin.Begin);
                var inputFile = InputFile.FromStream(zipStream, $"{stickerSetName}.zip");
                await _client.SendDocument(chatId, inputFile, disableContentTypeDetection: true).ConfigureAwait(false);
                await _client.DeleteMessage(chatId, progressMessageId).ConfigureAwait(false);
            }
        }
        catch (Exception e)
        {
            Log.HandlerUpdateFailed(_logger, e, update.Id);
            await _client.SendMessage(chatId, _templates.Format("StickerDownloadError", match => match.Value switch
            {
                "{{error}}" => e.Message,
                _ => match.Value
            }));
        }
        return true;
    }

    private class InnerProgress : IProgress<int>
    {
        public int Value { get; private set; }

        public void Report(int value)
        {
            Value = value;
        }
    }
}
