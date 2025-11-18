using Microsoft.AspNetCore.Authentication;

namespace TelegramBot;

internal class HeaderAuthenticationSchemeOptions : AuthenticationSchemeOptions
{
    public string Header { get; set; } = default!;
    public string Value { get; set; } = default!;

    public override void Validate()
    {
        if (Header is null) throw new NullReferenceException();
        if (Value is null) throw new NullReferenceException();
    }
}
