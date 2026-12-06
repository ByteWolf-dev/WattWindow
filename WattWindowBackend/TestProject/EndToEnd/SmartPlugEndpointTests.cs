using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Web.Dtos;
using Web.Services;

namespace TestProject.EndToEnd;

[Collection(ApiCollection.Name)]
public class SmartPlugEndpointTests
{
    private readonly WattWindowApiFactory _factory;

    public SmartPlugEndpointTests(WattWindowApiFactory factory)
    {
        _factory = factory;
    }

    private Task ReportStateAsync(SmartPlugDto plug, string payload)
    {
        return _factory.UseServiceAsync<SmartPlugStateService, bool>(
            async service =>
            {
                await service.HandleStateAsync(plug.StateTopic, payload);
                return true;
            });
    }

    [Fact]
    public async Task Create_RegistersSimulatedPlugWithTopics()
    {
        var client = await _factory.CreateUserClientAsync();
        var deviceNumber = ApiTestHelpers.NewDeviceNumber();

        var response = await client.PostAsJsonAsync(
            "/api/smartplug",
            new CreateSmartPlugDto
            {
                Name = "Living room",
                DeviceNumber = deviceNumber
            });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var plug = await response.Content.ReadFromJsonAsync<SmartPlugDto>();

        Assert.Equal($"wattwindow/plugs/{deviceNumber}/set", plug!.CommandTopic);
        Assert.Equal($"wattwindow/plugs/{deviceNumber}/state", plug.StateTopic);
        Assert.True(plug.IsSimulated);
        Assert.True(plug.IsEnabled);
        Assert.Null(plug.IsOn);
    }

    [Fact]
    public async Task Create_WithTakenDeviceNumber_ReturnsConflict()
    {
        var first = await _factory.CreateUserClientAsync();
        var second = await _factory.CreateUserClientAsync();

        var deviceNumber = ApiTestHelpers.NewDeviceNumber();

        var request = new CreateSmartPlugDto
        {
            Name = "Plug",
            DeviceNumber = deviceNumber
        };

        var created = await first.PostAsJsonAsync("/api/smartplug", request);
        var duplicate = await second.PostAsJsonAsync("/api/smartplug", request);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
    }

    [Fact]
    public async Task Update_ChangesNameAndEnabledFlag()
    {
        var client = await _factory.CreateUserClientAsync();
        var plug = await client.CreatePlugAsync();

        var response = await client.PutAsJsonAsync(
            $"/api/smartplug/{plug.Id}",
            new UpdateSmartPlugDto
            {
                Name = "Garage",
                IsEnabled = false
            });

        var updated = await response.Content.ReadFromJsonAsync<SmartPlugDto>();

        Assert.Equal("Garage", updated!.Name);
        Assert.False(updated.IsEnabled);
        Assert.Equal(plug.CommandTopic, updated.CommandTopic);
    }

    [Fact]
    public async Task Plug_IsNotVisibleToOtherUsers()
    {
        var owner = await _factory.CreateUserClientAsync();
        var stranger = await _factory.CreateUserClientAsync();

        var plug = await owner.CreatePlugAsync();

        var get = await stranger.GetAsync($"/api/smartplug/{plug.Id}");
        var list = await stranger.GetFromJsonAsync<List<SmartPlugDto>>("/api/smartplug");

        Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
        Assert.Empty(list!);
    }

    [Fact]
    public async Task State_ReflectsReportedDeviceState()
    {
        var client = await _factory.CreateUserClientAsync();
        var plug = await client.CreatePlugAsync();

        await ReportStateAsync(plug, "ON");

        var state = await client.GetFromJsonAsync<PlugState>(
            $"/api/smartplug/{plug.Id}/state");

        Assert.True(state!.IsOn);
        Assert.NotNull(state.LastStateUpdateUtc);
    }

    [Fact]
    public async Task Delete_RequiresConfirmedOffState()
    {
        var client = await _factory.CreateUserClientAsync();
        var plug = await client.CreatePlugAsync();

        var unknownState = await client.DeleteAsync($"/api/smartplug/{plug.Id}");

        Assert.Equal(HttpStatusCode.Conflict, unknownState.StatusCode);

        await ReportStateAsync(plug, "ON");

        var stillOn = await client.DeleteAsync($"/api/smartplug/{plug.Id}");

        Assert.Equal(HttpStatusCode.Conflict, stillOn.StatusCode);

        await ReportStateAsync(plug, "OFF");

        var deleted = await client.DeleteAsync($"/api/smartplug/{plug.Id}");

        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
    }

    [Fact]
    public async Task Delete_WithAssignedAppliance_ReturnsConflict()
    {
        var client = await _factory.CreateUserClientAsync();
        var plug = await client.CreatePlugAsync();

        await client.CreateApplianceAsync(plug.Id);
        await ReportStateAsync(plug, "OFF");

        var response = await client.DeleteAsync($"/api/smartplug/{plug.Id}");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);

        var exists = await _factory.UseDbAsync(context =>
            context.SmartPlugs.AnyAsync(p => p.Id == plug.Id));

        Assert.True(exists);
    }

    [Fact]
    public async Task SwitchOn_WhenDisabled_ReturnsConflict()
    {
        var client = await _factory.CreateUserClientAsync();
        var plug = await client.CreatePlugAsync();

        await client.PutAsJsonAsync(
            $"/api/smartplug/{plug.Id}",
            new UpdateSmartPlugDto
            {
                Name = plug.Name,
                IsEnabled = false
            });

        var response = await client.PostAsync($"/api/smartplug/{plug.Id}/on", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("disabled", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Switch_WithoutBroker_ReturnsConflict()
    {
        var client = await _factory.CreateUserClientAsync();
        var plug = await client.CreatePlugAsync();

        var response = await client.PostAsync($"/api/smartplug/{plug.Id}/off", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("MQTT", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Switch_UnknownPlug_ReturnsNotFound()
    {
        var client = await _factory.CreateUserClientAsync();

        var response = await client.PostAsync("/api/smartplug/999999/on", null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private sealed record PlugState(
        long Id,
        bool? IsOn,
        DateTime? LastStateUpdateUtc);
}
