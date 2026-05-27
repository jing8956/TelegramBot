using Microsoft.Extensions.Options;

namespace TelegramBot;

[OptionsValidator]
internal partial class AppValidateOptions : IValidateOptions<AppOptions>
{

}
