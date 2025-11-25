using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Telegram.Bot;
using Telegram.Bot.Types;

namespace TelegramBot;

internal class Worker : IHostedService
{
    private readonly TelegramBotClient _bot;
    private readonly IMemoryCache _cache;
    private readonly IOptions<AppOptions> _options;
    private readonly ILogger<Worker> _logger;

    // [API Proposal]: Interlocked operation should allow for nint
    // https://github.com/dotnet/runtime/issues/67808
    private long _remainingToComplete;

    private SpinLock _stoppingLock = new();
    private bool _stopping;

    public Worker(TelegramBotClient client, IMemoryCache cache,
        IOptions<AppOptions> options, ILogger<Worker> logger)
    {
        _bot = client;
        _cache = cache;
        _options = options;
        _logger = logger;
    }

    #region IHostedService
    private async ValueTask SetWebhook(CancellationToken cancellationToken = default)
    {
        var options = _options.Value;
        var authority = options.BotWebhookAuthority;
        var secretToken = options.BotWebhookSecretToken;

        var webhookUrl = $"https://{authority}/bot";
        await _bot.SetWebhook(webhookUrl, secretToken: secretToken, cancellationToken: cancellationToken);
        Log.SetWebhook(_logger, webhookUrl);
    }
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await SetWebhook(cancellationToken).ConfigureAwait(false);
    }
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        var lockTaken = false;
        try
        {
            _stoppingLock.Enter(ref lockTaken);
            _stopping = true;
        }
        finally
        {
            if (lockTaken) _stoppingLock.Exit();
        }

        var remainingToComplete = _remainingToComplete;
        while(remainingToComplete > 0)
        {
            Log.WaitProcessToComplete(_logger, remainingToComplete);
            await Task.Delay(1000, cancellationToken).ConfigureAwait(false);
            remainingToComplete = _remainingToComplete;
        }

        if (_options.Value.DeleteWebhookOnShutdown)
        {
            await _bot.DeleteWebhook(cancellationToken: cancellationToken).ConfigureAwait(false);
        }
    }
    #endregion

    private Task<Message> HandlerMessageFailed(Exception exception, long chatId, int messageId)
    {
        Log.HandlerMessageFailed(_logger, exception, messageId);
        return _bot.SendMessage(chatId, $"报错ㄌ：\"{exception.Message}\"。");
    }

    private async Task DeleteLeftMemberMessage(long chatId, int messageId)
    {
        Log.DeletingMessage(_logger, messageId);
        await _bot.DeleteMessage(chatId, messageId).ConfigureAwait(false);

        var delay = _options.Value.NotifyAutoDeleteDelay;

        if (delay == 0) return;
        var notify = await _bot.SendMessage(chatId, "已删除一条非成员消息。").ConfigureAwait(false);

        if (delay == Timeout.Infinite) return;
        await Task.Delay(TimeSpan.FromSeconds(delay)).ConfigureAwait(false);
        await _bot.DeleteMessage(chatId, notify.Id).ConfigureAwait(false);
    }
    private Task BanChatMember(long chatId, long userId)
    {
        var untilDate = DateTime.UtcNow.AddHours(12);
        return _bot.BanChatMember(chatId, userId, untilDate, true);
    }
    private async ValueTask<bool> IsLeftMember(long chatId, long userId)
    {
        var member = await _bot.GetChatMember(chatId, userId).ConfigureAwait(false);

        if (_logger.IsEnabled(LogLevel.Debug))
        {
            var typeInfo = JsonBotAPI.Options.GetTypeInfo(typeof(ChatMember));
            var memberJson = JsonSerializer.Serialize(member, typeInfo);
            _logger.LogDebug("Get member result '{Json}'.", memberJson);
        }

        return member.Status == Telegram.Bot.Types.Enums.ChatMemberStatus.Left;
    }
    private async ValueTask DeleteMessageIfLeftMember(Message message)
    {
        if (message.From is null) return;
        if (message.ReplyToMessage != null) return;

        var fromUserId = message.From.Id;
        var chatId = message.Chat.Id;

        try
        {
            if (await IsLeftMember(chatId, fromUserId))
            {
                var task1 = DeleteLeftMemberMessage(chatId, message.Id);
                var task2 = BanChatMember(chatId, fromUserId);
                await Task.WhenAll(task1, task2).ConfigureAwait(false);
            }
        }
        catch (Exception e)
        {
            await HandlerMessageFailed(e, chatId, message.Id).ConfigureAwait(false);
        }
    }

    private async ValueTask ReplayStickerFile(Message message)
    {
        if (message.Sticker is not null)
        {
            var chatId = message.Chat.Id;

            try
            {
                var fileId = message.Sticker.FileId;
                using var file = new MemoryStream();
                var fileInfo = await _bot.GetInfoAndDownloadFile(fileId, file).ConfigureAwait(false);

                file.Position = 0;
                var fileName = Path.GetFileName(fileInfo.FilePath);
                var inputFile = InputFile.FromStream(file, fileName);
                await _bot.SendDocument(chatId, inputFile,
                    disableContentTypeDetection: true,
                    replyParameters: new ReplyParameters() { MessageId = message.Id }
                ).ConfigureAwait(false);
            }
            catch (Exception e)
            {
                await HandlerMessageFailed(e, chatId, message.Id).ConfigureAwait(false);
            }
        }
    }

    private async Task ProcessUpdate(Update update)
    {
        if (_logger.IsEnabled(LogLevel.Debug))
        {
            var typeInfo = JsonBotAPI.Options.GetTypeInfo(typeof(Update));
            var updateJson = JsonSerializer.Serialize(update, typeInfo);
            _logger.LogDebug("Recive update: '{Json}'.", updateJson);
        }

        if (update.Message is null) return;
        var message = update.Message;

        // if (message.Chat.Username == "kancollekure")
        // {
        //     await DeleteMessageIfLeftMember(message).ConfigureAwait(false);
        // }

        if (message.Chat.Type == Telegram.Bot.Types.Enums.ChatType.Private)
        {
            await ReplayStickerFile(message).ConfigureAwait(false);
        }
    }

    public bool OnUpdate(Update update)
        => _cache.GetOrCreate($"TelegramUpdate_{update.Id}",
            _ =>
            {
                var lockTaken = false;
                try
                {
                    _stoppingLock.Enter(ref lockTaken);
                    if (_stopping) return false;
                    Interlocked.Increment(ref _remainingToComplete);
                }
                finally
                {
                    if (lockTaken) _stoppingLock.Exit();
                }

                Task.Run(() => ProcessUpdate(update)).ContinueWith(
                    static (task, state) =>
                    {
                        var worker = (Worker)state!;
                        if (task.IsFaulted)
                        {
                            worker._logger.LogError(task.Exception, "Unhandled exception.");
                        }
                        Interlocked.Decrement(ref worker._remainingToComplete);
                    }, this);

                return true;
            });
}
