using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using PaperTrade.Onboarding.Infrastructure;
using Testcontainers.PostgreSql;

namespace PaperTrade.Api.IntegrationTests;

public sealed class HealthChecksTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18")
        .WithDatabase("papertrade_tests")
        .WithUsername("papertrade")
        .WithPassword("test-password")
        .Build();

    private WebApplicationFactory<Program> _factory = null!;
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();

        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(webHost =>
            webHost.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Postgres"] = _postgres.GetConnectionString()
                })));

        _client = _factory.CreateClient();

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OnboardingDbContext>();
        await db.Database.MigrateAsync();
    }

    [Fact]
    public async Task Live_endpoint_is_healthy()
    {
        using var response = await _client.GetAsync("/health/live");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Ready_endpoint_is_healthy_when_postgres_is_available()
    {
        using var response = await _client.GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Applicant_can_register_then_submit_documents()
    {
        using var registrationResponse = await _client.PostAsync("/api/onboarding/", content: null);

        Assert.Equal(HttpStatusCode.Created, registrationResponse.StatusCode);
        using var registration = JsonDocument.Parse(await registrationResponse.Content.ReadAsStringAsync());
        var applicationId = registration.RootElement.GetProperty("id").GetGuid();
        Assert.Equal("Registered", registration.RootElement.GetProperty("status").GetString());

        using var submissionResponse = await _client.PostAsync(
            $"/api/onboarding/{applicationId}/documents",
            content: null);

        Assert.Equal(HttpStatusCode.OK, submissionResponse.StatusCode);
        using var submission = JsonDocument.Parse(await submissionResponse.Content.ReadAsStringAsync());
        Assert.Equal("DocumentsSubmitted", submission.RootElement.GetProperty("status").GetString());
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
        await _postgres.DisposeAsync();
    }
}
