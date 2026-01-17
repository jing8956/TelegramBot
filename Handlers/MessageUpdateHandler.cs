using Telegram.Bot.Types;

namespace TelegramBot.Handlers;

internal class MessageUpdateHandler : IUpdateHandler
{
    private readonly IEnumerable<IMessageHandler> _handlers;
    private readonly ILogger<MessageUpdateHandler> _logger;

    public MessageUpdateHandler(IEnumerable<IMessageHandler> handlers, ILogger<MessageUpdateHandler> logger)
    {
        _handlers = handlers;
        _logger = logger;
    }

    public async ValueTask<bool> Handle(Update update)
    {
        var message = update.Message;
        if (message is null) return false;

        foreach (var handler in _handlers)
        {
            try
            {
                if (await handler.Handle(message).ConfigureAwait(false))
                {
                    return true;
                }
            }
            catch (Exception e)
            {
                _logger.LogError(e, "An exception occurred in the message handler.");
            }
        }

        return false;
    }
}
