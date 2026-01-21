using System.Text.Json;
using Microsoft.Extensions.Options;
using Telegram.Bot;
using Telegram.Bot.Types;
using TelegramBot.Services;

namespace TelegramBot.Handlers;

internal class BanLeftMemberMessageHandler : IMessageHandler
{
    private static ReadOnlySpan<long> EnabledGroupId => [
        -1001212821563, // @kancollekure
        -1003497026147, // 8956 Bot Test Group
    ];

    private readonly MemberStatusCacheService _cacheService;

    private readonly ITelegramBotClient _client;
    private readonly IOptions<AppOptions> _options;
    private readonly ILogger<BanLeftMemberMessageHandler> _logger;

    public BanLeftMemberMessageHandler(MemberStatusCacheService cacheService,
        ITelegramBotClient client, IOptions<AppOptions> options, ILogger<BanLeftMemberMessageHandler> logger)
    {
        _client = client;
        _cacheService = cacheService;
        _options = options;
        _logger = logger;
    }

    private async Task DeleteLeftMemberMessage(long chatId, int messageId)
    {
        Log.DeletingMessage(_logger, messageId);
        await _client.DeleteMessage(chatId, messageId).ConfigureAwait(false);

        var delay = _options.Value.NotifyAutoDeleteDelay;

        if (delay == 0) return;
        var notify = await _client.SendMessage(chatId, "已删除一条非成员消息。").ConfigureAwait(false);

        if (delay == Timeout.Infinite) return;
        await Task.Delay(TimeSpan.FromSeconds(delay)).ConfigureAwait(false);
        await _client.DeleteMessage(chatId, notify.Id).ConfigureAwait(false);
    }

    private Task BanChatMember(long chatId, long userId)
    {
        var untilDate = DateTime.UtcNow.AddHours(12);
        return _client.BanChatMember(chatId, userId, untilDate, true);
    }

    public async ValueTask<bool> Handle(Message message)
    {
        var chatId = message.Chat.Id;
        if (!EnabledGroupId.Contains(chatId)) return false;

        if (message.From is null) return false;
        var fromUserId = message.From.Id;

        if (fromUserId == _client.BotId) return false;
        if (message.ReplyToMessage is not null) return false;

        try
        {
            if (await _cacheService.IsLeftMember(chatId, fromUserId))
            {
                var task1 = DeleteLeftMemberMessage(chatId, message.Id);
                var task2 = BanChatMember(chatId, fromUserId);
                await Task.WhenAll(task1, task2).ConfigureAwait(false);
            }
        }
        catch (Exception e)
        {
            Log.HandlerMessageFailed(_logger, e, message.Id);
            await _client.SendMessage(chatId, $"报错ㄌ：\"{e.Message}\"。");
        }

        return true;
    }
}
