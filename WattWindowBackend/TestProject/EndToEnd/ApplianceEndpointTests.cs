using System.Net;
using System.Net.Http.Json;
using Web.Dtos;

namespace TestProject.EndToEnd;

[Collection(ApiCollection.Name)]
public class ApplianceEndpointTests
{
    private readonly WattWindowApiFactory _factory;

    public ApplianceEndpointTests(WattWindowApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Appliance_CanBeCreatedReadUpdatedAndDeleted()
    {
        var client = await _factory.CreateUserClientAsync();
        var plug = await client.CreatePlugAsync();

        var created = await client.CreateApplianceAsync(plug.Id);

        Assert.Equal(plug.Id, created.SmartPlugId);
        Assert.Equal(new TimeOnly(8, 0), created.EarliestStartLocal);

        var fetched = await client.GetFromJsonAsync<ApplianceDto>(
            $"/api/appliance/{created.Id}");

        Assert.Equal(created.Name, fetched!.Name);

        var update = await client.PutAsJsonAsync(
            $"/api/appliance/{created.Id}",
            new UpdateApplianceDto
            {
                Name = "Washing machine",
                SmartPlugId = null,
                RuntimeMinutes = 90,
                PowerWatts = 2200,
                EarliestStartLocal = new TimeOnly(22, 0),
                LatestEndLocal = new TimeOnly(6, 0),
                BaselineStartLocal = new TimeOnly(22, 0),
                IsEnabled = true
            });

        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        var updated = await update.Content.ReadFromJsonAsync<ApplianceDto>();

        Assert.Equal("Washing machine", updated!.Name);
        Assert.Null(updated.SmartPlugId);
        Assert.Equal(new TimeOnly(6, 0), updated.LatestEndLocal);

        var all = await client.GetFromJsonAsync<List<ApplianceDto>>(
            "/api/appliance");

        Assert.Single(all!);

        var delete = await client.DeleteAsync(
            $"/api/appliance/{created.Id}");

        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);

        var afterDelete = await client.GetAsync(
            $"/api/appliance/{created.Id}");

        Assert.Equal(HttpStatusCode.NotFound, afterDelete.StatusCode);
    }

    [Fact]
    public async Task Appliance_IsNotVisibleToOtherUsers()
    {
        var owner = await _factory.CreateUserClientAsync();
        var stranger = await _factory.CreateUserClientAsync();

        var appliance = await owner.CreateApplianceAsync(null);

        var get = await stranger.GetAsync(
            $"/api/appliance/{appliance.Id}");

        var delete = await stranger.DeleteAsync(
            $"/api/appliance/{appliance.Id}");

        var list = await stranger.GetFromJsonAsync<List<ApplianceDto>>(
            "/api/appliance");

        Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, delete.StatusCode);
        Assert.Empty(list!);
    }

    [Fact]
    public async Task Create_WithOtherUsersPlug_ReturnsBadRequest()
    {
        var owner = await _factory.CreateUserClientAsync();
        var stranger = await _factory.CreateUserClientAsync();

        var plug = await owner.CreatePlugAsync();

        var response = await stranger.PostAsJsonAsync(
            "/api/appliance",
            new CreateApplianceDto
            {
                Name = "Sneaky",
                SmartPlugId = plug.Id,
                RuntimeMinutes = 60,
                PowerWatts = 500,
                EarliestStartLocal = new TimeOnly(8, 0),
                LatestEndLocal = new TimeOnly(20, 0),
                BaselineStartLocal = new TimeOnly(18, 0)
            });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Create_WithRuntimeLongerThanWindow_ReturnsBadRequest()
    {
        var client = await _factory.CreateUserClientAsync();

        var response = await client.PostAsJsonAsync(
            "/api/appliance",
            new CreateApplianceDto
            {
                Name = "Dryer",
                RuntimeMinutes = 240,
                PowerWatts = 2500,
                EarliestStartLocal = new TimeOnly(10, 0),
                LatestEndLocal = new TimeOnly(12, 0),
                BaselineStartLocal = new TimeOnly(10, 0)
            });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData(0, 1000)]
    [InlineData(1441, 1000)]
    [InlineData(60, 0)]
    [InlineData(60, 100001)]
    public async Task Create_WithOutOfRangeValues_ReturnsBadRequest(
        int runtimeMinutes,
        int powerWatts)
    {
        var client = await _factory.CreateUserClientAsync();

        var response = await client.PostAsJsonAsync(
            "/api/appliance",
            new CreateApplianceDto
            {
                Name = "Oven",
                RuntimeMinutes = runtimeMinutes,
                PowerWatts = powerWatts,
                EarliestStartLocal = new TimeOnly(0, 0),
                LatestEndLocal = new TimeOnly(0, 0),
                BaselineStartLocal = new TimeOnly(12, 0)
            });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Recommendation_ReturnsCheapestWindowForAppliance()
    {
        var client = await _factory.CreateUserClientAsync();
        var appliance = await client.CreateApplianceAsync(null);

        var date = ApiTestHelpers.TomorrowInVienna();

        await _factory.ReplacePricesAsync(
            ApiTestHelpers.HourlyPrices(date, 200m, (13, 20m), (14, 20m)));

        var recommendation = await client
            .GetFromJsonAsync<RecommendationResponseDto>(
                $"/api/appliance/{appliance.Id}/recommendation?date={date:yyyy-MM-dd}");

        Assert.Equal(
            ApiTestHelpers.ViennaToUtc(date, new TimeOnly(13, 0)),
            recommendation!.StartUtc);

        Assert.Equal(120, recommendation.RuntimeMinutes);
        Assert.Equal(4m, recommendation.EnergyKWh);
        Assert.Equal(0.08m, recommendation.EstimatedCostEur);
    }

    [Fact]
    public async Task Recommendation_WithoutPrices_ReturnsNotFound()
    {
        var client = await _factory.CreateUserClientAsync();
        var appliance = await client.CreateApplianceAsync(null);

        await _factory.ReplacePricesAsync([]);

        var date = ApiTestHelpers.TomorrowInVienna();

        var response = await client.GetAsync(
            $"/api/appliance/{appliance.Id}/recommendation?date={date:yyyy-MM-dd}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(9)]
    public async Task Recommendation_OutsideAllowedDates_ReturnsBadRequest(
        int daysFromTomorrow)
    {
        var client = await _factory.CreateUserClientAsync();
        var appliance = await client.CreateApplianceAsync(null);

        var date = ApiTestHelpers.TomorrowInVienna()
            .AddDays(daysFromTomorrow - 1);

        var response = await client.GetAsync(
            $"/api/appliance/{appliance.Id}/recommendation?date={date:yyyy-MM-dd}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Recommendation_WithoutDate_ReturnsBadRequest()
    {
        var client = await _factory.CreateUserClientAsync();
        var appliance = await client.CreateApplianceAsync(null);

        var response = await client.GetAsync(
            $"/api/appliance/{appliance.Id}/recommendation");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
