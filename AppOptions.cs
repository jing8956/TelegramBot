using System.ComponentModel.DataAnnotations;

namespace TelegramBot;

internal class AppOptions
{
    [Required(AllowEmptyStrings = false)]
    public required string BotToken { get; set; }

    [Required(AllowEmptyStrings = false)]
    public required string BotWebhookAuthority { get; set; }

    [Required(AllowEmptyStrings = false)]
    public required string BotWebhookSecretToken { get; set; }

    public bool DeleteWebhookOnShutdown { get; set; }

    public int NotifyAutoDeleteDelay { get; set; } = 60;

    public string MessageTemplateDirectory { get; set; } = "/etc/jing8956/telegram_bot.d";
}
