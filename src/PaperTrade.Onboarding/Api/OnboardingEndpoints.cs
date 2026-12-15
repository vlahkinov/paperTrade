using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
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
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        var client = endpoints.MapGroup("/api/onboarding").WithTags("Onboarding");
        client.MapPost("/", Register);
        client.MapGet("/{id:guid}", GetById);
        client.MapPost("/{id:guid}/documents", SubmitDocuments);

        var admin = endpoints.MapGroup("/api/admin/onboarding").WithTags("Onboarding administration");
        admin.MapPost("/{id:guid}/verify", Verify);
        admin.MapPost("/{id:guid}/reject", Reject);
    }

    private static async Task<Created<OnboardingApplicationResponse>> Register(
        OnboardingDbContext db,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var application = OnboardingApplication.Register(Guid.NewGuid(), timeProvider.GetUtcNow());

        db.Applications.Add(application);
        await db.SaveChangesAsync(cancellationToken);

        return TypedResults.Created(
            $"/api/onboarding/{application.Id}",
            OnboardingApplicationResponse.From(application));
    }

    private static async Task<Results<Ok<OnboardingApplicationResponse>, NotFound>> GetById(
        Guid id,
        OnboardingDbContext db,
        CancellationToken cancellationToken)
    {
        var application = await db.Applications
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == id, cancellationToken);

        return application is null
            ? TypedResults.NotFound()
            : TypedResults.Ok(OnboardingApplicationResponse.From(application));
    }

    private static Task<TransitionResult> SubmitDocuments(
        Guid id,
        OnboardingDbContext db,
        TimeProvider timeProvider,
        CancellationToken cancellationToken) =>
        ApplyTransitionAsync(
            id,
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
            db,
            application => application.Reject(request.Reason!, timeProvider.GetUtcNow()),
            cancellationToken);

    private static async Task<TransitionResult> ApplyTransitionAsync(
        Guid id,
        OnboardingDbContext db,
        Action<OnboardingApplication> transition,
        CancellationToken cancellationToken)
    {
        var application = await db.Applications.FindAsync([id], cancellationToken);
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
}
