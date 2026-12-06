using Core;
using Domain.enums;
using Domain.model;
using Domain.model.enums;
using Mapster;
using TestProject.Helpers;
using Web.Dtos;
using Web.ExternalApis.Awattar.Dtos;

namespace TestProject.Mapping;

public class MappingConfigTests
{
    public MappingConfigTests()
    {
        MappingConfig.RegisterMappings();
    }

    [Fact]
    public void AwattarPrice_MapsToAustrianPriceSlotInUtc()
    {
        var start = new DateTime(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc);

        var dto = FakeAwattarClient.Price(
            start,
            start.AddHours(1),
            123.45m);

        var slot = dto.Adapt<PriceSlot>();

        Assert.Equal("AT", slot.Market);
        Assert.Equal(start, slot.StartUtc);
        Assert.Equal(start.AddHours(1), slot.EndUtc);
        Assert.Equal(DateTimeKind.Utc, slot.StartUtc.Kind);
        Assert.Equal(123.45m, slot.PriceEurPerMWh);
        Assert.Equal(0, slot.Id);
    }

    [Fact]
    public void PriceSlot_MapsPricePerKWh()
    {
        var slot = new PriceSlot
        {
            PriceEurPerMWh = 250m
        };

        var dto = slot.Adapt<PriceSlotDto>();

        Assert.Equal(250m, dto.PriceEurPerMWh);
        Assert.Equal(0.25m, dto.PriceEurPerKWh);
    }

    [Fact]
    public void CreateSmartPlug_BuildsTopicsFromDeviceNumber()
    {
        var request = new CreateSmartPlugDto
        {
            Name = "Washer plug",
            DeviceNumber = 7
        };

        var plug = request.Adapt<SmartPlug>();

        Assert.Equal("Washer plug", plug.Name);
        Assert.Equal("wattwindow/plugs/7/set", plug.CommandTopic);
        Assert.Equal("wattwindow/plugs/7/state", plug.StateTopic);
        Assert.True(plug.IsSimulated);
        Assert.True(plug.IsEnabled);
        Assert.Null(plug.IsOn);
    }

    [Fact]
    public void ScheduledRun_MapsStatusAndSavings()
    {
        var run = new ScheduledRun
        {
            Id = 3,
            Status = ScheduledRunStatus.Running,
            BaselineCostEur = 0.9m,
            EstimatedCostEur = 0.25m
        };

        run.SwitchCommands.Add(new SwitchCommand
        {
            Action = SwitchAction.Off,
            Status = SwitchCommandStatus.RetryPending
        });

        var dto = run.Adapt<ScheduledRunDto>();

        Assert.Equal("Running", dto.Status);
        Assert.Equal(0.65m, dto.EstimatedSavingsEur);

        var command = Assert.Single(dto.SwitchCommands);
        Assert.Equal("Off", command.Action);
        Assert.Equal("RetryPending", command.Status);
    }

    [Fact]
    public void WindowRecommendation_MapsRuntimeMinutes()
    {
        var start = new DateTime(2026, 12, 2, 10, 0, 0, DateTimeKind.Utc);

        var recommendation = new WindowRecommendation
        {
            StartUtc = start,
            EndUtc = start.AddMinutes(95),
            EstimatedCostEur = 0.1m,
            EnergyKWh = 1.5m
        };

        var dto = recommendation.Adapt<RecommendationResponseDto>();

        Assert.Equal(95, dto.RuntimeMinutes);
        Assert.Equal(start, dto.StartUtc);
        Assert.Equal(0.1m, dto.EstimatedCostEur);
        Assert.Equal(1.5m, dto.EnergyKWh);
    }

    [Fact]
    public void UpdateAppliance_DoesNotOverwriteOwner()
    {
        var appliance = new Appliance
        {
            Id = 10,
            UserId = 4,
            Name = "Old"
        };

        var request = new UpdateApplianceDto
        {
            Name = "New",
            RuntimeMinutes = 30,
            PowerWatts = 500,
            EarliestStartLocal = new TimeOnly(8, 0),
            LatestEndLocal = new TimeOnly(12, 0),
            BaselineStartLocal = new TimeOnly(9, 0),
            IsEnabled = false
        };

        request.Adapt(appliance);

        Assert.Equal(10, appliance.Id);
        Assert.Equal(4, appliance.UserId);
        Assert.Equal("New", appliance.Name);
        Assert.False(appliance.IsEnabled);
    }
}
