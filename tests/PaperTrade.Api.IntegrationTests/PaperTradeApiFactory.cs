using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PaperTrade.Identity.Infrastructure;
using PaperTrade.Onboarding.Infrastructure;
using Testcontainers.PostgreSql;

namespace PaperTrade.Api.IntegrationTests;

public sealed class PaperTradeApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string TestPassword = "Correct-Horse-42!";

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18")
        .WithDatabase("papertrade_tests")
        .WithUsername("papertrade")
        .WithPassword("test-password")
        .Build();

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();

        await using var scope = Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<PaperTradeIdentityDbContext>().Database.MigrateAsync();
        await scope.ServiceProvider.GetRequiredService<OnboardingDbContext>().Database.MigrateAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Postgres", _postgres.GetConnectionString());
        builder.UseSetting("Jwt:SigningKey", "integration-test-signing-key-that-is-long-enough");
    }

    public static string NewEmail() => $"user-{Guid.NewGuid():N}@papertrade.test";

    public async Task<HttpClient> CreateClientForNewUserAsync(string? role = null)
    {
        var email = NewEmail();

        await using (var scope = Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<PaperTradeUser>>();
            var user = new PaperTradeUser { UserName = email, Email = email };
            EnsureSucceeded(await users.CreateAsync(user, TestPassword));

            if (role is not null)
            {
                EnsureSucceeded(await users.AddToRoleAsync(user, role));
            }
        }

        var client = CreateClient();
        var token = await LoginAsync(client, email, TestPassword);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    public static async Task<string> LoginAsync(HttpClient client, string email, string password)
    {
        using var response = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
        response.EnsureSuccessStatusCode();
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return body.RootElement.GetProperty("accessToken").GetString()!;
    }

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    private static void EnsureSucceeded(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(string.Join("; ", result.Errors.Select(error => error.Description)));
        }
    }
}
