using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using PaperTrade.Identity.Infrastructure;
using PaperTrade.Identity.Tokens;

namespace PaperTrade.Identity.Api;

internal static class AuthEndpoints
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var auth = endpoints.MapGroup("/api/auth").WithTags("Authentication");
        auth.MapPost("/register", Register);
        auth.MapPost("/login", Login);
        auth.MapGet("/me", Me).RequireAuthorization();
    }

    private static async Task<Results<Created<UserResponse>, ValidationProblem>> Register(
        RegisterRequest request,
        UserManager<PaperTradeUser> userManager)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrEmpty(request.Password))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                ["credentials"] = ["Email and password are required."]
            });
        }

        var email = request.Email.Trim();
        var user = new PaperTradeUser { UserName = email, Email = email };

        var result = await userManager.CreateAsync(user, request.Password);
        if (!result.Succeeded)
        {
            return TypedResults.ValidationProblem(ToValidationErrors(result));
        }

        return TypedResults.Created("/api/auth/me", new UserResponse(user.Id, email, []));
    }

    private static async Task<Results<Ok<AccessTokenResponse>, ProblemHttpResult>> Login(
        LoginRequest request,
        UserManager<PaperTradeUser> userManager,
        SignInManager<PaperTradeUser> signInManager,
        AccessTokenIssuer tokenIssuer)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrEmpty(request.Password))
        {
            return InvalidCredentials();
        }

        var user = await userManager.FindByEmailAsync(request.Email.Trim());
        if (user is null)
        {
            return InvalidCredentials();
        }

        var result = await signInManager.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: true);
        if (!result.Succeeded)
        {
            return InvalidCredentials();
        }

        var roles = await userManager.GetRolesAsync(user);
        return TypedResults.Ok(tokenIssuer.Issue(user, roles));
    }

    private static async Task<Results<Ok<UserResponse>, NotFound>> Me(
        ClaimsPrincipal principal,
        UserManager<PaperTradeUser> userManager)
    {
        var user = await userManager.FindByIdAsync(principal.FindFirstValue(PaperTradeClaimTypes.Subject)!);
        if (user is null)
        {
            return TypedResults.NotFound();
        }

        var roles = await userManager.GetRolesAsync(user);
        return TypedResults.Ok(new UserResponse(user.Id, user.Email!, roles.ToList()));
    }

    private static ProblemHttpResult InvalidCredentials() =>
        TypedResults.Problem(
            title: "Invalid email or password",
            statusCode: StatusCodes.Status401Unauthorized);

    private static Dictionary<string, string[]> ToValidationErrors(IdentityResult result) =>
        result.Errors
            .GroupBy(error => error.Code.StartsWith("Password", StringComparison.Ordinal) ? "password" : "email")
            .ToDictionary(group => group.Key, group => group.Select(error => error.Description).ToArray());
}
