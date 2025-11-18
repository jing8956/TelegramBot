using System.Runtime.InteropServices;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace TelegramBot;

internal class HeaderAuthenticationHandler : AuthenticationHandler<HeaderAuthenticationSchemeOptions>
{
    public HeaderAuthenticationHandler(IOptionsMonitor<HeaderAuthenticationSchemeOptions> options,
        ILoggerFactory logger, UrlEncoder encoder) : base(options, logger, encoder)
    {

    }

    static bool SecureEquals(string a, string b)
    {
        if (a.Length != b.Length) return false;
        var aBytes = MemoryMarshal.AsBytes(a.AsSpan());
        var bBytes = MemoryMarshal.AsBytes(b.AsSpan());
        return CryptographicOperations.FixedTimeEquals(aBytes, bBytes);
    }

    private AuthenticateResult HandleAuthenticate()
    {
        if (!Request.Headers.TryGetValue(Options.Header, out var secretTokenValues))
        {
            return AuthenticateResult.NoResult();
        }
        var actualToken = secretTokenValues.ToString();
        var secretToken = Options.Value;

        if (SecureEquals(actualToken, secretToken))
        {
            var claimsPrincipal = new ClaimsPrincipal();
            var ticket = new AuthenticationTicket(claimsPrincipal, Scheme.Name);
            return AuthenticateResult.Success(ticket);
        }
        else
        {
            return AuthenticateResult.Fail("Invalid Secret Token.");
        }
    }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        => Task.FromResult(HandleAuthenticate());
}
