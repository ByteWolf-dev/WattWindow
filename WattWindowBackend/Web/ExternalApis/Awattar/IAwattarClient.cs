using Web.ExternalApis.Awattar.Dtos;

namespace Web.ExternalApis.Awattar;

public interface IAwattarClient
{
    Task<List<AwattarPriceDto>> GetPricesAsync(
        CancellationToken cancellationToken = default);
}