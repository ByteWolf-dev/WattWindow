using Web.ExternalApis.Awattar.Dtos;

namespace Web.ExternalApis.Awattar;

public class AwattarClient : IAwattarClient
{
    private readonly HttpClient _httpClient;

    public AwattarClient(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<List<AwattarPriceDto>> GetPricesAsync(
        CancellationToken cancellationToken = default)
    {
        // Without a range aWATTar returns only the next 24 hours, so tomorrow evening's prices would
        // arrive a day late. Ask for 48 hours; the API returns what has been published so far.
        var start = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 3_600_000 * 3_600_000;
        var end = start + 48 * 3_600_000L;

        var response = await _httpClient
            .GetFromJsonAsync<AwattarResponseDto>(
                $"v1/marketdata?start={start}&end={end}",
                cancellationToken);

        return response?.Data
               ?? throw new InvalidOperationException(
                   "Invalid response from aWATTar API.");
    }
}