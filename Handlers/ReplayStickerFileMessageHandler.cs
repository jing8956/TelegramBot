using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using TelegramBot.Services;

namespace TelegramBot.Handlers;

internal class ReplayStickerFileMessageHandler : IMessageHandler
{
    private readonly ITelegramBotClient _client;
    private readonly ILogger<ReplayStickerFileMessageHandler> _logger;
    private readonly MessageTemplateService _templates;

    public ReplayStickerFileMessageHandler(ITelegramBotClient client, MessageTemplateService templates, ILogger<ReplayStickerFileMessageHandler> logger)
    {
        _client = client;
        _logger = logger;
        _templates = templates;
    }

    public async ValueTask<bool> Handle(Message message)
    {
        if (message.Chat.Type != ChatType.Private) return false;
        if (message.Sticker is null) return false;

        var chatId = message.Chat.Id;

        try
        {
            var sticker = message.Sticker;
            var fileId = sticker.FileId;
            var fileSize = sticker.FileSize ?? 0;
            using var file = new MemoryStream((int)fileSize);
            var fileInfo = await _client.GetInfoAndDownloadFile(fileId, file).ConfigureAwait(false);

            file.Position = 0;
            var fileName = Path.GetFileName(fileInfo.FilePath);
            var inputFile = InputFile.FromStream(file, fileName);
            await _client.SendDocument(chatId, inputFile,
                disableContentTypeDetection: true,
                replyParameters: new ReplyParameters() { MessageId = message.Id },
                replyMarkup: new Telegram.Bot.Types.ReplyMarkups.InlineKeyboardMarkup(
                    new Telegram.Bot.Types.ReplyMarkups.InlineKeyboardButton("下载贴纸包")
                    {
                        CallbackData = $"download_sticker_set"
                    }
                )
            ).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            Log.HandlerMessageFailed(_logger, e, message.Id);
            await _client.SendMessage(chatId, _templates.Format("StickerReplayError", match => match.Value switch
            {
                "{{error}}" => e.Message,
                _ => match.Value
            }));
        }

        return true;
    }
}
