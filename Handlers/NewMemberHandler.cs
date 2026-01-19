using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

namespace TelegramBot.Handlers;

internal class NewMemberHandler : IUpdateHandler, IMessageHandler
{
    private static ReadOnlySpan<long> EnabledGroupId => [
        -1001212821563, // @kancollekure
        -1003497026147, // 8956 Bot Test Group
    ];

    private readonly ITelegramBotClient _client;
    private readonly IMemoryCache _cache;
    private readonly IOptions<AppOptions> _options;
    private readonly ILogger _logger;

    public NewMemberHandler(ITelegramBotClient client, IMemoryCache cache,
        IOptions<AppOptions> options,  ILogger<NewMemberHandler> logger)
    {
        _client = client;
        _cache = cache;
        _options = options;
        _logger = logger;
    }

    private static string GetNewMemberName(User user)
    {
        var name = new StringBuilder(user.FirstName);
        if (user.LastName is not null)
        {
            name.Append($" {user.LastName}");
        }

        if (name.Length >= 3)
        {
            name.Insert(1, "||");
            name.Insert(name.Length - 1, "||");
        }

        return name.ToString();
    }

    private async ValueTask BanMember(Chat chat, User from, string fromName)
    {
        var untilDate = DateTime.UtcNow.AddHours(12);
        await _client.BanChatMember(chat, from.Id, untilDate, revokeMessages: true).ConfigureAwait(false);

        var banMessage = await _client.SendMessage(chat, $"""
            已将 [{fromName}](tg://user?id={from.Id}) 送往田母星。
            """, parseMode: ParseMode.MarkdownV2).ConfigureAwait(false);
        await Task.Delay(TimeSpan.FromSeconds(10)).ConfigureAwait(false);
        await _client.DeleteMessage(chat, banMessage.Id).ConfigureAwait(false);
    }

    public async ValueTask<bool> Handle(Update update)
    {
        if (update.ChatMember is null) return false;
        var chatMember = update.ChatMember;

        var chat = chatMember.Chat;
        if (!EnabledGroupId.Contains(chat.Id)) return false;
        if (chatMember.OldChatMember.Status != ChatMemberStatus.Left) return false;
        if (chatMember.NewChatMember.Status != ChatMemberStatus.Member) return false;

        var from = chatMember.From;
        
        try
        {
            const int delay = 60;
            var fromName = GetNewMemberName(from);

            var cacheKey = $"NewMember_{chat.Id}_{from.Id}";
            var cachedMessage = await _cache.GetOrCreateAsync(
                cacheKey, entity =>
                {
                    entity.Priority = CacheItemPriority.NeverRemove;
                    return _client.SendMessage(chat, $"""
                        致新来的 [{fromName}](tg://user?id={from.Id}) ，请回答以下问题：
                        *你群记者的 ID 是什么？*
                        如果未能在 {delay} 秒内在群内发送正确答案，您会被送去见田中之母。
                        """, parseMode: ParseMode.MarkdownV2);
                }).ConfigureAwait(false);

            if (_logger.IsEnabled(LogLevel.Debug))
            {
                var typeInfo = JsonBotAPI.Options.GetTypeInfo(typeof(Message));
                var cachedMessageJson = JsonSerializer.Serialize(cachedMessage, typeInfo);
                _logger.LogDebug("Cached message: '{Json}'.", cachedMessageJson);
            }

            try
            {
                if (cachedMessage == null)
                {
                    _logger.LogWarning("Get new member cached message is null.");
                }
                else if (cachedMessage.From?.Id == from.Id)
                {
                    await BanMember(chat, from, fromName).ConfigureAwait(false);
                }
                else
                {
                    await Task.Delay(TimeSpan.FromSeconds(delay)).ConfigureAwait(false);

                    if (_cache.TryGetValue<Message>(cacheKey, out var message))
                    {
                        if (message is null) return true;
                        if (message.From?.Id != _options.Value.BotUserId) return true;

                        await _client.DeleteMessage(chat, message.Id).ConfigureAwait(false);
                        await BanMember(chat, from, fromName).ConfigureAwait(false);
                    }
                }
            }
            finally
            {
                _cache.Remove(cacheKey);
            }
        }
        catch (Exception e)
        {
            Log.HandlerUpdateFailed(_logger, e, update.Id);
            await _client.SendMessage(chat, $"报错ㄌ：\"{e.Message}\"。");
        }

        return true;
    }

    public async ValueTask<bool> Handle(Message message)
    {
        var chat = message.Chat;
        if (!EnabledGroupId.Contains(chat.Id)) return false;

        if (message.From is null) return false;
        var from = message.From;

        var cacheKey = $"NewMember_{chat.Id}_{from.Id}";
        var cachedMessage = _cache.GetOrCreate(cacheKey,
            entity =>
            {
                entity.AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(3);
                return message;
            });

        try
        {
            if (cachedMessage is null)
            {
                _logger.LogWarning("Get new member cached message is null.");
            }
            else if (cachedMessage.From?.Id == _options.Value.BotUserId)
            {
                if (!string.Equals(message.Text, "SkywalkerJi", StringComparison.InvariantCultureIgnoreCase))
                {
                    var fromName = GetNewMemberName(from);
                    await BanMember(chat, from, fromName).ConfigureAwait(false);
                }

                _cache.Remove(cacheKey);
                return true;
            }
        }
        catch (Exception e)
        {
            Log.HandlerMessageFailed(_logger, e, message.Id);
            await _client.SendMessage(chat, $"报错ㄌ：\"{e.Message}\"。");
        }

        return false;
    }
}
