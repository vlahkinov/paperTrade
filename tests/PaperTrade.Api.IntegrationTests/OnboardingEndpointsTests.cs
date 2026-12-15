using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace PaperTrade.Api.IntegrationTests;

public sealed class OnboardingEndpointsTests(PaperTradeApiFactory factory) : IClassFixture<PaperTradeApiFactory>
{
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task Registered_application_can_be_fetched_from_its_location()
    {
        using var registration = await _client.PostAsync("/api/onboarding/", content: null);
        var location = registration.Headers.Location;

        using var response = await _client.GetAsync(location);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.Equal("Registered", body.RootElement.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Registered_application_can_submit_documents()
    {
        var applicationId = await RegisterAsync();

        using var response = await _client.PostAsync($"/api/onboarding/{applicationId}/documents", content: null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.Equal("DocumentsSubmitted", body.RootElement.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Unknown_application_returns_404()
    {
        using var getResponse = await _client.GetAsync($"/api/onboarding/{Guid.NewGuid()}");
        using var verifyResponse = await _client.PostAsync($"/api/admin/onboarding/{Guid.NewGuid()}/verify", content: null);

        Assert.Equal(HttpStatusCode.NotFound, getResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, verifyResponse.StatusCode);
    }

    [Fact]
    public async Task Submitted_application_can_be_verified()
    {
        var applicationId = await CreateSubmittedApplicationAsync();

        using var response = await _client.PostAsync($"/api/admin/onboarding/{applicationId}/verify", content: null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Verified", await GetStatusAsync(applicationId));
    }

    [Fact]
    public async Task Submitted_application_can_be_rejected_with_a_reason()
    {
        var applicationId = await CreateSubmittedApplicationAsync();

        using var response = await _client.PostAsJsonAsync(
            $"/api/admin/onboarding/{applicationId}/reject",
            new { reason = "Document expired" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.Equal("Rejected", body.RootElement.GetProperty("status").GetString());
        Assert.Equal("Document expired", body.RootElement.GetProperty("rejectionReason").GetString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public async Task Rejection_without_a_reason_returns_400(string? reason)
    {
        var applicationId = await CreateSubmittedApplicationAsync();

        using var response = await _client.PostAsJsonAsync(
            $"/api/admin/onboarding/{applicationId}/reject",
            new { reason });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("DocumentsSubmitted", await GetStatusAsync(applicationId));
    }

    [Fact]
    public async Task Rejection_with_a_too_long_reason_returns_400()
    {
        var applicationId = await CreateSubmittedApplicationAsync();

        using var response = await _client.PostAsJsonAsync(
            $"/api/admin/onboarding/{applicationId}/reject",
            new { reason = new string('x', 501) });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Verification_before_documents_are_submitted_returns_409()
    {
        var applicationId = await RegisterAsync();

        using var response = await _client.PostAsync($"/api/admin/onboarding/{applicationId}/verify", content: null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("Registered", await GetStatusAsync(applicationId));
    }

    [Fact]
    public async Task Verified_application_cannot_be_rejected()
    {
        var applicationId = await CreateSubmittedApplicationAsync();
        using var verifyResponse = await _client.PostAsync($"/api/admin/onboarding/{applicationId}/verify", content: null);

        using var rejectResponse = await _client.PostAsJsonAsync(
            $"/api/admin/onboarding/{applicationId}/reject",
            new { reason = "Changed my mind" });

        Assert.Equal(HttpStatusCode.Conflict, rejectResponse.StatusCode);
        Assert.Equal("Verified", await GetStatusAsync(applicationId));
    }

    private async Task<Guid> RegisterAsync()
    {
        using var response = await _client.PostAsync("/api/onboarding/", content: null);
        response.EnsureSuccessStatusCode();
        using var body = await ReadJsonAsync(response);
        return body.RootElement.GetProperty("id").GetGuid();
    }

    private async Task<Guid> CreateSubmittedApplicationAsync()
    {
        var applicationId = await RegisterAsync();
        using var response = await _client.PostAsync($"/api/onboarding/{applicationId}/documents", content: null);
        response.EnsureSuccessStatusCode();
        return applicationId;
    }

    private async Task<string?> GetStatusAsync(Guid applicationId)
    {
        using var response = await _client.GetAsync($"/api/onboarding/{applicationId}");
        response.EnsureSuccessStatusCode();
        using var body = await ReadJsonAsync(response);
        return body.RootElement.GetProperty("status").GetString();
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync());
}
