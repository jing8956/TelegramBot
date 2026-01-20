using System.Buffers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

namespace TelegramBot.Handlers;

internal partial class NewMemberHandler : IUpdateHandler, IMessageHandler
{
    // private static readonly FrozenDictionary<long, object> _challangeQuestions =
    //     FrozenDictionary.Create([
    //         new KeyValuePair<long, object>(-1001212821563, new object()),
    //         new KeyValuePair<long, object>(-1003497026147, new object())
    //     ]);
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

    private static SearchValues<char> enscapeChars = SearchValues.Create([
      '\\', '`', '_', '*', '[', ']', '(', ')', '~', '`', '>', '#', '+', '-', '=', '|', '{', '}', '.', '!'
    ]);

    private static StringBuilder GetMemberName(User user)
    {
        var name = new StringBuilder(user.FirstName);
        if (user.LastName is not null)
        {
            name.Append($" {user.LastName}");
        }

        for (int i = 0; i < name.Length; i++)
        {
            if (enscapeChars.Contains(name[i]))
            {
                name.Insert(i++, '\\');
            }
        }

        return name;
    }

    private static string GetNewMemberName(User user)
    {
        var name = GetMemberName(user);

        if (name.Length == 0) return string.Empty;
        if (name.Length == 1) return name.ToString();
        if (name.Length == 2) return name.ToString();

        if (name[0] == '\\')
        {
            if (name.Length == 3) return name.ToString();

            if (enscapeChars.Contains(name[^1]))
            {
                if (name.Length == 4) return name.ToString();

                name.Insert(2, "||");
                name.Insert(name.Length - 2, "||");
            }
            else
            {
                name.Insert(2, "||");
                name.Insert(name.Length - 1, "||");
            }
            
        }
        else 
        {
            if (enscapeChars.Contains(name[^1]))
            {
                if (name.Length == 3) return name.ToString();

                name.Insert(1, "||");
                name.Insert(name.Length - 2, "||");
            }
            else
            {
                name.Insert(1, "||");
                name.Insert(name.Length - 1, "||");
            }
        }

        return name.ToString();
    }

    private async Task BanMember(Chat chat, User from, string fromName)
    {
        var untilDate = DateTime.UtcNow.AddHours(12);
        await _client.BanChatMember(chat, from.Id, untilDate, revokeMessages: true).ConfigureAwait(false);

        var message = await _client.SendMessage(chat, $"""
            已将 [{fromName}](tg://user?id={from.Id}) 送往田中母星。
            """, parseMode: ParseMode.MarkdownV2).ConfigureAwait(false);
        await Task.Delay(TimeSpan.FromSeconds(10)).ConfigureAwait(false);
        await _client.DeleteMessage(chat, message.Id).ConfigureAwait(false);
    }

    private async Task ChallangeSucceed(Chat chat, User from)
    {
        var name = GetMemberName(from);
        var message = await _client.SendMessage(chat, $"""
            恭喜 [{name}](tg://user?id={from.Id}) 验证通过。
            """, parseMode: ParseMode.MarkdownV2).ConfigureAwait(false);
        await Task.Delay(TimeSpan.FromSeconds(10)).ConfigureAwait(false);
        await _client.DeleteMessage(chat, message.Id).ConfigureAwait(false);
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
            const int delay = 5;
            var fromName = GetNewMemberName(from);

            var cacheKey = $"NewMember_{chat.Id}_{from.Id}";
            var cachedMessage = await _cache.GetOrCreateAsync(
                cacheKey, entity =>
                {
                    entity.Priority = CacheItemPriority.NeverRemove;
                    return _client.SendMessage(chat, $"""
                        致新来的 [{fromName}](tg://user?id={from.Id}) ，请回答以下问题：
                        *你游动画标题第二季标题数字是？*
                        提示选项：1949、1973、1944、1937。
                        如果未能在 __{delay}__ 分钟内在群里发送正确答案，您会被送去见田中之母。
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
                    await Task.Delay(TimeSpan.FromMinutes(delay)).ConfigureAwait(false);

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

    private static readonly SearchValues<string> _answers = SearchValues.Create([
        "1944"
    ], StringComparison.OrdinalIgnoreCase);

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
                _cache.Remove(cacheKey);
                var deleteChallangeMessage = _client.DeleteMessage(chat, cachedMessage.Id);
                Task task2;

                if (message.Text is not null && !_answers.Contains(message.Text))
                {
                    var fromName = GetNewMemberName(from);
                    task2 = Task.WhenAll(
                        _client.DeleteMessage(chat, message.Id),
                        BanMember(chat, from, fromName)
                    );
                }
                else
                {
                    task2 = ChallangeSucceed(chat, from);
                }

                await Task.WhenAll(deleteChallangeMessage, task2);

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
