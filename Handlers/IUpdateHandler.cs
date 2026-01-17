using Telegram.Bot.Types;

namespace TelegramBot.Handlers;

internal interface IUpdateHandler
{
    public ValueTask<bool> Handle(Update update);
}
