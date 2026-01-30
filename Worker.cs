using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Telegram.Bot;
using Telegram.Bot.Types;
using TelegramBot.Caching;

namespace TelegramBot;

internal partial class Worker : IHostedService
{
    private readonly GracefulShutdownLock _shutdownLock;
    private readonly ISlidingCache<Key, Task?> _cache;

    private readonly ITelegramBotClient _client;
    private readonly IEnumerable<IUpdateHandler> _handlers;

    private readonly IOptions<AppOptions> _options;
    private readonly ILogger _logger;

    public Worker(IMeterFactory meterFactory, ISlidingCacheFactory cacheFactory,
        ITelegramBotClient client, IEnumerable<IUpdateHandler> handlers,
        IOptions<AppOptions> options, ILogger<Worker> logger)
    {
        _shutdownLock = new GracefulShutdownLock(meterFactory);
        _cache = cacheFactory.Create<Key, Task?>();
        _client = client;
        _handlers = handlers;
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

    private Task? StartProcess(Key key)
    {
        if (!_shutdownLock.Enter()) return null;

        return ProcessUpdate(key.Update).ContinueWith(
            static (_, state) =>
            {
                ((GracefulShutdownLock)state!).Exit();
            }, _shutdownLock);
    }

    public async Task<IResult> OnUpdate(Update update)
    {
        var key = new Key() { Update = update };

        var task = _cache.GetOrCreate(key, StartProcess);

        if (task is null)
        {
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }

        return Results.NoContent();
    }
}
