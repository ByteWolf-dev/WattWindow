using Core;
using Domain.model;
using Mapster;
using Web.Dtos;

namespace Web.ExternalApis.Awattar.Dtos;

public static class MappingConfig
{
    public static void RegisterMappings()
    {
        TypeAdapterConfig<AwattarPriceDto, PriceSlot>
            .NewConfig()
            .Ignore(dest => dest.Id)
            .Map(dest => dest.Market,
                src => "AT")
            .Map(dest => dest.StartUtc,
                src => DateTimeOffset
                    .FromUnixTimeMilliseconds(src.StartTimestamp)
                    .UtcDateTime)
            .Map(dest => dest.EndUtc,
                src => DateTimeOffset
                    .FromUnixTimeMilliseconds(src.EndTimestamp)
                    .UtcDateTime)
            .Map(dest => dest.PriceEurPerMWh,
                src => src.MarketPrice)
            .Map(dest => dest.FetchedAtUtc,
                src => DateTime.UtcNow);

        TypeAdapterConfig<PriceSlot, PriceSlotDto>
            .NewConfig()
            .Map(dest => dest.PriceEurPerKWh,
                src => src.PriceEurPerMWh / 1000m);

        TypeAdapterConfig<WindowRecommendation, RecommendationResponseDto>
            .NewConfig()
            .Map(dest => dest.RuntimeMinutes,
                src => (src.EndUtc - src.StartUtc).TotalMinutes);

        TypeAdapterConfig<SmartPlug, SmartPlugDto>
            .NewConfig();

        TypeAdapterConfig<CreateSmartPlugDto, SmartPlug>
            .NewConfig()
            .Ignore(dest => dest.Id)
            .Ignore(dest => dest.UserId)
            .Ignore(dest => dest.User)
            .Ignore(dest => dest.Appliances)
            .Ignore(dest => dest.ScheduledRuns)
            .Ignore(dest => dest.IsOn)
            .Ignore(dest => dest.LastStateUpdateUtc)
            .Map(dest => dest.IsSimulated, src => true)
            .Map(dest => dest.IsEnabled, src => true)
            .Map(dest => dest.CommandTopic,
                src => $"wattwindow/plugs/{src.DeviceNumber}/set")
            .Map(dest => dest.StateTopic,
                src => $"wattwindow/plugs/{src.DeviceNumber}/state");

        TypeAdapterConfig<User, UserDto>
            .NewConfig();
        
        TypeAdapterConfig<Appliance, ApplianceDto>
            .NewConfig();

        TypeAdapterConfig<CreateApplianceDto, Appliance>
            .NewConfig()
            .Ignore(dest => dest.Id)
            .Ignore(dest => dest.UserId)
            .Ignore(dest => dest.User)
            .Ignore(dest => dest.SmartPlug)
            .Ignore(dest => dest.ScheduledRuns);

        TypeAdapterConfig<UpdateApplianceDto, Appliance>
            .NewConfig()
            .Ignore(dest => dest.Id)
            .Ignore(dest => dest.UserId)
            .Ignore(dest => dest.User)
            .Ignore(dest => dest.SmartPlug)
            .Ignore(dest => dest.ScheduledRuns);
        
        TypeAdapterConfig<ScheduledRun, ScheduledRunDto>
            .NewConfig()
            .Map(
                dest => dest.Status,
                src => src.Status.ToString())
            .Map(
                dest => dest.EstimatedSavingsEur,
                src => src.BaselineCostEur - src.EstimatedCostEur);

        TypeAdapterConfig<SwitchCommand, SwitchCommandDto>
            .NewConfig()
            .Map(
                dest => dest.Action,
                src => src.Action.ToString())
            .Map(
                dest => dest.Status,
                src => src.Status.ToString());

        // Mapster compiles lazily on first Adapt and that is not thread-safe:
        // concurrent first requests failed with CompileException. Compile up front.
        TypeAdapterConfig.GlobalSettings.Compile();
    }
}