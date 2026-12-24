using System.Buffers;
using System.Text.Json;
using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using TelegramBot.Extensions;
using TelegramBot.Services;

namespace TelegramBot.Handlers;

internal class LeftMemberMessageHandler : IMessageHandler
{
    private static ReadOnlySpan<long> EnabledGroupId => [
        -1001212821563, // @kancollekure
        -1003497026147, // 8956 Bot Test Group
    ];

    private readonly MemberStatusCacheService _cacheService;
    private readonly ChannelCommentChallengeService _challengeService;
    private readonly MessageTemplateService _templates;

    private readonly ITelegramBotClient _client;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<LeftMemberMessageHandler> _logger;

    public LeftMemberMessageHandler(MemberStatusCacheService cacheService, ChannelCommentChallengeService challengeService,
        ITelegramBotClient client, TimeProvider timeProvider, MessageTemplateService templates, ILogger<LeftMemberMessageHandler> logger)
    {
        _cacheService = cacheService;
        _challengeService = challengeService;
        _templates = templates;

        _client = client;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    private Task BanMember(long chatId, long userId)
    {
        _cacheService.DeleteCache(chatId, userId);

        var untilDate = DateTime.UtcNow.AddHours(12);
        // revokeMessages 参数，只是用来让**被移除的用户**无法让它保留被踢出前的历史消息记录（删除它的消息记录）。
        // 并非用来删除已经发送的消息，所以需要自行解决 SPAM 拼网速的问题。
        return _client.BanChatMember(chatId, userId, untilDate, true);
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

        var notifyText = _templates.Format("LeftMemberSuccess", match => match.Value switch
        {
            "{{name}}" => name.ToString(),
            "{{userId}}" => from.Id.ToString(),
            "{{duration}}" => duration.ToString(durationFormat),
            _ => match.Value
        });
        var notifyDelay = TimeSpan.FromSeconds(30);
        var notifyTask = _client.SendNotifyMessage(chatId, notifyText, ParseMode.MarkdownV2, answerMessage, notifyDelay);

        var deleteAnswerTask = _client.DeleteMessageIfExists(chatId, answerMessage.Id);
        await Task.WhenAll(notifyTask, deleteAnswerTask);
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
        if (fromUserId == 777000) return false; // Telegram 服务通知用户，会将频道发布的消息转发到关联群。

        try
        {
            if (!await _cacheService.IsLeftMember(chatId, fromUserId)) return false;

            if (from.IsBot)
            {
                // Telegram 现允许用户在群里 at 任何未受邀入群的 bot 向群中发送消息。
                // 已被滥用向群中发送垃圾消息。可直接删除消息并封禁，无需向群里通知。
                Log.DeletingMessageNotInvitedBot(_logger, fromUserId, message.Id);

                var banTask = BanMember(chatId, fromUserId);
                var deleteTask = _client.DeleteMessage(chatId, message.Id);

                // bot 会回复 at 消息的用户，此用户大概率正在进行挑战。
                // 直接将 null 作为挑战答案传入，使其立即挑战失败。
                var replyToUserId = message.ReplyToMessage?.From?.Id;
                if (replyToUserId.HasValue)
                {
                    var record = _challengeService.GetRecord(chatId, replyToUserId.Value);
                    await record.WaitChallenge(null, TimeSpan.FromSeconds(10)).ConfigureAwait(false);
                }

                await Task.WhenAll(banTask, deleteTask).ConfigureAwait(false);
                return true;
            }

            if (message.ReplyToMessage is null)
            {
                // Telegram 的 feature：被封禁的群员在封禁时间到期后的一定时间，能已非成员身份直接往群里发消息。
                // 已被滥用向群中发送垃圾消息。可直接删除消息并封禁。
                Log.DeletingMessageLeftMember(_logger, fromUserId, message.Id);

                var banTask = BanMember(chatId, fromUserId);
                var deleteTask = _client.DeleteMessage(chatId, message.Id);
                var notifyTask = _client.SendNotifyMessage(chatId, _templates.Get("LeftMemberNotMemberNotice"));

                await Task.WhenAll(banTask, deleteTask, notifyTask).ConfigureAwait(false);
            }
            else
            {
                // 是回复了频道内容的消息。需进行游客挑战验证，验证通过后才能继续发消息。
                var record = _challengeService.GetRecord(chatId, fromUserId);

                // 考虑到 spam 会拼网速，连续发送消息。
                // 所以使用原子操作保证不会同时发起多个挑战。
                if (!record.InterlockedIsChallanged())
                {
                    const int delay = 30;
                    var spoilerName = from.GetSpoilerName();

                    // 发送挑战消息，要求用户在一定时间内回复正确答案，否则封禁。
                    var challengeText = _templates.Format("LeftMemberChallenge", match => match.Value switch
                    {
                        "{{spoilerName}}" => spoilerName.ToString(),
                        "{{userId}}" => from.Id.ToString(),
                        "{{delay}}" => delay.ToString(),
                        _ => match.Value
                    });
                    var challengeMessage = await _client.SendMessage(
                        chatId, challengeText, parseMode: ParseMode.MarkdownV2,
                        replyParameters: message).ConfigureAwait(false);

                    if (_logger.IsEnabled(LogLevel.Debug)) // 记录发送的挑战消息。
                    {
                        var typeInfo = JsonBotAPI.Options.GetTypeInfo(typeof(Message));
                        var json = JsonSerializer.Serialize(challengeMessage, typeInfo);
                        _logger.LogDebug("Sent message: '{Json}'.", json);
                    }

                    var waitTimeout = TimeSpan.FromSeconds(delay);

                    // 等待用户回复挑战答案。
                    var startingTimestamp = _timeProvider.GetTimestamp();
                    var answerMessage = await record.WaitAnswer(waitTimeout).ConfigureAwait(false);
                    var endingTimestamp = _timeProvider.GetTimestamp();

                    // 删除挑战消息。
                    await _client.DeleteMessage(chatId, challengeMessage.Id).ConfigureAwait(false);

                    if (answerMessage is null || answerMessage.Text is null
                        || !_answers.Contains(answerMessage.Text.Trim()))
                    {
                        // 没有回复、没有文本的消息、错误的答案，视为挑战失败。
                        record.TrySetChallengeResult(false);
                        Log.DeletingMessageChallangeFailed(_logger, fromUserId, message.Id);

                        var banTask = BanMember(chatId, fromUserId);
                        var deleteMessageTask = _client.DeleteMessageIfExists(chatId, message.Id);

                        var notifyText = _templates.Format("LeftMemberBanNotice", match => match.Value switch
                        {
                            "{{spoilerName}}" => spoilerName.ToString(),
                            "{{userId}}" => from.Id.ToString(),
                            _ => match.Value
                        });
                        var notifyTask = _client.SendNotifyMessage(chatId, notifyText, ParseMode.MarkdownV2);

                        await Task.WhenAll(banTask, deleteMessageTask, notifyTask).ConfigureAwait(false);
                    }
                    else
                    {
                        // 挑战成功，记录结果并发送通知。
                        record.TrySetChallengeResult(true);
                        var duration = _timeProvider.GetElapsedTime(startingTimestamp, endingTimestamp);
                        await ChallangeSucceed(chatId, from, duration, answerMessage).ConfigureAwait(false);
                    }
                }
                else 
                {
                    // 已有挑战，将消息作为对挑战的回答传入，并等待挑战结果。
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
            await _client.SendMessage(chatId, _templates.Format("LeftMemberError", match => match.Value switch
            {
                "{{error}}" => e.Message,
                _ => match.Value
            }));
        }

        return true;
    }
}
