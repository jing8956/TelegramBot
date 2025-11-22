using System.Collections.Concurrent;
using System.IO.Pipelines;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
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

    private readonly Channel<Task> _channel;
    private readonly Task _waitAllProcessCompleted;

    public Worker(TelegramBotClient client, IMemoryCache cache,
        IOptions<AppOptions> options, ILogger<Worker> logger)
    {
        _bot = client;
        _cache = cache;
        _options = options;
        _logger = logger;

        _channel = Channel.CreateUnbounded<Task>();
        _waitAllProcessCompleted = Task.Run(WatiAllProcessCompleted);
    }

    #region IHostedService
    private async ValueTask SetWebhook(CancellationToken cancellationToken = default)
    {
        var authority = _options.Value.BotWebhookAuthority;
        var secretToken = _options.Value.BotWebhookSecretToken;

        var webhookUrl = $"https://{authority}/bot";
        await _bot.SetWebhook(webhookUrl, secretToken: secretToken, cancellationToken: cancellationToken);
        Log.SetWebhook(_logger, webhookUrl);
    }
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await SetWebhook(cancellationToken);
    }
    private async Task WatiAllProcessCompleted()
    {
        var reader = _channel.Reader;
        await foreach (var task in reader.ReadAllAsync())
        {
            try
            {
                await task;
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Unhandled exception.");
            }
        }
    }
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        _channel.Writer.Complete();
        await _waitAllProcessCompleted;

        if (_options.Value.DeleteWebhookOnShutdown)
        {
            await _bot.DeleteWebhook(cancellationToken: cancellationToken);
        }
    }
    #endregion

    private Task<Message> HandlerMessageFailed(Exception exception, long chatId, int messageId)
    {
        Log.HandlerMessageFailed(_logger, exception, messageId);
        return _bot.SendMessage(chatId, $"报错ㄌ：\"{exception.Message}\"。");
    }

    private async ValueTask DeleteLeftMemberMessage(long chatId, int messageId)
    {
        Log.DeletingMessage(_logger, messageId);
        await _bot.DeleteMessage(chatId, messageId);

        var delay = _options.Value.NotifyAutoDeleteDelay;

        if (delay == 0) return;
        var notify = await _bot.SendMessage(chatId, "已删除一条非成员消息。");

        if (delay == Timeout.Infinite) return;
        await Task.Delay(TimeSpan.FromSeconds(delay));
        await _bot.DeleteMessage(chatId, notify.Id);
    }
    private async ValueTask<bool> IsLeftMember(long chatId, long userId)
    {
        var member = await _bot.GetChatMember(chatId, userId);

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
                await DeleteLeftMemberMessage(chatId, message.Id);
            }
        }
        catch (Exception e)
        {
            await HandlerMessageFailed(e, chatId, message.Id);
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
                var fileInfo = await _bot.GetInfoAndDownloadFile(fileId, file);

                file.Position = 0;
                var fileName = Path.GetFileName(fileInfo.FilePath);
                var inputFile = InputFile.FromStream(file, fileName);
                await _bot.SendDocument(chatId, inputFile,
                    disableContentTypeDetection: true,
                    replyParameters: new ReplyParameters() { MessageId = message.Id });
            }
            catch (Exception e)
            {
                await HandlerMessageFailed(e, chatId, message.Id);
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

        if (message.Chat.Username == "kancollekure")
        {
            await DeleteMessageIfLeftMember(message);
        }

        if (message.Chat.Type == Telegram.Bot.Types.Enums.ChatType.Private)
        {
            await ReplayStickerFile(message);
        }
    }

    public Task OnUpdate(Update update)
        => _cache.GetOrCreate($"TelegramUpdate_{update.Id}", _ =>
        {
            var task = ProcessUpdate(update);
            return _channel.Writer.WriteAsync(task).AsTask();
        }) ?? throw new NullReferenceException();
}
