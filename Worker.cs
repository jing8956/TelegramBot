using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Telegram.Bot;
using Telegram.Bot.Types;
using TelegramBot.Handlers;

namespace TelegramBot;

internal class Worker : IHostedService
{
    private readonly ITelegramBotClient _client;
    private readonly IEnumerable<IUpdateHandler> _handlers;

    private readonly IMemoryCache _cache;
    private readonly GracefulShutdownLock _shutdownLock;

    private readonly IOptions<AppOptions> _options;
    private readonly ILogger<Worker> _logger;

    public Worker(ITelegramBotClient client, IEnumerable<IUpdateHandler> handlers, IMemoryCache cache,
        GracefulShutdownLock shutdownLock,  IOptions<AppOptions> options, ILogger<Worker> logger)
    {
        _client = client;
        _handlers = handlers;
        _cache = cache;
        _shutdownLock = shutdownLock;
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

    private class GracefulShutdownProgress : IProgress<long>
    {
        private readonly ILogger _logger;
        public GracefulShutdownProgress(ILogger logger) => _logger = logger;
        public void Report(long value) => Log.WaitProcessToComplete(_logger, value);
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        try
        {
            var progress = new GracefulShutdownProgress(_logger);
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
    }

    public bool OnUpdate(Update update)
        => _cache.GetOrCreate($"TelegramUpdate_{update.Id}",
            _ =>
            {
                if (!_shutdownLock.Enter()) return false;

                Task.Run(() => ProcessUpdate(update))
                .ContinueWith(static (task, state) =>
                    {
                        var logger = (ILogger)state!;
                        if (task.IsFaulted)
                        {
                            logger.LogError(task.Exception, "Unhandled exception.");
                        }
                    }, _logger)
                .ContinueWith(static (task, state) =>
                    {
                        var @lock = (GracefulShutdownLock)state!;
                        @lock.Exit();
                    }, _shutdownLock);

                return true;
            });
}
