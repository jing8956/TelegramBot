using System.Text.Json;
using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using TelegramBot.Caching;

namespace TelegramBot.Services;

internal class MemberStatusCacheService
{
    private readonly record struct Key
    {
        public long ChatId { get; init; }
        public long UserId { get; init; }
    }

    private readonly ITelegramBotClient _client;
    private readonly ISlidingCache<Key, Task<ChatMemberStatus>> _cache;
    private readonly ILogger<MemberStatusCacheService> _logger;

    public MemberStatusCacheService(ISlidingCacheFactory cacheFactory, 
        ITelegramBotClient client, ILogger<MemberStatusCacheService> logger)
    {
        _cache = cacheFactory.Create<Key, Task<ChatMemberStatus>>();
        _client = client;
        _logger = logger;
    }

    private async Task<ChatMemberStatus> GetMemberStatus(Key key)
    {
        var member = await _client.GetChatMember(key.ChatId, key.UserId).ConfigureAwait(false);

        if (_logger.IsEnabled(LogLevel.Debug))
        {
            var typeInfo = JsonBotAPI.Options.GetTypeInfo(typeof(ChatMember));
            var memberJson = JsonSerializer.Serialize(member, typeInfo);
            _logger.LogDebug("Get member result '{Json}'.", memberJson);
        }

        return member.Status;
    }

    public Task<ChatMemberStatus> GetStatus(long chatId, long userId)
    {
        var key = new Key()
        {
            ChatId = chatId,
            UserId = userId,
        };

        return _cache.GetOrCreate(key, GetMemberStatus);
    }

    public async Task<bool> IsLeftMember(long chatId, long userId)
    {
        var status = await GetStatus(chatId, userId).ConfigureAwait(false);
        return status == ChatMemberStatus.Left;
    }

    public void DeleteCache(long chatId, long userId)
    {
        var key = new Key()
        {
            ChatId = chatId,
            UserId = userId,
        };

        _cache.Delete(key, out _);
    }
}
