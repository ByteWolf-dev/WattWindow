using System.Text.Json.Serialization;

namespace Web.ExternalApis.Awattar.Dtos;

public class AwattarPriceDto
{
    [JsonPropertyName("start_timestamp")]
    public required long StartTimestamp { get; set; }

    [JsonPropertyName("end_timestamp")]
    public required long EndTimestamp { get; set; }

    [JsonPropertyName("marketprice")]
    public required decimal MarketPrice { get; set; }

    [JsonPropertyName("unit")]
    public required string Unit { get; set; }
}