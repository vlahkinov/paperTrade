using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace PaperTrade.Api.IntegrationTests;

public sealed class AuthEndpointsTests(PaperTradeApiFactory factory) : IClassFixture<PaperTradeApiFactory>
{
    private const string Password = PaperTradeApiFactory.TestPassword;

    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task User_can_register_log_in_and_read_their_profile()
    {
        var email = PaperTradeApiFactory.NewEmail();

        using var registration = await _client.PostAsJsonAsync("/api/auth/register", new { email, password = Password });
        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);

        var token = await PaperTradeApiFactory.LoginAsync(_client, email, Password);

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var me = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        using var body = JsonDocument.Parse(await me.Content.ReadAsStringAsync());
        Assert.Equal(email, body.RootElement.GetProperty("email").GetString());
        Assert.Equal(0, body.RootElement.GetProperty("roles").GetArrayLength());
    }

    [Fact]
    public async Task Login_returns_a_bearer_token_with_its_lifetime()
    {
        var email = await RegisterAsync();

        using var response = await _client.PostAsJsonAsync("/api/auth/login", new { email, password = Password });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("Bearer", body.RootElement.GetProperty("tokenType").GetString());
        Assert.Equal(3600, body.RootElement.GetProperty("expiresIn").GetInt32());
        Assert.False(string.IsNullOrEmpty(body.RootElement.GetProperty("accessToken").GetString()));
    }

    [Fact]
    public async Task Login_with_a_wrong_password_returns_401()
    {
        var email = await RegisterAsync();

        using var response = await _client.PostAsJsonAsync("/api/auth/login", new { email, password = "Wrong-Password-1!" });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Login_for_an_unknown_email_returns_401()
    {
        using var response = await _client.PostAsJsonAsync(
            "/api/auth/login",
            new { email = PaperTradeApiFactory.NewEmail(), password = Password });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Account_is_locked_after_five_failed_logins()
    {
        var email = await RegisterAsync();

        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var failed = await _client.PostAsJsonAsync("/api/auth/login", new { email, password = "Wrong-Password-1!" });
        }

        using var response = await _client.PostAsJsonAsync("/api/auth/login", new { email, password = Password });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Registering_with_a_weak_password_returns_400()
    {
        using var response = await _client.PostAsJsonAsync(
            "/api/auth/register",
            new { email = PaperTradeApiFactory.NewEmail(), password = "short" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.True(body.RootElement.GetProperty("errors").TryGetProperty("password", out _));
    }

    [Fact]
    public async Task Registering_the_same_email_twice_returns_400()
    {
        var email = await RegisterAsync();

        using var response = await _client.PostAsJsonAsync("/api/auth/register", new { email, password = Password });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Profile_without_a_token_returns_401()
    {
        using var response = await _client.GetAsync("/api/auth/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Profile_with_a_forged_token_returns_401()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "not.a.real-token");

        using var response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private async Task<string> RegisterAsync()
    {
        var email = PaperTradeApiFactory.NewEmail();
        using var response = await _client.PostAsJsonAsync("/api/auth/register", new { email, password = Password });
        response.EnsureSuccessStatusCode();
        return email;
    }
}
