using Microsoft.AspNetCore.Mvc;
using Web.ExternalApis.Awattar;
using Web.ExternalApis.Awattar.Dtos;

namespace Web.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AwattarController : ControllerBase
{
    private readonly IAwattarClient _awattarClient;

    public AwattarController(IAwattarClient awattarClient)
    {
        _awattarClient = awattarClient;
    }

    [HttpGet]
    public async Task<ActionResult<List<AwattarPriceDto>>> GetPrices(
        CancellationToken cancellationToken)
    {
        var prices = await _awattarClient
            .GetPricesAsync(cancellationToken);

        return Ok(prices);
    }
}