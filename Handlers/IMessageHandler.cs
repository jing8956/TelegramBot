using Telegram.Bot.Types;

namespace TelegramBot.Handlers;

internal interface IMessageHandler
{
    public ValueTask<bool> Handle(Message message);
}
