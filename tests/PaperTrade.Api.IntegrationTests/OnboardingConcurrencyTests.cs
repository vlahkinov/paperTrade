using Microsoft.EntityFrameworkCore;
using PaperTrade.Onboarding.Domain;
using PaperTrade.Onboarding.Infrastructure;
using Testcontainers.PostgreSql;

namespace PaperTrade.Api.IntegrationTests;

public sealed class OnboardingConcurrencyTests : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18")
        .WithDatabase("papertrade_tests")
        .WithUsername("papertrade")
        .WithPassword("test-password")
        .Build();

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();

        await using var db = CreateDbContext();
        await db.Database.MigrateAsync();
    }

    [Fact]
    public async Task Second_writer_with_a_stale_copy_gets_a_concurrency_conflict()
    {
        var applicationId = await RegisterAndSubmitDocumentsAsync();

        // Two requests load the same application at the same time.
        await using var firstRequest = CreateDbContext();
        await using var secondRequest = CreateDbContext();
        var firstCopy = await firstRequest.Applications.SingleAsync(x => x.Id == applicationId);
        var secondCopy = await secondRequest.Applications.SingleAsync(x => x.Id == applicationId);

        // Both copies are still DocumentsSubmitted, so both transitions pass the domain check.
        firstCopy.Verify(Now.AddMinutes(10));
        secondCopy.Reject("Document expired", Now.AddMinutes(10));

        await firstRequest.SaveChangesAsync();

        // The second save carries an old xmin, matches 0 rows, and EF throws.
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => secondRequest.SaveChangesAsync());

        await using var verifyContext = CreateDbContext();
        var stored = await verifyContext.Applications.SingleAsync(x => x.Id == applicationId);
        Assert.Equal(KycStatus.Verified, stored.Status);
        Assert.Null(stored.RejectionReason);
    }

    [Fact]
    public async Task Version_changes_on_every_update()
    {
        await using var db = CreateDbContext();
        var application = OnboardingApplication.Register(Guid.NewGuid(), Now);
        db.Applications.Add(application);
        await db.SaveChangesAsync();
        var versionAfterInsert = application.Version;

        application.SubmitDocuments(Now.AddMinutes(5));
        await db.SaveChangesAsync();

        Assert.NotEqual(0u, versionAfterInsert);
        Assert.NotEqual(versionAfterInsert, application.Version);
    }

    private async Task<Guid> RegisterAndSubmitDocumentsAsync()
    {
        await using var db = CreateDbContext();
        var application = OnboardingApplication.Register(Guid.NewGuid(), Now);
        application.SubmitDocuments(Now.AddMinutes(5));
        db.Applications.Add(application);
        await db.SaveChangesAsync();
        return application.Id;
    }

    private OnboardingDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<OnboardingDbContext>()
            .UseNpgsql(_postgres.GetConnectionString())
            .Options);

    public async Task DisposeAsync() => await _postgres.DisposeAsync();
}
