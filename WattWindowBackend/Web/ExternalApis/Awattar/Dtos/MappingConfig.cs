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
            .Map(
                dest => dest.RuntimeMinutes,
                src => (src.EndUtc - src.StartUtc).TotalMinutes);
    }
}