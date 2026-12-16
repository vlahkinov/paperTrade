using Microsoft.Extensions.Time.Testing;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using PaperTrade.Identity.Infrastructure;
using PaperTrade.Identity.Tokens;

namespace PaperTrade.Identity.UnitTests;

public sealed class AccessTokenIssuerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);

    private static readonly JwtOptions Options = new()
    {
        Issuer = "PaperTrade",
        Audience = "PaperTrade.Api",
        SigningKey = "unit-test-signing-key-that-is-long-enough",
        AccessTokenMinutes = 60
    };

    private readonly PaperTradeUser _user = new()
    {
        Id = Guid.NewGuid(),
        Email = "client@papertrade.test",
        UserName = "client@papertrade.test"
    };

    [Fact]
    public void Token_contains_the_user_id_email_and_roles()
    {
        var issuer = CreateIssuer();

        var response = issuer.Issue(_user, [PaperTradeRoles.Compliance]);

        var token = new JsonWebToken(response.AccessToken);
        Assert.Equal(_user.Id.ToString(), token.Subject);
        Assert.Equal(_user.Email, token.GetClaim(PaperTradeClaimTypes.Email).Value);
        Assert.Equal(PaperTradeRoles.Compliance, token.GetClaim(PaperTradeClaimTypes.Role).Value);
        Assert.Equal("PaperTrade", token.Issuer);
        Assert.Contains("PaperTrade.Api", token.Audiences);
    }

    [Fact]
    public void Token_expires_after_the_configured_lifetime()
    {
        var issuer = CreateIssuer();

        var response = issuer.Issue(_user, []);

        var token = new JsonWebToken(response.AccessToken);
        Assert.Equal(Now.AddMinutes(60).UtcDateTime, token.ValidTo);
        Assert.Equal(3600, response.ExpiresIn);
        Assert.Equal("Bearer", response.TokenType);
    }

    [Fact]
    public async Task Token_is_rejected_when_validated_with_a_different_key()
    {
        var issuer = CreateIssuer();
        var response = issuer.Issue(_user, []);

        var result = await new JsonWebTokenHandler().ValidateTokenAsync(
            response.AccessToken,
            new TokenValidationParameters
            {
                ValidIssuer = Options.Issuer,
                ValidAudience = Options.Audience,
                IssuerSigningKey = AccessTokenIssuer.CreateSigningKey("a-completely-different-signing-key-value"),
                ValidateLifetime = false
            });

        Assert.False(result.IsValid);
    }

    private static AccessTokenIssuer CreateIssuer() =>
        new(Microsoft.Extensions.Options.Options.Create(Options), new FakeTimeProvider(Now));
}
