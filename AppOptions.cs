using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;

namespace TelegramBot;

[OptionsValidator]
internal partial class AppOptions : IValidateOptions<AppOptions>
{
    [Required(AllowEmptyStrings = false)]
    public required string BotToken { get; set; }

    [Required(AllowEmptyStrings = false)]
    public required string BotWebhookAuthority { get; set; }

    [Required(AllowEmptyStrings = false)]
    public required string BotWebhookSecretToken { get; set; }

    public bool DeleteWebhookOnShutdown { get; set; }

    public int NotifyAutoDeleteDelay { get; set; } = 60;

    public long BotUserId
    {
        get
        {
            var token = BotWebhookSecretToken.AsSpan();
            var separatorIndex = token.IndexOf(':');
            var userIdSpan = token[..separatorIndex];
            return long.Parse(userIdSpan);
        }
    }
}
