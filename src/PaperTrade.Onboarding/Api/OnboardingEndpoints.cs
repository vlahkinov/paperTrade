using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using PaperTrade.Onboarding.Domain;
using PaperTrade.Onboarding.Infrastructure;
using TransitionResult = Microsoft.AspNetCore.Http.HttpResults.Results<
    Microsoft.AspNetCore.Http.HttpResults.Ok<PaperTrade.Onboarding.Api.OnboardingApplicationResponse>,
    Microsoft.AspNetCore.Http.HttpResults.NotFound,
    Microsoft.AspNetCore.Http.HttpResults.ProblemHttpResult,
    Microsoft.AspNetCore.Http.HttpResults.ValidationProblem>;

namespace PaperTrade.Onboarding.Api;

internal static class OnboardingEndpoints
{
    private const string CompliancePolicy = "Compliance";
    private const int MaxReviewQueueSize = 100;

    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var client = endpoints.MapGroup("/api/onboarding")
            .WithTags("Onboarding")
            .RequireAuthorization();
        client.MapPost("/", Register);
        client.MapGet("/me", GetMine);
        client.MapGet("/{id:guid}", GetById);
        client.MapPost("/{id:guid}/documents", SubmitDocuments);

        var admin = endpoints.MapGroup("/api/admin/onboarding")
            .WithTags("Onboarding administration")
            .RequireAuthorization(CompliancePolicy);
        admin.MapGet("/", ListForReview);
        admin.MapPost("/{id:guid}/verify", Verify);
        admin.MapPost("/{id:guid}/reject", Reject);
    }

    private static async Task<Results<Created<OnboardingApplicationResponse>, ProblemHttpResult>> Register(
        ClaimsPrincipal user,
        OnboardingDbContext db,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var clientId = user.GetClientId();

        if (await db.Applications.AnyAsync(x => x.ClientId == clientId, cancellationToken))
        {
            return ApplicationAlreadyExists();
        }

        var application = OnboardingApplication.Register(clientId, timeProvider.GetUtcNow());
        db.Applications.Add(application);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return ApplicationAlreadyExists();
        }

        return TypedResults.Created(
            $"/api/onboarding/{application.Id}",
            OnboardingApplicationResponse.From(application));
    }

    private static async Task<Results<Ok<OnboardingApplicationResponse>, NotFound>> GetMine(
        ClaimsPrincipal user,
        OnboardingDbContext db,
        CancellationToken cancellationToken)
    {
        var clientId = user.GetClientId();
        var application = await db.Applications
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.ClientId == clientId, cancellationToken);

        return application is null
            ? TypedResults.NotFound()
            : TypedResults.Ok(OnboardingApplicationResponse.From(application));
    }

    private static async Task<Results<Ok<OnboardingApplicationResponse>, NotFound>> GetById(
        Guid id,
        ClaimsPrincipal user,
        OnboardingDbContext db,
        CancellationToken cancellationToken)
    {
        var clientId = user.GetClientId();
        var application = await db.Applications
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == id && x.ClientId == clientId, cancellationToken);

        return application is null
            ? TypedResults.NotFound()
            : TypedResults.Ok(OnboardingApplicationResponse.From(application));
    }

    private static async Task<Ok<List<OnboardingApplicationResponse>>> ListForReview(
        OnboardingDbContext db,
        CancellationToken cancellationToken,
        KycStatus status = KycStatus.DocumentsSubmitted)
    {
        var applications = await db.Applications
            .AsNoTracking()
            .Where(x => x.Status == status)
            .OrderBy(x => x.LastUpdatedAt)
            .Take(MaxReviewQueueSize)
            .ToListAsync(cancellationToken);

        return TypedResults.Ok(applications.Select(OnboardingApplicationResponse.From).ToList());
    }

    private static Task<TransitionResult> SubmitDocuments(
        Guid id,
        ClaimsPrincipal user,
        OnboardingDbContext db,
        TimeProvider timeProvider,
        CancellationToken cancellationToken) =>
        ApplyTransitionAsync(
            id,
            user.GetClientId(),
            db,
            application => application.SubmitDocuments(timeProvider.GetUtcNow()),
            cancellationToken);

    private static Task<TransitionResult> Verify(
        Guid id,
        OnboardingDbContext db,
        TimeProvider timeProvider,
        CancellationToken cancellationToken) =>
        ApplyTransitionAsync(
            id,
            ownerClientId: null,
            db,
            application => application.Verify(timeProvider.GetUtcNow()),
            cancellationToken);

    private static Task<TransitionResult> Reject(
        Guid id,
        RejectApplicationRequest request,
        OnboardingDbContext db,
        TimeProvider timeProvider,
        CancellationToken cancellationToken) =>
        ApplyTransitionAsync(
            id,
            ownerClientId: null,
            db,
            application => application.Reject(request.Reason!, timeProvider.GetUtcNow()),
            cancellationToken);

    private static async Task<TransitionResult> ApplyTransitionAsync(
        Guid id,
        Guid? ownerClientId,
        OnboardingDbContext db,
        Action<OnboardingApplication> transition,
        CancellationToken cancellationToken)
    {
        var application = await db.Applications.SingleOrDefaultAsync(
            x => x.Id == id && (ownerClientId == null || x.ClientId == ownerClientId),
            cancellationToken);
        if (application is null)
        {
            return TypedResults.NotFound();
        }

        try
        {
            transition(application);
        }
        catch (InvalidOperationException exception)
        {
            return TypedResults.Problem(
                title: "Invalid status transition",
                detail: exception.Message,
                statusCode: StatusCodes.Status409Conflict);
        }
        catch (ArgumentException exception)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                [exception.ParamName ?? "request"] = [exception.Message]
            });
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return TypedResults.Problem(
                title: "Concurrent update",
                detail: "The application was changed by another request. Reload it and try again.",
                statusCode: StatusCodes.Status409Conflict);
        }

        return TypedResults.Ok(OnboardingApplicationResponse.From(application));
    }

    private static ProblemHttpResult ApplicationAlreadyExists() =>
        TypedResults.Problem(
            title: "Application already exists",
            detail: "This client already has an onboarding application.",
            statusCode: StatusCodes.Status409Conflict);
}
