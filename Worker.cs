using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Telegram.Bot;
using Telegram.Bot.Types;

namespace TelegramBot;

internal class Worker : IHostedService
{
    private readonly struct ProcessRecord
    {
        public Task? Task { get; init; }
        public long LastAccessed { get; init; }
    }

    private long _lastExpirationScan;
    private readonly ConcurrentDictionary<long, ProcessRecord> _dictionary = new();
    private readonly GracefulShutdownLock _shutdownLock = new();

    private readonly ITelegramBotClient _client;
    private readonly IEnumerable<IUpdateHandler> _handlers;

    private readonly TimeProvider _timeProvider;
    private readonly IOptions<AppOptions> _options;
    private readonly ILogger<Worker> _logger;

    public Worker(ITelegramBotClient client, IEnumerable<IUpdateHandler> handlers,
        TimeProvider timeProvider, IOptions<AppOptions> options, ILogger<Worker> logger)
    {
        _client = client;
        _handlers = handlers;
        _timeProvider = timeProvider;
        _options = options;
        _logger = logger;
    }

    #region IHostedService
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var options = _options.Value;
        var authority = options.BotWebhookAuthority;
        var secretToken = options.BotWebhookSecretToken;

        var webhookUrl = $"https://{authority}/bot";
        await _client.SetWebhook(webhookUrl, secretToken: secretToken, cancellationToken: cancellationToken);
        Log.SetWebhook(_logger, webhookUrl);
    }

    private readonly struct ShutdownProgress : IProgress<long>
    {
        private readonly ILogger _logger;

        public ShutdownProgress(ILogger logger) => _logger = logger;

        public void Report(long value)
        {
            Log.WaitProcessToComplete(_logger, value);
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        try
        {
            var progress = new ShutdownProgress(_logger);
            await _shutdownLock.GracefulShutdown(progress, cancellationToken).ConfigureAwait(false);

            if (_options.Value.DeleteWebhookOnShutdown)
            {
                await _client.DeleteWebhook(cancellationToken: cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Shutdown failed.");
        }
    }
    #endregion

    private async Task ProcessUpdate(Update update)
    {
        if (_logger.IsEnabled(LogLevel.Debug))
        {
            var typeInfo = JsonBotAPI.Options.GetTypeInfo(typeof(Update));
            var updateJson = JsonSerializer.Serialize(update, typeInfo);
            _logger.LogDebug("Recive update: '{Json}'.", updateJson);
        }

        foreach (var handler in _handlers)
        {
            try
            {
                if (await handler.Handle(update).ConfigureAwait(false))
                {
                    return;
                }
            }
            catch (Exception e)
            {
                _logger.LogError(e, "An exception occurred in the update handler.");
            }
        }

        return;
    }

    private Task? StartProcess(Update update)
    {
        if (!_shutdownLock.Enter()) return null;

        return ProcessUpdate(update).ContinueWith(
            static (_, state) =>
            {
                ((GracefulShutdownLock)state!).Exit();
            }, _shutdownLock);
    }

    public async Task<IResult> OnUpdate(Update update)
    {
        var record = _dictionary.AddOrUpdate(update.Id,
            addValueFactory: static (updateId, argument) =>
            {
                var (worker, update) = argument;

                return new ProcessRecord()
                {
                    Task = worker.StartProcess(update),
                    LastAccessed = worker._timeProvider.GetTimestamp()
                };
            },
            updateValueFactory: static (updateId, record, argument) =>
            {
                var (worker, update) = argument;
                return new ProcessRecord()
                {
                    Task = record.Task,
                    LastAccessed = worker._timeProvider.GetTimestamp()
                };
            }, (this, update));

        if (record.Task is null)
        {
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        StartScanForExpiredItemsIfNeeded();

        return Results.NoContent();
    }

    // https://source.dot.net/#Microsoft.Extensions.Caching.Memory/MemoryCache.cs,387
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void StartScanForExpiredItemsIfNeeded()
    {
        var now = _timeProvider.GetTimestamp();

        if (TimeSpan.FromMinutes(1) < _timeProvider.GetElapsedTime(_lastExpirationScan, now))
        {
            _lastExpirationScan = now;
            Task.Factory.StartNew(static state => ((Worker)state!).ScanForExpiredItems(), this,
                CancellationToken.None, TaskCreationOptions.DenyChildAttach, TaskScheduler.Default);
        }
    }

    // https://source.dot.net/#Microsoft.Extensions.Caching.Memory/MemoryCache.cs,464
    private void ScanForExpiredItems()
    {
        var now = _lastExpirationScan = _timeProvider.GetTimestamp();

        foreach (var item in _dictionary)
        {
            var value = item.Value;
            var task = value.Task;

            if (_timeProvider.GetElapsedTime(value.LastAccessed, now) > TimeSpan.FromSeconds(10)
                && task is not null && task.IsCompleted)
            {
                _dictionary.TryRemove(item);
            }
        }
    }
}
