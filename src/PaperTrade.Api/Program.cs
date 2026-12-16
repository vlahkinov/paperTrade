using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using System.Text.Json.Serialization;
using PaperTrade.Identity;
using PaperTrade.Onboarding;

var builder = WebApplication.CreateBuilder(args);

builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var postgresConnectionString = builder.Configuration.GetConnectionString("Postgres")
    ?? throw new InvalidOperationException(
        "Connection string 'Postgres' is missing. Configure it with .NET User Secrets for local development.");

builder.Services
    .AddHealthChecks()
    .AddNpgSql(
        postgresConnectionString,
        name: "postgres",
        tags: ["ready"]);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddIdentityModule(postgresConnectionString);
builder.Services.AddOnboardingModule(postgresConnectionString);

if (builder.Environment.IsDevelopment())
{
    builder.Services.AddComplianceUserSeeder();
}

var app = builder.Build();

app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = _ => false
});

app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready")
});

app.UseAuthentication();
app.UseAuthorization();

app.MapIdentityEndpoints();
app.MapOnboardingEndpoints();

app.Run();

public partial class Program { }
