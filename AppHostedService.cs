using Microsoft.Extensions.Options;
using Telegram.Bot;
using Telegram.Bot.Types.Enums;

namespace TelegramBot;

internal class AppHostedService : IHostedService
{
    private readonly TelegramBotClient _client;
    private readonly IOptions<AppOptions> _options;
    private readonly ILogger<AppHostedService> _logger;

    public AppHostedService(TelegramBotClient client,
        IOptions<AppOptions> options, ILogger<AppHostedService> logger)
    {
        _client = client;
        _options = options;
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var authority = _options.Value.BotWebhookAuthority;
        var secretToken = _options.Value.BotWebhookSecretToken;

        var webhookUrl = $"https://{authority}/bot";
        await _client.SetWebhook(webhookUrl, secretToken: secretToken, cancellationToken: cancellationToken);

        if (_logger.IsEnabled(LogLevel.Information))
        {
            _logger.LogInformation("Webhook set to '{WebHookUrl}'.", webhookUrl);
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_options.Value.DeleteWebhookOnShutdown)
        {
            await _client.DeleteWebhook(cancellationToken: cancellationToken);
        }
    }
}
