using Telegram.Bot.Types;

namespace TelegramBot;

internal interface IMessageHandler
{
    public ValueTask<bool> Handle(Message message);
}
