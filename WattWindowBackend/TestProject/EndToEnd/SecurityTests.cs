using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Web.Dtos;
using Web.ExternalApis.Awattar.Dtos;
using Web.MQTT;

namespace TestProject.EndToEnd;

[Collection(ApiCollection.Name)]
public class SecurityTests
{
    private readonly WattWindowApiFactory _factory;

    public SecurityTests(WattWindowApiFactory factory)
    {
        _factory = factory;
    }

    private WebApplicationFactory<api.Program> WithSettings(
        params (string Key, string Value)[] settings)
    {
        return _factory.WithWebHostBuilder(builder =>
        {
            foreach (var (key, value) in settings)
                builder.UseSetting(key, value);
        });
    }

    [Fact]
    public async Task Login_IsRateLimitedPerClient()
    {
        using var factory = WithSettings(
            ("RateLimiting:AuthPermitsPerMinute", "3"));

        var client = factory.CreateClient();
        await client.RefreshCsrfAsync();

        var statuses = new List<HttpStatusCode>();

        for (var i = 0; i < 4; i++)
        {
            var response = await client.PostAsJsonAsync(
                "/api/auth/login",
                new LoginDto
                {
                    Username = ApiTestHelpers.NewUsername(),
                    Password = "wrong-password-123"
                });

            statuses.Add(response.StatusCode);

            if (response.StatusCode == HttpStatusCode.TooManyRequests)
                Assert.True(response.Headers.Contains("Retry-After"));
        }

        Assert.Equal(
            [
                HttpStatusCode.Unauthorized,
                HttpStatusCode.Unauthorized,
                HttpStatusCode.Unauthorized,
                HttpStatusCode.TooManyRequests
            ],
            statuses);
    }

    [Fact]
    public async Task ApiCalls_AreRateLimitedPerUser()
    {
        using var factory = WithSettings(
            ("RateLimiting:PermitsPerMinute", "5"));

        // Registration, login and CSRF calls use up part of the budget.
        var client = await LoginAsync(factory);

        HttpResponseMessage response;
        var calls = 0;

        do
        {
            response = await client.GetAsync("/api/appliance");
            calls++;
        }
        while (response.StatusCode == HttpStatusCode.OK && calls < 10);

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
    }

    [Fact]
    public async Task Session_EndsAfterMaximumLifetime_EvenWhenActive()
    {
        // 0.0003 h ≈ 1 second
        using var factory = WithSettings(
            ("Auth:MaxSessionHours", "0.0003"));

        var client = await LoginAsync(factory);

        Assert.Equal(
            HttpStatusCode.OK,
            (await client.GetAsync("/api/auth/me")).StatusCode);

        await Task.Delay(TimeSpan.FromSeconds(2.5));

        Assert.Equal(
            HttpStatusCode.Unauthorized,
            (await client.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task StateChangingRequest_WithoutCsrfToken_IsRejected()
    {
        var client = await _factory.CreateUserClientAsync();
        client.DefaultRequestHeaders.Remove("X-XSRF-TOKEN");

        // Recommendation had no CSRF check before the global filter.
        var response = await client.PostAsJsonAsync(
            "/api/recommendation",
            new RecommendationRequestDto
            {
                RuntimeMinutes = 60,
                PowerWatts = 1000,
                EarliestStartUtc = DateTimeOffset.UtcNow.AddHours(1),
                LatestEndUtc = DateTimeOffset.UtcNow.AddHours(5)
            });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task AnonymousStateChangingEndpoints_ReturnUnauthorized()
    {
        var client = _factory.CreateClient();
        await client.RefreshCsrfAsync();

        foreach (var url in new[] { "/api/recommendation", "/api/priceimport", "/api/mqtt/publish?message=x" })
        {
            var response = await client.PostAsJsonAsync(url, new { });

            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
    }

    [Fact]
    public async Task CrossOriginRequests_GetNoCorsHeaders()
    {
        var client = await _factory.CreateUserClientAsync();

        var preflight = new HttpRequestMessage(
            HttpMethod.Options, "/api/appliance");
        preflight.Headers.Add("Origin", "https://evil.example");
        preflight.Headers.Add("Access-Control-Request-Method", "DELETE");

        var get = new HttpRequestMessage(
            HttpMethod.Get, "/api/appliance");
        get.Headers.Add("Origin", "https://evil.example");

        foreach (var request in new[] { preflight, get })
        {
            var response = await client.SendAsync(request);

            Assert.False(response.Headers.Contains(
                "Access-Control-Allow-Origin"));
            Assert.False(response.Headers.Contains(
                "Access-Control-Allow-Credentials"));
        }
    }

    [Fact]
    public async Task Responses_CarrySecurityHeaders()
    {
        var response = await _factory.CreateClient()
            .GetAsync("/api/auth/me");

        Assert.Equal(
            "nosniff",
            response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal(
            "DENY",
            response.Headers.GetValues("X-Frame-Options").Single());
    }

    [Fact]
    public async Task Production_UsesHostCookiesAndHidesDevelopmentTools()
    {
        using var factory = _factory.WithWebHostBuilder(builder =>
            builder.UseEnvironment("Production"));

        var client = factory.CreateClient(
            new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost")
            });

        var username = ApiTestHelpers.NewUsername();
        await client.RefreshCsrfAsync();

        await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterDto { Username = username, Password = ApiTestHelpers.Password });

        var login = await client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginDto { Username = username, Password = ApiTestHelpers.Password });

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        var authCookie = login.Headers.GetValues("Set-Cookie")
            .Single(c => c.StartsWith("__Host-WattWindow.Auth="));

        Assert.Contains("secure", authCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", authCookie, StringComparison.OrdinalIgnoreCase);

        Assert.Equal(
            "default-src 'none'; frame-ancestors 'none'",
            login.Headers.GetValues("Content-Security-Policy").Single());

        await client.RefreshCsrfAsync();

        Assert.Equal(
            HttpStatusCode.NotFound,
            (await client.PostAsync("/api/priceimport", null)).StatusCode);
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await client.GetAsync("/api/awattar")).StatusCode);
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await client.PostAsync("/api/mqtt/publish?message=x", null)).StatusCode);
    }

    [Fact]
    public void DeviceTextForLogs_IsShortenedAndCannotForgeLines()
    {
        Assert.Equal(
            "ON?FAKE LOG LINE",
            MqttCommandProtocol.ForLog("ON\nFAKE LOG LINE"));

        Assert.Equal(
            101,
            MqttCommandProtocol.ForLog(new string('x', 5000)).Length);

        Assert.Equal(string.Empty, MqttCommandProtocol.ForLog(null));
    }

    private static async Task<HttpClient> LoginAsync(
        WebApplicationFactory<api.Program> factory)
    {
        var client = factory.CreateClient();
        var username = ApiTestHelpers.NewUsername();

        await client.RefreshCsrfAsync();

        Assert.Equal(
            HttpStatusCode.Created,
            (await client.PostAsJsonAsync(
                "/api/auth/register",
                new RegisterDto
                {
                    Username = username,
                    Password = ApiTestHelpers.Password
                })).StatusCode);

        Assert.Equal(
            HttpStatusCode.OK,
            (await client.PostAsJsonAsync(
                "/api/auth/login",
                new LoginDto
                {
                    Username = username,
                    Password = ApiTestHelpers.Password
                })).StatusCode);

        await client.RefreshCsrfAsync();

        return client;
    }
}
