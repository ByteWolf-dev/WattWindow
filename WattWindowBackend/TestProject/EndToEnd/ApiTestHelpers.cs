using System.Net;
using System.Net.Http.Json;
using Domain.model;
using Web.Dtos;

namespace TestProject.EndToEnd;

public static class ApiTestHelpers
{
    public const string Password = "super-secret-password";

    public static readonly TimeZoneInfo Vienna =
        TimeZoneInfo.FindSystemTimeZoneById("Europe/Vienna");

    public static string NewUsername()
    {
        return "user_" + Guid.NewGuid().ToString("N")[..12];
    }

    public static int NewDeviceNumber()
    {
        return Random.Shared.Next(1, int.MaxValue);
    }

    public static async Task RefreshCsrfAsync(this HttpClient client)
    {
        var response = await client.GetFromJsonAsync<CsrfResponse>(
            "/api/auth/csrf");

        client.DefaultRequestHeaders.Remove("X-XSRF-TOKEN");

        client.DefaultRequestHeaders.Add(
            "X-XSRF-TOKEN",
            response!.Token);
    }

    public static async Task<HttpClient> CreateUserClientAsync(
        this WattWindowApiFactory factory,
        string? username = null)
    {
        var client = factory.CreateClient();

        username ??= NewUsername();

        await client.RefreshCsrfAsync();

        var register = await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterDto
            {
                Username = username,
                Password = Password
            });

        Assert.Equal(HttpStatusCode.Created, register.StatusCode);

        var login = await client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginDto
            {
                Username = username,
                Password = Password
            });

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        await client.RefreshCsrfAsync();

        return client;
    }

    public static async Task<SmartPlugDto> CreatePlugAsync(
        this HttpClient client,
        string name = "Kitchen plug")
    {
        var response = await client.PostAsJsonAsync(
            "/api/smartplug",
            new CreateSmartPlugDto
            {
                Name = name,
                DeviceNumber = NewDeviceNumber()
            });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        return (await response.Content
            .ReadFromJsonAsync<SmartPlugDto>())!;
    }

    public static async Task<ApplianceDto> CreateApplianceAsync(
        this HttpClient client,
        long? smartPlugId,
        int runtimeMinutes = 120,
        int powerWatts = 2000)
    {
        var response = await client.PostAsJsonAsync(
            "/api/appliance",
            new CreateApplianceDto
            {
                Name = "Dishwasher",
                SmartPlugId = smartPlugId,
                RuntimeMinutes = runtimeMinutes,
                PowerWatts = powerWatts,
                EarliestStartLocal = new TimeOnly(8, 0),
                LatestEndLocal = new TimeOnly(20, 0),
                BaselineStartLocal = new TimeOnly(18, 0)
            });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        return (await response.Content
            .ReadFromJsonAsync<ApplianceDto>())!;
    }

    public static DateOnly TomorrowInVienna()
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(
            DateTime.UtcNow,
            Vienna);

        return DateOnly.FromDateTime(local).AddDays(1);
    }

    public static DateTime ViennaToUtc(DateOnly date, TimeOnly time)
    {
        return TimeZoneInfo.ConvertTimeToUtc(
            date.ToDateTime(time),
            Vienna);
    }

    public static List<PriceSlot> HourlyPrices(
        DateOnly date,
        decimal defaultPrice,
        params (int LocalHour, decimal Price)[] overrides)
    {
        var startUtc = ViennaToUtc(date, TimeOnly.MinValue);
        var prices = new List<PriceSlot>();

        for (var i = 0; i < 26; i++)
        {
            var slotStart = startUtc.AddHours(i);

            var localHour = TimeZoneInfo
                .ConvertTimeFromUtc(slotStart, Vienna)
                .Hour;

            var price = overrides
                .Where(o => o.LocalHour == localHour)
                .Select(o => (decimal?)o.Price)
                .FirstOrDefault() ?? defaultPrice;

            prices.Add(new PriceSlot
            {
                Market = "AT",
                StartUtc = slotStart,
                EndUtc = slotStart.AddHours(1),
                PriceEurPerMWh = price,
                FetchedAtUtc = DateTime.UtcNow
            });
        }

        return prices;
    }

    private sealed record CsrfResponse(string Token);
}
