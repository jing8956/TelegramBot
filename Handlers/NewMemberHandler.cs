using System.Buffers;
using System.Text.Json;
using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using TelegramBot.Extensions;
using TelegramBot.Services;

namespace TelegramBot.Handlers;

internal partial class NewMemberHandler : IUpdateHandler, IMessageHandler
{
    private static ReadOnlySpan<long> EnabledGroupId => [
        -1001212821563, // @kancollekure
        -1003497026147, // 8956 Bot Test Group
    ];

    private readonly MemberStatusCacheService _cacheService;
    private readonly NewMemberChallengeService _challengeService;

    private readonly ITelegramBotClient _client;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger _logger;

    public NewMemberHandler(MemberStatusCacheService cacheService, NewMemberChallengeService challengeService,
        ITelegramBotClient client, TimeProvider timeProvider, ILogger<NewMemberHandler> logger)
    {
        _cacheService = cacheService;
        _challengeService = challengeService;

        _client = client;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    private async Task BanMember(Chat chat, User from)
    {
        var chatId = chat.Id;
        var userId = from.Id;

        var spoilerName = from.GetSpoilerName();

        var untilDate = DateTime.UtcNow.AddHours(12);
        // revokeMessages：**被移除的用户**无法回看被踢出前的历史消息记录。所以需要自行解决 SPAM 拼网速的问题。
        await _client.BanChatMember(chat, from.Id, untilDate, revokeMessages: true).ConfigureAwait(false);

        var message = await _client.SendMessage(chat, $"""
            已将 [{spoilerName}](tg://user?id={from.Id}) 送往田中母星。
            """, parseMode: ParseMode.MarkdownV2).ConfigureAwait(false);

        await Task.Delay(TimeSpan.FromSeconds(15)).ConfigureAwait(false);
        await _client.DeleteMessage(chat, message.Id).ConfigureAwait(false);

        _cacheService.DeleteCache(chatId, userId);
    }

    private async Task ChallangeSucceed(Chat chat, User from, TimeSpan duration)
    {
        var name = from.GetName();

        if (duration < TimeSpan.Zero)
        {
            duration = TimeSpan.Zero;
        }

        var durationFormat = duration switch
        {
            var d when d.Days != 0 => @"d\ \天\ h\ \时\ m\ \分\ s\\\.ff\ \秒",
            var d when d.Hours != 0 => @"h\ \时\ m\ \分\ s\\\.ff\ \秒",
            var d when d.Minutes != 0 => @"m\ \分\ s\\\.ff\ \秒",
            _ => @"s\\\.ff\ \秒"
        };

        var message = await _client.SendMessage(chat, $"""
            恭喜 [{name}](tg://user?id={from.Id}) 验证通过，用时 {duration.ToString(durationFormat)}。
            """, parseMode: ParseMode.MarkdownV2).ConfigureAwait(false);
        await Task.Delay(TimeSpan.FromSeconds(30)).ConfigureAwait(false);
        await _client.DeleteMessage(chat, message.Id).ConfigureAwait(false);
    }

    private static readonly SearchValues<string> _answers = SearchValues.Create([
        "1944"
    ], StringComparison.OrdinalIgnoreCase);

    public async ValueTask<bool> Handle(Update update)
    {
        if (update.ChatMember is null) return false;
        var chatMember = update.ChatMember;

        var from = chatMember.From;
        if (from.Id == _client.BotId) return true;

        var chat = chatMember.Chat;
        if (!EnabledGroupId.Contains(chat.Id)) return false;
        if (chatMember.OldChatMember.Status != ChatMemberStatus.Left) return false;
        if (chatMember.NewChatMember.Status != ChatMemberStatus.Member) return false;

        try
        {
            var record = _challengeService.GetRecord(chat, from);

            const int delay = 5;
            var spoilerName = from.GetSpoilerName();

            var challengeMessage = await _client.SendMessage(chat, $"""
                致新来的 [{spoilerName}](tg://user?id={from.Id}) ，立即回答以下问题：
                *你游动画第二季 Logo 上的年份是？*
                提示选项：1949、1973、1944、1937，不知道去 TMDB 翻剧照。
                如果未能在 __{delay}__ 分钟内在群里发送正确答案，您会被送去见田中之母。
                """, parseMode: ParseMode.MarkdownV2);

            var startingTimestamp = _timeProvider.GetTimestamp();

            if (_logger.IsEnabled(LogLevel.Debug))
            {
                var typeInfo = JsonBotAPI.Options.GetTypeInfo(typeof(Message));
                var json = JsonSerializer.Serialize(challengeMessage, typeInfo);
                _logger.LogDebug("Sent message: '{Json}'.", json);
            }

            var answer = await record.WaitAnswer(TimeSpan.FromMinutes(delay));
            var endingTimestamp = _timeProvider.GetTimestamp();

            await _client.DeleteMessage(chat, challengeMessage.Id).ConfigureAwait(false);

            if (answer is null || !_answers.Contains(answer.Trim()))
            {
                record.TrySetChallengeResult(false);
                await BanMember(chat, from).ConfigureAwait(false);
            }
            else
            {
                record.TrySetChallengeResult(true);
                var duration = _timeProvider.GetElapsedTime(startingTimestamp, endingTimestamp);
                await ChallangeSucceed(chat, from, duration);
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
        if (message.NewChatMembers != null) return false; // 默认开启的入群通知，会抢答 Challenge。

        var from = message.From;

        try
        {
            var record = _challengeService.GetRecord(chat, from);
            var answer = message.Text;

            if (!await record.WaitChallenge(answer, TimeSpan.FromSeconds(10)))
            {
                await _client.DeleteMessage(chat, message.Id);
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
