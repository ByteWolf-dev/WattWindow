using System.Net;
using System.Net.Http.Json;
using Domain.model;
using Microsoft.EntityFrameworkCore;
using TestProject.Helpers;
using Web.Dtos;
using Web.ExternalApis.Awattar.Dtos;

namespace TestProject.EndToEnd;

[Collection(ApiCollection.Name)]
public class PriceEndpointTests : IAsyncLifetime
{
    private readonly WattWindowApiFactory _factory;
    private HttpClient _client = null!;

    public PriceEndpointTests(WattWindowApiFactory factory)
    {
        _factory = factory;
    }

    // Prices and recommendations need a signed-in user.
    public async Task InitializeAsync()
    {
        _client = await _factory.CreateUserClientAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private static DateTime CurrentHourUtc()
    {
        var now = DateTime.UtcNow;

        return new DateTime(
            now.Year, now.Month, now.Day, now.Hour, 0, 0, DateTimeKind.Utc);
    }

    [Fact]
    public async Task Import_StoresPricesFromProvider()
    {
        await _factory.ReplacePricesAsync([]);

        var hour = CurrentHourUtc();

        _factory.Awattar.Prices =
        [
            FakeAwattarClient.Price(hour, hour.AddHours(1), 110m),
            FakeAwattarClient.Price(hour.AddHours(1), hour.AddHours(2), 90m)
        ];

        var response = await _client.PostAsync("/api/priceimport", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var stored = await _factory.UseDbAsync(context =>
            context.PriceSlots.OrderBy(p => p.StartUtc).ToListAsync());

        Assert.Equal(2, stored.Count);
        Assert.Equal(hour, stored[0].StartUtc);
        Assert.Equal(110m, stored[0].PriceEurPerMWh);
    }

    [Fact]
    public async Task Import_Twice_UpdatesInsteadOfDuplicating()
    {
        await _factory.ReplacePricesAsync([]);

        var hour = CurrentHourUtc();

        _factory.Awattar.Prices =
            [FakeAwattarClient.Price(hour, hour.AddHours(1), 110m)];

        await _client.PostAsync("/api/priceimport", null);

        _factory.Awattar.Prices =
            [FakeAwattarClient.Price(hour, hour.AddHours(1), 75m)];

        await _client.PostAsync("/api/priceimport", null);

        var stored = await _factory.UseDbAsync(context =>
            context.PriceSlots.ToListAsync());

        var slot = Assert.Single(stored);
        Assert.Equal(75m, slot.PriceEurPerMWh);
    }

    [Fact]
    public async Task Import_WithInvalidData_ReturnsServerErrorAndStoresNothing()
    {
        await _factory.ReplacePricesAsync([]);

        var hour = CurrentHourUtc();

        _factory.Awattar.Prices =
            [FakeAwattarClient.Price(hour, hour.AddHours(1), 110m, "USD/MWh")];

        var response = await _client.PostAsync("/api/priceimport", null);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);

        var count = await _factory.UseDbAsync(context =>
            context.PriceSlots.CountAsync());

        Assert.Equal(0, count);
    }

    [Fact]
    public async Task Current_ReturnsActiveSlot()
    {
        var hour = CurrentHourUtc();

        await _factory.ReplacePricesAsync(
        [
            new PriceSlot
            {
                StartUtc = hour.AddHours(-1),
                EndUtc = hour,
                PriceEurPerMWh = 300m,
                FetchedAtUtc = DateTime.UtcNow
            },
            new PriceSlot
            {
                StartUtc = hour,
                EndUtc = hour.AddHours(1),
                PriceEurPerMWh = 125m,
                FetchedAtUtc = DateTime.UtcNow
            }
        ]);

        var current = await _client.GetFromJsonAsync<PriceSlotDto>(
            "/api/prices/current");

        Assert.Equal(hour, current!.StartUtc);
        Assert.Equal(125m, current.PriceEurPerMWh);
        Assert.Equal(0.125m, current.PriceEurPerKWh);
    }

    [Fact]
    public async Task Current_WithoutPrices_ReturnsNotFound()
    {
        await _factory.ReplacePricesAsync([]);

        var response = await _client.GetAsync("/api/prices/current");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Tomorrow_ReturnsOnlyTomorrowsAustrianDay()
    {
        var tomorrow = ApiTestHelpers.TomorrowInVienna();

        await _factory.ReplacePricesAsync(
            ApiTestHelpers.HourlyPrices(tomorrow, 100m));

        var prices = await _client.GetFromJsonAsync<List<PriceSlotDto>>(
            "/api/prices/tomorrow");

        var dayStart = ApiTestHelpers.ViennaToUtc(tomorrow, TimeOnly.MinValue);
        var dayEnd = ApiTestHelpers.ViennaToUtc(tomorrow.AddDays(1), TimeOnly.MinValue);

        Assert.Equal((int)(dayEnd - dayStart).TotalHours, prices!.Count);
        Assert.Equal(dayStart, prices[0].StartUtc);
        Assert.Equal(dayEnd, prices[^1].EndUtc);
    }

    [Fact]
    public async Task Range_ReturnsOverlappingSlotsInOrder()
    {
        var tomorrow = ApiTestHelpers.TomorrowInVienna();

        await _factory.ReplacePricesAsync(
            ApiTestHelpers.HourlyPrices(tomorrow, 100m));

        var start = ApiTestHelpers.ViennaToUtc(tomorrow, new TimeOnly(10, 30));
        var end = start.AddHours(2);

        var prices = await _client.GetFromJsonAsync<List<PriceSlotDto>>(
            $"/api/prices/range?start={start:O}&end={end:O}");

        Assert.Equal(3, prices!.Count);
        Assert.True(prices[0].StartUtc < prices[1].StartUtc);
    }

    [Theory]
    [InlineData("")]
    [InlineData("?start=2026-12-02T10:00:00Z")]
    [InlineData("?start=2026-12-02T10:00:00Z&end=2026-12-02T09:00:00Z")]
    [InlineData("?start=2026-01-01T00:00:00Z&end=2026-03-01T00:00:00Z")]
    public async Task Range_WithInvalidQuery_ReturnsBadRequest(string query)
    {
        var response = await _client.GetAsync($"/api/prices/range{query}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Recommendation_FindsCheapestWindow()
    {
        var tomorrow = ApiTestHelpers.TomorrowInVienna();

        await _factory.ReplacePricesAsync(
            ApiTestHelpers.HourlyPrices(tomorrow, 150m, (3, 10m)));

        var earliest = ApiTestHelpers.ViennaToUtc(tomorrow, TimeOnly.MinValue);

        var response = await _client.PostAsJsonAsync(
            "/api/recommendation",
            new RecommendationRequestDto
            {
                RuntimeMinutes = 60,
                PowerWatts = 1000,
                EarliestStartUtc = earliest,
                LatestEndUtc = earliest.AddHours(12)
            });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var result = await response.Content
            .ReadFromJsonAsync<RecommendationResponseDto>();

        Assert.Equal(
            ApiTestHelpers.ViennaToUtc(tomorrow, new TimeOnly(3, 0)),
            result!.StartUtc);

        Assert.Equal(0.01m, result.EstimatedCostEur);
        Assert.Equal(60, result.RuntimeMinutes);
    }

    [Fact]
    public async Task Recommendation_WithoutCoveringPrices_ReturnsNotFound()
    {
        await _factory.ReplacePricesAsync([]);

        var earliest = DateTime.UtcNow.AddHours(1);

        var response = await _client.PostAsJsonAsync(
            "/api/recommendation",
            new RecommendationRequestDto
            {
                RuntimeMinutes = 60,
                PowerWatts = 1000,
                EarliestStartUtc = earliest,
                LatestEndUtc = earliest.AddHours(5)
            });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData(-2, 3, 60)]
    [InlineData(5, 2, 60)]
    [InlineData(1, 200, 60)]
    [InlineData(1, 2, 120)]
    public async Task Recommendation_WithInvalidWindow_ReturnsBadRequest(
        int startOffsetHours,
        int endOffsetHours,
        int runtimeMinutes)
    {
        var now = DateTime.UtcNow;

        var response = await _client.PostAsJsonAsync(
            "/api/recommendation",
            new RecommendationRequestDto
            {
                RuntimeMinutes = runtimeMinutes,
                PowerWatts = 1000,
                EarliestStartUtc = now.AddHours(startOffsetHours),
                LatestEndUtc = now.AddHours(endOffsetHours)
            });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
