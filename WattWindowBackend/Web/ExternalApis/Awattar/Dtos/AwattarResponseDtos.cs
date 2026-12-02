using System.Text.Json.Serialization;

namespace Web.ExternalApis.Awattar.Dtos;

public class AwattarResponseDto
{
    [JsonPropertyName("object")]
    public string Object { get; set; } = string.Empty;

    [JsonPropertyName("data")]
    public required List<AwattarPriceDto> Data { get; set; }
}