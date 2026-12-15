using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PaperTrade.Onboarding.Domain;
using PaperTrade.Onboarding.Infrastructure;

namespace PaperTrade.Onboarding;

public static class OnboardingModule
{
    public static IServiceCollection AddOnboardingModule(
        this IServiceCollection services,
        string connectionString)
    {
        services.AddDbContext<OnboardingDbContext>(options => options.UseNpgsql(connectionString));
        services.AddSingleton(TimeProvider.System);
        return services;
    }

    public static IEndpointRouteBuilder MapOnboardingEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/onboarding").WithTags("Onboarding");

        group.MapPost("/", async (
            OnboardingDbContext db,
            TimeProvider timeProvider,
            CancellationToken cancellationToken) =>
        {
            var clientId = Guid.NewGuid();
            var now = timeProvider.GetUtcNow();
            var application = OnboardingApplication.Register(clientId, now);

            db.Applications.Add(application);
            await db.SaveChangesAsync(cancellationToken);

            return Results.Created($"/api/onboarding/{application.Id}", new
            {
                application.Id,
                application.ClientId,
                application.Status,
                application.RegisteredAt
            });
        });

        group.MapPost("/{id:guid}/documents", async (
            Guid id,
            OnboardingDbContext db,
            TimeProvider timeProvider,
            CancellationToken cancellationToken) =>
        {
            var application = await db.Applications.FindAsync([id], cancellationToken);
            if (application is null)
            {
                return Results.NotFound();
            }

            try
            {
                application.SubmitDocuments(timeProvider.GetUtcNow());
            }
            catch (InvalidOperationException exception)
            {
                return Results.Conflict(new { error = exception.Message });
            }

            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                return Results.Conflict(new
                {
                    error = "The application was changed by another request. Reload it and try again."
                });
            }

            return Results.Ok(new
            {
                application.Id,
                application.Status,
                application.LastUpdatedAt
            });
        });

        return endpoints;
    }
}
