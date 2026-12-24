using System.Text.Json;
using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

namespace TelegramBot.Handlers;

internal class PingMessageHandler : IMessageHandler
{
    private readonly ITelegramBotClient _client;
    private readonly ILogger<PingMessageHandler> _logger;

    public PingMessageHandler(ITelegramBotClient client, ILogger<PingMessageHandler> logger)
    {
        _client = client;
        _logger = logger;
    }

    public async ValueTask<bool> Handle(Message message)
    {
        var chat = message.Chat;
        if (chat.Type != ChatType.Private) return false;
        if (message.Text != "ping") return false;

        var pongMessage = await _client.SendMessage(chat, "pong",
            replyParameters: message).ConfigureAwait(false);

        if (_logger.IsEnabled(LogLevel.Debug))
        {
            var typeInfo = JsonBotAPI.Options.GetTypeInfo(typeof(Message));
            var json = JsonSerializer.Serialize(pongMessage, typeInfo);
            _logger.LogDebug("Cached message: '{Json}'.", json);
        }

        return true;
    }
}
