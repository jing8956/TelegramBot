using System.IO.Compression;
using System.Text.Json;
using Telegram.Bot;
using Telegram.Bot.Types;

namespace TelegramBot.Handlers;

internal class DownloadStickerSetMessageHandler : IUpdateHandler
{
    private readonly ITelegramBotClient _client;
    private readonly ILogger<DownloadStickerSetMessageHandler> _logger;

    public DownloadStickerSetMessageHandler(ITelegramBotClient client, ILogger<DownloadStickerSetMessageHandler> logger)
    {
        _client = client;
        _logger = logger;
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

        var sticker = replyToMessage.Sticker;
        if (sticker is null) return false;

        var stickerSetName = sticker.SetName;

        try
        {
            await _client.EditMessageReplyMarkup(chatId, message.MessageId, null).ConfigureAwait(false);

            if (string.IsNullOrEmpty(stickerSetName))
            {
                await _client.SendMessage(chatId, "无法获取贴纸包的名称。");
                return true;
            }

            var stickerSet = await _client.GetStickerSet(stickerSetName).ConfigureAwait(false);

            var tempFilePath = Path.GetTempFileName();
            var zipStream = new FileStream(tempFilePath, FileMode.Truncate,
                FileAccess.ReadWrite, FileShare.None, 4096, FileOptions.DeleteOnClose | FileOptions.Asynchronous);
            await using (zipStream.ConfigureAwait(false))
            {
                var archive = new ZipArchive(zipStream, ZipArchiveMode.Create, true);
                await using (archive.ConfigureAwait(false))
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

                    foreach (var s in stickerSet.Stickers)
                    {
                        var fileInfo = await _client.GetFile(s.FileId).ConfigureAwait(false);
                        var fileName = Path.GetFileName(fileInfo.FilePath) ?? $"{s.FileId}.webp";
                        var stickerEntry = archive.CreateEntry(fileName);
                        var stickerEntryStream = await stickerEntry.OpenAsync().ConfigureAwait(false);
                        await using (stickerEntryStream.ConfigureAwait(false))
                        {
                            await _client.DownloadFile(fileInfo, stickerEntryStream).ConfigureAwait(false);
                            await stickerEntryStream.FlushAsync().ConfigureAwait(false);
                        }
                    }
                }

                zipStream.Seek(0, SeekOrigin.Begin);
                var inputFile = InputFile.FromStream(zipStream, $"{stickerSetName}.zip");
                await _client.SendDocument(chatId, inputFile, disableContentTypeDetection: true).ConfigureAwait(false);
            }
        }
        catch (Exception e)
        {
            Log.HandlerUpdateFailed(_logger, e, update.Id);
            await _client.SendMessage(chatId, $"报错ㄌ：\"{e.Message}\"。");
        }
        return true;
    }
}
