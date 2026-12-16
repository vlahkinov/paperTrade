using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace PaperTrade.Identity.Infrastructure;

internal sealed class ComplianceUserSeeder(
    IServiceScopeFactory scopeFactory,
    IOptions<ComplianceUserOptions> options,
    ILogger<ComplianceUserSeeder> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (string.IsNullOrWhiteSpace(settings.Email) || string.IsNullOrWhiteSpace(settings.Password))
        {
            logger.LogInformation("No compliance user configured; skipping seeding.");
            return;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<PaperTradeUser>>();

        var user = await users.FindByEmailAsync(settings.Email);
        if (user is null)
        {
            user = new PaperTradeUser { UserName = settings.Email, Email = settings.Email };
            var created = await users.CreateAsync(user, settings.Password);
            if (!created.Succeeded)
            {
                logger.LogError(
                    "Could not create compliance user {Email}: {Errors}",
                    settings.Email,
                    string.Join("; ", created.Errors.Select(error => error.Description)));
                return;
            }
        }

        if (!await users.IsInRoleAsync(user, PaperTradeRoles.Compliance))
        {
            await users.AddToRoleAsync(user, PaperTradeRoles.Compliance);
        }

        logger.LogInformation("Compliance user {Email} is ready.", settings.Email);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
