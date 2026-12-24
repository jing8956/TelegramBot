using System.Text.Json;
using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using TelegramBot.Services;

namespace TelegramBot.Handlers;

internal class PingMessageHandler : IMessageHandler
{
    private readonly ITelegramBotClient _client;
    private readonly ILogger<PingMessageHandler> _logger;
    private readonly MessageTemplateService _templates;

    public PingMessageHandler(ITelegramBotClient client, MessageTemplateService templates, ILogger<PingMessageHandler> logger)
    {
        _client = client;
        _logger = logger;
        _templates = templates;
    }

    public async ValueTask<bool> Handle(Message message)
    {
        var chat = message.Chat;
        if (chat.Type != ChatType.Private) return false;
        if (message.Text != "ping") return false;

        var pongMessage = await _client.SendMessage(chat, _templates.Get("PingReply", "pong"),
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
