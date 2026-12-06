using Web.ExternalApis.Awattar;
using Web.ExternalApis.Awattar.Dtos;

namespace TestProject.Helpers;

public sealed class FakeAwattarClient : IAwattarClient
{
    public List<AwattarPriceDto> Prices { get; set; } = [];

    public Task<List<AwattarPriceDto>> GetPricesAsync(
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(Prices.ToList());
    }

    public static AwattarPriceDto Price(
        DateTime startUtc,
        DateTime endUtc,
        decimal price,
        string unit = "Eur/MWh")
    {
        return new AwattarPriceDto
        {
            StartTimestamp = new DateTimeOffset(startUtc)
                .ToUnixTimeMilliseconds(),
            EndTimestamp = new DateTimeOffset(endUtc)
                .ToUnixTimeMilliseconds(),
            MarketPrice = price,
            Unit = unit
        };
    }
}
