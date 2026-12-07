using System.Net;
using System.Net.Http.Json;
using Web.Dtos;

namespace TestProject.EndToEnd;

[Collection(ApiCollection.Name)]
public class AuthEndpointTests
{
    private readonly WattWindowApiFactory _factory;

    public AuthEndpointTests(WattWindowApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task RegisterLoginAndMe_ReturnsCurrentUser()
    {
        var username = ApiTestHelpers.NewUsername();

        var client = await _factory.CreateUserClientAsync(username);

        var me = await client.GetFromJsonAsync<UserDto>("/api/auth/me");

        Assert.NotNull(me);
        Assert.Equal(username, me!.Username);
        Assert.True(me.Id > 0);
    }

    [Fact]
    public async Task Login_SetsHttpOnlyAuthCookie()
    {
        var username = ApiTestHelpers.NewUsername();
        await _factory.CreateUserClientAsync(username);

        var client = _factory.CreateClient();
        await client.RefreshCsrfAsync();

        var response = await client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginDto
            {
                Username = username,
                Password = ApiTestHelpers.Password
            });

        var cookie = response.Headers
            .GetValues("Set-Cookie")
            .Single(c => c.StartsWith("WattWindow.Auth="));

        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Register_WithExistingUsername_ReturnsConflict()
    {
        var username = ApiTestHelpers.NewUsername();
        await _factory.CreateUserClientAsync(username);

        var client = _factory.CreateClient();
        await client.RefreshCsrfAsync();

        var response = await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterDto
            {
                Username = username,
                Password = ApiTestHelpers.Password
            });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Theory]
    [InlineData("ab", "long-enough-password")]
    [InlineData("has spaces", "long-enough-password")]
    [InlineData("valid_name", "short")]
    public async Task Register_WithInvalidInput_ReturnsBadRequest(
        string username,
        string password)
    {
        var client = _factory.CreateClient();
        await client.RefreshCsrfAsync();

        var response = await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterDto
            {
                Username = username,
                Password = password
            });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Register_WithoutCsrfToken_IsRejected()
    {
        var client = _factory.CreateClient();

        var response = await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterDto
            {
                Username = ApiTestHelpers.NewUsername(),
                Password = ApiTestHelpers.Password
            });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Login_WithWrongPassword_ReturnsUnauthorized()
    {
        var username = ApiTestHelpers.NewUsername();
        await _factory.CreateUserClientAsync(username);

        var client = _factory.CreateClient();
        await client.RefreshCsrfAsync();

        var response = await client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginDto
            {
                Username = username,
                Password = "definitely-wrong-password"
            });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Me_WithoutLogin_ReturnsUnauthorized()
    {
        var client = _factory.CreateClient();

        var response = await client.GetAsync("/api/auth/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Logout_EndsSession()
    {
        var client = await _factory.CreateUserClientAsync();

        var logout = await client.PostAsync("/api/auth/logout", null);

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);

        var me = await client.GetAsync("/api/auth/me");

        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
    }

    [Theory]
    [InlineData("/api/appliance")]
    [InlineData("/api/scheduledrun")]
    [InlineData("/api/smartplug")]
    [InlineData("/api/achievement")]
    [InlineData("/api/savings/monthly?year=2026&month=12")]
    [InlineData("/api/statistics/monthly?year=2026&month=12")]
    [InlineData("/api/prices/current")]
    [InlineData("/api/prices/today")]
    [InlineData("/api/awattar")]
    public async Task ProtectedEndpoints_WithoutLogin_ReturnUnauthorized(
        string url)
    {
        var client = _factory.CreateClient();

        var response = await client.GetAsync(url);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
