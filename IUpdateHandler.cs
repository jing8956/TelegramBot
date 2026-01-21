using Telegram.Bot.Types;

namespace TelegramBot;

internal interface IUpdateHandler
{
    public ValueTask<bool> Handle(Update update);
}
