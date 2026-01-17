using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

namespace TelegramBot.Handlers;

internal class ReplayStickerFileMessageHandler : IMessageHandler
{
    private readonly ITelegramBotClient _client;
    private readonly ILogger<ReplayStickerFileMessageHandler> _logger;

    public ReplayStickerFileMessageHandler(ITelegramBotClient client, ILogger<ReplayStickerFileMessageHandler> logger)
    {
        _client = client;
        _logger = logger;
    }

    public async ValueTask<bool> Handle(Message message)
    {
        if (message.Chat.Type != ChatType.Private) return false;
        if (message.Sticker is null) return false;

        var chatId = message.Chat.Id;

        try
        {
            var fileId = message.Sticker.FileId;
            using var file = new MemoryStream();
            var fileInfo = await _client.GetInfoAndDownloadFile(fileId, file).ConfigureAwait(false);

            file.Position = 0;
            var fileName = Path.GetFileName(fileInfo.FilePath);
            var inputFile = InputFile.FromStream(file, fileName);
            await _client.SendDocument(chatId, inputFile,
                disableContentTypeDetection: true,
                replyParameters: new ReplyParameters() { MessageId = message.Id }
            ).ConfigureAwait(false);
        }
        catch (Exception e)
        {
            Log.HandlerMessageFailed(_logger, e, message.Id);
            await _client.SendMessage(chatId, $"报错ㄌ：\"{e.Message}\"。");
        }

        return true;
    }
}
