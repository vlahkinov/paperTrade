using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using PaperTrade.Identity.Api;
using PaperTrade.Identity.Infrastructure;

namespace PaperTrade.Identity.Tokens;

internal sealed class AccessTokenIssuer(IOptions<JwtOptions> options, TimeProvider timeProvider)
{
    private readonly JsonWebTokenHandler _handler = new();

    public AccessTokenResponse Issue(PaperTradeUser user, IEnumerable<string> roles)
    {
        var settings = options.Value;
        var issuedAt = timeProvider.GetUtcNow();
        var lifetime = TimeSpan.FromMinutes(settings.AccessTokenMinutes);
        var expiresAt = issuedAt.Add(lifetime);

        var claims = new List<Claim>
        {
            new(PaperTradeClaimTypes.Subject, user.Id.ToString()),
            new(PaperTradeClaimTypes.Email, user.Email ?? string.Empty),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };
        claims.AddRange(roles.Select(role => new Claim(PaperTradeClaimTypes.Role, role)));

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = settings.Issuer,
            Audience = settings.Audience,
            Subject = new ClaimsIdentity(claims),
            IssuedAt = issuedAt.UtcDateTime,
            NotBefore = issuedAt.UtcDateTime,
            Expires = expiresAt.UtcDateTime,
            SigningCredentials = new SigningCredentials(
                CreateSigningKey(settings.SigningKey),
                SecurityAlgorithms.HmacSha256)
        };

        return new AccessTokenResponse(
            _handler.CreateToken(descriptor),
            "Bearer",
            (int)lifetime.TotalSeconds,
            expiresAt);
    }

    internal static SymmetricSecurityKey CreateSigningKey(string signingKey) =>
        new(Encoding.UTF8.GetBytes(signingKey));
}
