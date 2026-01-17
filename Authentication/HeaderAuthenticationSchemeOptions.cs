using Microsoft.AspNetCore.Authentication;

namespace TelegramBot.Authentication;

internal class HeaderAuthenticationSchemeOptions : AuthenticationSchemeOptions
{
    public string Header { get; set; } = default!;
    public string Value { get; set; } = default!;

    public string? Name { get; set; }
    public string? Role { get; set; }

    public override void Validate()
    {
        if (Header is null) throw new NullReferenceException();
        if (Value is null) throw new NullReferenceException();
    }
}
