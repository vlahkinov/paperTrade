using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using PaperTrade.Identity;

namespace PaperTrade.Api.IntegrationTests;

public sealed class OnboardingEndpointsTests(PaperTradeApiFactory factory) : IClassFixture<PaperTradeApiFactory>
{
    [Fact]
    public async Task Registered_application_can_be_fetched_from_its_location()
    {
        using var client = await factory.CreateClientForNewUserAsync();
        using var registration = await client.PostAsync("/api/onboarding/", content: null);

        using var response = await client.GetAsync(registration.Headers.Location);

        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Registered", await ReadStatusAsync(response));
    }

    [Fact]
    public async Task Client_can_fetch_their_own_application()
    {
        using var client = await factory.CreateClientForNewUserAsync();
        var applicationId = await RegisterAsync(client);

        using var response = await client.GetAsync("/api/onboarding/me");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.Equal(applicationId, body.RootElement.GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task Client_without_an_application_gets_404_for_their_own_application()
    {
        using var client = await factory.CreateClientForNewUserAsync();

        using var response = await client.GetAsync("/api/onboarding/me");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Client_cannot_register_a_second_application()
    {
        using var client = await factory.CreateClientForNewUserAsync();
        await RegisterAsync(client);

        using var response = await client.PostAsync("/api/onboarding/", content: null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Registered_application_can_submit_documents()
    {
        using var client = await factory.CreateClientForNewUserAsync();
        var applicationId = await RegisterAsync(client);

        using var response = await client.PostAsync($"/api/onboarding/{applicationId}/documents", content: null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("DocumentsSubmitted", await ReadStatusAsync(response));
    }

    [Fact]
    public async Task Anonymous_requests_return_401()
    {
        using var anonymous = factory.CreateClient();

        using var register = await anonymous.PostAsync("/api/onboarding/", content: null);
        using var verify = await anonymous.PostAsync($"/api/admin/onboarding/{Guid.NewGuid()}/verify", content: null);

        Assert.Equal(HttpStatusCode.Unauthorized, register.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, verify.StatusCode);
    }

    [Fact]
    public async Task Client_cannot_see_or_change_another_clients_application()
    {
        using var owner = await factory.CreateClientForNewUserAsync();
        using var stranger = await factory.CreateClientForNewUserAsync();
        var applicationId = await RegisterAsync(owner);

        using var get = await stranger.GetAsync($"/api/onboarding/{applicationId}");
        using var submit = await stranger.PostAsync($"/api/onboarding/{applicationId}/documents", content: null);

        Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, submit.StatusCode);
        Assert.Equal("Registered", await GetStatusAsync(owner, applicationId));
    }

    [Fact]
    public async Task Client_without_the_compliance_role_gets_403_on_admin_endpoints()
    {
        using var client = await factory.CreateClientForNewUserAsync();
        var applicationId = await CreateSubmittedApplicationAsync(client);

        using var verify = await client.PostAsync($"/api/admin/onboarding/{applicationId}/verify", content: null);
        using var list = await client.GetAsync("/api/admin/onboarding/");

        Assert.Equal(HttpStatusCode.Forbidden, verify.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);
        Assert.Equal("DocumentsSubmitted", await GetStatusAsync(client, applicationId));
    }

    [Fact]
    public async Task Compliance_sees_submitted_applications_in_the_review_queue()
    {
        using var client = await factory.CreateClientForNewUserAsync();
        using var compliance = await CreateComplianceClientAsync();
        var applicationId = await CreateSubmittedApplicationAsync(client);

        using var response = await compliance.GetAsync("/api/admin/onboarding/?status=DocumentsSubmitted");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = await ReadJsonAsync(response);
        Assert.Contains(
            body.RootElement.EnumerateArray(),
            application => application.GetProperty("id").GetGuid() == applicationId);
    }

    [Fact]
    public async Task Unknown_application_returns_404()
    {
        using var client = await factory.CreateClientForNewUserAsync();
        using var compliance = await CreateComplianceClientAsync();

        using var get = await client.GetAsync($"/api/onboarding/{Guid.NewGuid()}");
        using var verify = await compliance.PostAsync($"/api/admin/onboarding/{Guid.NewGuid()}/verify", content: null);

        Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, verify.StatusCode);
    }

    [Fact]
    public async Task Compliance_can_verify_a_submitted_application()
    {
        using var client = await factory.CreateClientForNewUserAsync();
        using var compliance = await CreateComplianceClientAsync();
        var applicationId = await CreateSubmittedApplicationAsync(client);

        using var response = await compliance.PostAsync($"/api/admin/onboarding/{applicationId}/verify", content: null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Verified", await GetStatusAsync(client, applicationId));
    }

    [Fact]
    public async Task Compliance_can_reject_a_submitted_application_with_a_reason()
    {
        using var client = await factory.CreateClientForNewUserAsync();
        using var compliance = await CreateComplianceClientAsync();
        var applicationId = await CreateSubmittedApplicationAsync(client);

        using var response = await compliance.PostAsJsonAsync(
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
        using var client = await factory.CreateClientForNewUserAsync();
        using var compliance = await CreateComplianceClientAsync();
        var applicationId = await CreateSubmittedApplicationAsync(client);

        using var response = await compliance.PostAsJsonAsync(
            $"/api/admin/onboarding/{applicationId}/reject",
            new { reason });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("DocumentsSubmitted", await GetStatusAsync(client, applicationId));
    }

    [Fact]
    public async Task Rejection_with_a_too_long_reason_returns_400()
    {
        using var client = await factory.CreateClientForNewUserAsync();
        using var compliance = await CreateComplianceClientAsync();
        var applicationId = await CreateSubmittedApplicationAsync(client);

        using var response = await compliance.PostAsJsonAsync(
            $"/api/admin/onboarding/{applicationId}/reject",
            new { reason = new string('x', 501) });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Verification_before_documents_are_submitted_returns_409()
    {
        using var client = await factory.CreateClientForNewUserAsync();
        using var compliance = await CreateComplianceClientAsync();
        var applicationId = await RegisterAsync(client);

        using var response = await compliance.PostAsync($"/api/admin/onboarding/{applicationId}/verify", content: null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("Registered", await GetStatusAsync(client, applicationId));
    }

    [Fact]
    public async Task Verified_application_cannot_be_rejected()
    {
        using var client = await factory.CreateClientForNewUserAsync();
        using var compliance = await CreateComplianceClientAsync();
        var applicationId = await CreateSubmittedApplicationAsync(client);
        using var verify = await compliance.PostAsync($"/api/admin/onboarding/{applicationId}/verify", content: null);

        using var reject = await compliance.PostAsJsonAsync(
            $"/api/admin/onboarding/{applicationId}/reject",
            new { reason = "Changed my mind" });

        Assert.Equal(HttpStatusCode.Conflict, reject.StatusCode);
        Assert.Equal("Verified", await GetStatusAsync(client, applicationId));
    }

    private Task<HttpClient> CreateComplianceClientAsync() =>
        factory.CreateClientForNewUserAsync(PaperTradeRoles.Compliance);

    private static async Task<Guid> RegisterAsync(HttpClient client)
    {
        using var response = await client.PostAsync("/api/onboarding/", content: null);
        response.EnsureSuccessStatusCode();
        using var body = await ReadJsonAsync(response);
        return body.RootElement.GetProperty("id").GetGuid();
    }

    private static async Task<Guid> CreateSubmittedApplicationAsync(HttpClient client)
    {
        var applicationId = await RegisterAsync(client);
        using var response = await client.PostAsync($"/api/onboarding/{applicationId}/documents", content: null);
        response.EnsureSuccessStatusCode();
        return applicationId;
    }

    private static async Task<string?> GetStatusAsync(HttpClient client, Guid applicationId)
    {
        using var response = await client.GetAsync($"/api/onboarding/{applicationId}");
        response.EnsureSuccessStatusCode();
        return await ReadStatusAsync(response);
    }

    private static async Task<string?> ReadStatusAsync(HttpResponseMessage response)
    {
        using var body = await ReadJsonAsync(response);
        return body.RootElement.GetProperty("status").GetString();
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync());
}
