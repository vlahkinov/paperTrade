using System.Security.Claims;

namespace PaperTrade.Onboarding.Api;

internal static class ClaimsPrincipalExtensions
{
    private const string SubjectClaimType = "sub";

    public static Guid GetClientId(this ClaimsPrincipal principal) =>
        Guid.Parse(principal.FindFirstValue(SubjectClaimType)
            ?? throw new InvalidOperationException("The authenticated user has no subject claim."));
}
