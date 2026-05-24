using System.Buffers;
using System.Text.Json;
using Telegram.Bot;
using Telegram.Bot.Exceptions;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using TelegramBot.Extensions;
using TelegramBot.Services;

namespace TelegramBot.Handlers;

internal class LeftMemberMessageHandler : IMessageHandler
{
    private static readonly TimeSpan _notifyDeleteDelay = TimeSpan.FromSeconds(15);

    private static ReadOnlySpan<long> EnabledGroupId => [
        -1001212821563, // @kancollekure
        -1003497026147, // 8956 Bot Test Group
    ];

    private readonly MemberStatusCacheService _cacheService;
    private readonly ChannelCommentChallengeService _challengeService;

    private readonly ITelegramBotClient _client;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<LeftMemberMessageHandler> _logger;

    public LeftMemberMessageHandler(MemberStatusCacheService cacheService, ChannelCommentChallengeService challengeService,
        ITelegramBotClient client, TimeProvider timeProvider, ILogger<LeftMemberMessageHandler> logger)
    {
        _cacheService = cacheService;
        _challengeService = challengeService;

        _client = client;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    private Task BanMember(long chatId, long userId)
    {
        _cacheService.DeleteCache(chatId, userId);

        var untilDate = DateTime.UtcNow.AddHours(12);
        // revokeMessages：只是用来让**被移除的用户**无法回看被踢出前的历史消息记录（删除它的消息记录）。
        // 并非用来删除已经发送的消息，所以需要自行解决 SPAM 拼网速的问题。
        return _client.BanChatMember(chatId, userId, untilDate, true);
    }

    private async Task DeleteMessage(long chatId, int messageId)
    {
        Log.DeletingMessage(_logger, messageId);
        try
        {
            await _client.DeleteMessage(chatId, messageId);
        }
        catch (ApiRequestException e) when (e.HttpStatusCode == System.Net.HttpStatusCode.BadRequest
             && e.Message.Contains("message to delete not found", StringComparison.OrdinalIgnoreCase))
        {
            // 已经被删除了，忽略这个错误。
        }
    }

    private async Task DeleteNotifyMessage(long chatId, Task<Message> notifyTask)
    {
        var notify = await notifyTask.ConfigureAwait(false);
        await Task.Delay(_notifyDeleteDelay).ConfigureAwait(false);
        await _client.DeleteMessage(chatId, notify.Id).ConfigureAwait(false);
    }

    private async Task ChallangeSucceed(long chatId, User from, TimeSpan duration, Message answerMessage)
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

        var notifyMessage = await _client.SendMessage(chatId, $"""
            恭喜 [{name}](tg://user?id={from.Id}) 验证通过，用时 {duration.ToString(durationFormat)}。
            ※有效期 12 小时。建议加入频道聊天群，方便聊天吹水。
            """, parseMode: ParseMode.MarkdownV2, replyParameters: answerMessage).ConfigureAwait(false);
        await Task.Delay(TimeSpan.FromSeconds(30)).ConfigureAwait(false);

        var deleteNotifyTask = _client.DeleteMessage(chatId, notifyMessage.Id);
        var deleteAnswerTask = _client.DeleteMessage(chatId, answerMessage.Id);
        await Task.WhenAll(deleteNotifyTask, deleteAnswerTask);
    }

    private static readonly SearchValues<string> _answers = SearchValues.Create([
        "吹雪", "ふぶき", "fubuki", "欠雷", "包子", "whobuki",
        "叢雲", "むらくも", "murakumo", "丛云",
        "漣", "さざなみ", "sazanami", "涟",
        "電", "いなづま", "inazuma", "电", "电酱", "なのです", "nanodesu",
        "五月雨", "さみだれ", "samidare",
        "大鳳", "たいほう", "taihou", "大凤", "平胸拿弩的萝莉",
        "Gotland", "ゴトランド", "哥特兰", "哥特", "鸽特兰", "狗头兰"
    ], StringComparison.OrdinalIgnoreCase);

    public async ValueTask<bool> Handle(Message message)
    {
        var chatId = message.Chat.Id;
        if (!EnabledGroupId.Contains(chatId)) return false;

        var from = message.From;
        if (from is null) return false;
        var fromUserId = from.Id;

        if (fromUserId == _client.BotId) return false;
        if (fromUserId == 777000) return false; // Telegram 服务通知，从频道发布的消息转发到关联群。

        try
        {
            if (!await _cacheService.IsLeftMember(chatId, fromUserId)) return false;

            if (from.IsBot)
            {
                // Telegram 现允许用户在群里 at 任何未受邀入群的 bot 向群中发送消息。
                // 已被滥用向群中发送垃圾消息。可直接删除消息并封禁，无需向群里通知。
                var banTask = BanMember(chatId, fromUserId);
                var deleteTask = _client.DeleteMessage(chatId, message.Id);

                await Task.WhenAll(banTask, deleteTask).ConfigureAwait(false);
                return true;
            }

            if (message.ReplyToMessage is null)
            {
                // Telegram 的 feature：被封禁的群员在封禁时间到期后的一定时间，能已非成员身份直接往群里发消息。
                // 已被滥用向群中发送垃圾消息。可直接删除消息并封禁。
                var banTask = BanMember(chatId, fromUserId);
                var deleteTask = DeleteMessage(chatId, message.Id);

                var notifyTask = _client.SendMessage(chatId, "已删除一条非成员消息。");
                var deleteNotifyTask = DeleteNotifyMessage(chatId, notifyTask);

                await Task.WhenAll(banTask, deleteTask, deleteNotifyTask).ConfigureAwait(false);
            }
            else
            {
                // 是回复了频道内容的消息。需进行游客挑战验证，验证通过后才能继续发消息。
                var record = _challengeService.GetRecord(chatId, fromUserId);

                if (!record.InterlockedIsChallanged())
                {
                    const int delay = 30;
                    var spoilerName = from.GetSpoilerName();

                    var challengeMessage = await _client.SendMessage(chatId, $"""
                        致游客 [{spoilerName}](tg://user?id={from.Id}) ，立即回答以下问题：
                        *任意你游初始舰。*
                        如果未能在 __{delay}__ 秒内回复正确答案，您会被送去见田中之母。
                        """, parseMode: ParseMode.MarkdownV2, replyParameters: message);

                    var startingTimestamp = _timeProvider.GetTimestamp();

                    if (_logger.IsEnabled(LogLevel.Debug))
                    {
                        var typeInfo = JsonBotAPI.Options.GetTypeInfo(typeof(Message));
                        var json = JsonSerializer.Serialize(challengeMessage, typeInfo);
                        _logger.LogDebug("Sent message: '{Json}'.", json);
                    }

                    var answerMessage = await record.WaitAnswer(TimeSpan.FromSeconds(delay));
                    var endingTimestamp = _timeProvider.GetTimestamp();

                    await _client.DeleteMessage(chatId, challengeMessage.Id).ConfigureAwait(false);

                    if (answerMessage is null || answerMessage.Text is null
                        || !_answers.Contains(answerMessage.Text.Trim()))
                    {
                        record.TrySetChallengeResult(false);
                        var banTask = BanMember(chatId, fromUserId);
                        var deleteMessageTask = _client.DeleteMessage(chatId, message.Id);

                        var notifyTask = _client.SendMessage(chatId, $"""
                            已将 [{spoilerName}](tg://user?id={from.Id}) 送往田中母星。
                            """, parseMode: ParseMode.MarkdownV2);
                        var deleteNotifyTask = DeleteNotifyMessage(chatId, notifyTask);

                        await Task.WhenAll(banTask, deleteMessageTask, deleteNotifyTask).ConfigureAwait(false);
                    }
                    else
                    {
                        record.TrySetChallengeResult(true);
                        var duration = _timeProvider.GetElapsedTime(startingTimestamp, endingTimestamp);
                        await ChallangeSucceed(chatId, from, duration, answerMessage).ConfigureAwait(false);
                    }
                }
                else
                {
                    if (!await record.WaitChallenge(message, TimeSpan.FromSeconds(10)).ConfigureAwait(false))
                    {
                        await _client.DeleteMessage(chatId, message.Id).ConfigureAwait(false);
                    }
                }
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
