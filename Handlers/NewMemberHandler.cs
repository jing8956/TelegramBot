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
    private readonly MessageTemplateService _templates;

    private readonly ITelegramBotClient _client;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger _logger;

    public NewMemberHandler(MemberStatusCacheService cacheService, NewMemberChallengeService challengeService,
        ITelegramBotClient client, TimeProvider timeProvider, MessageTemplateService templates, ILogger<NewMemberHandler> logger)
    {
        _cacheService = cacheService;
        _challengeService = challengeService;
        _templates = templates;

        _client = client;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    private async Task BanMember(Chat chat, User from)
    {
        var chatId = chat.Id;
        var userId = from.Id;

        var banTask = _client.BanChatMemberDefault(chatId, from.Id);

        var spoilerName = from.GetSpoilerName();
        var notifyText = _templates.Format("NewMemberBanNotice", match => match.Value switch
        {
            "{{spoilerName}}" => spoilerName.ToString(),
            "{{userId}}" => from.Id.ToString(),
            _ => match.Value
        });
        var notifyTask = _client.SendNotifyMessage(chatId, notifyText, ParseMode.MarkdownV2);

        _cacheService.DeleteCache(chatId, userId);

        await Task.WhenAll(banTask, notifyTask).ConfigureAwait(false);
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


        var notifyText = _templates.Format("NewMemberSuccess", match => match.Value switch
        {
            "{{name}}" => name.ToString(),
            "{{userId}}" => from.Id.ToString(),
            "{{duration}}" => duration.ToString(durationFormat),
            _ => match.Value
        });
        var notifyDelay = TimeSpan.FromSeconds(30);
        await _client.SendNotifyMessage(chat.Id, notifyText,
            ParseMode.MarkdownV2, delay: notifyDelay).ConfigureAwait(false);
    }

    private Task SetNewMemberTag(Chat chat, User user)
    {
        return _client.SetChatMemberTag(chat, user.Id, "新成员");
    }

    private static readonly SearchValues<string> _answers = SearchValues.Create([
        "35w", "35W", "三十五万", "三十五萬", "35万", "35萬", "350000", "350,000", "350k", "350K",
        "0.3w", "0.3W", "三千", "三仟", "3千","3仟", "3000", "3,000", "3k", "3K",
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

            const int delay = 3;
            var spoilerName = from.GetSpoilerName();

            var challengeText = _templates.Format("NewMemberChallenge", match => match.Value switch
            {
                "{{spoilerName}}" => spoilerName.ToString(),
                "{{userId}}" => from.Id.ToString(),
                "{{delay}}" => delay.ToString(),
                _ => match.Value
            });
            var challengeMessage = await _client.SendMessage(chat, challengeText, parseMode: ParseMode.MarkdownV2);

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

                var setNewMemberTagTask = SetNewMemberTag(chat, from);
                var challangeSucceedTask = ChallangeSucceed(chat, from, duration);
                await Task.WhenAll(setNewMemberTagTask, challangeSucceedTask);
            }
        }
        catch (Exception e)
        {
            Log.HandlerUpdateFailed(_logger, e, update.Id);
            await _client.SendMessage(chat, _templates.Format("NewMemberError", match => match.Value switch
            {
                "{{error}}" => e.Message,
                _ => match.Value
            }));
        }

        return true;
    }

    public async ValueTask<bool> Handle(Message message)
    {
        var chat = message.Chat;
        if (!EnabledGroupId.Contains(chat.Id)) return false;

        if (message.From is null) return false;
        if (message.NewChatMembers != null) return false; // 群组默认开启入群通知，会抢答挑战。

        var from = message.From;

        try
        {
            var record = _challengeService.GetRecord(chat, from);
            var answer = message.Text;

            if (!await record.WaitChallenge(answer, TimeSpan.FromSeconds(10)))
            {
                Log.DeletingMessageChallangeFailed(_logger, from.Id, message.Id); ;
                await _client.DeleteMessage(chat, message.Id);
                return true;
            }
        }
        catch (Exception e)
        {
            Log.HandlerMessageFailed(_logger, e, message.Id);
            await _client.SendMessage(chat, _templates.Format("NewMemberError", match => match.Value switch
            {
                "{{error}}" => e.Message,
                _ => match.Value
            }));
        }

        return false;
    }
}
