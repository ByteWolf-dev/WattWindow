using System.Net.Http.Json;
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
        var response = await _httpClient
            .GetFromJsonAsync<AwattarResponseDto>(
                "v1/marketdata",
                cancellationToken);

        return response?.Data
               ?? throw new InvalidOperationException(
                   "Invalid response from aWATTar API.");
    }
}