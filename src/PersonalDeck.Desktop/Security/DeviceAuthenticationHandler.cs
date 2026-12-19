using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using PersonalDeck.Application.Pairing;
using PersonalDeck.Core.Interfaces;

namespace PersonalDeck.Desktop.Security;

public sealed class DeviceAuthenticationHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string SchemeName = "PersonalDeckDevice";

    private readonly IDeviceStore _deviceStore;
    private readonly ITokenIssuer _tokenIssuer;

    public DeviceAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        IDeviceStore deviceStore,
        ITokenIssuer tokenIssuer)
        : base(options, logger, encoder)
    {
        _deviceStore = deviceStore;
        _tokenIssuer = tokenIssuer;
    }

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var authHeader = Request.Headers.Authorization.ToString();
        if (string.IsNullOrWhiteSpace(authHeader) ||
            !authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return AuthenticateResult.NoResult();
        }

        var token = authHeader["Bearer ".Length..].Trim();
        if (string.IsNullOrWhiteSpace(token))
            return AuthenticateResult.Fail("Empty device token.");

        var tokenHash = _tokenIssuer.ComputeTokenHash(token);
        var device = await _deviceStore.FindByTokenHashAsync(tokenHash, Context.RequestAborted).ConfigureAwait(false);
        if (device is null || device.IsRevoked)
            return AuthenticateResult.Fail("Invalid or revoked device token.");

        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, device.DeviceId),
            new Claim(ClaimTypes.Name, device.DeviceName)
        };
        var identity = new ClaimsIdentity(claims, SchemeName);
        var principal = new ClaimsPrincipal(identity);
        var ticket = new AuthenticationTicket(principal, SchemeName);

        return AuthenticateResult.Success(ticket);
    }
}
