using Microsoft.AspNetCore.Mvc;
using Web.ExternalApis.Awattar;
using Web.ExternalApis.Awattar.Dtos;

namespace Web.Controllers;

// Development tool: raw pass-through to aWATTar. Clients read stored prices from /api/prices.
[ApiController]
[Route("api/[controller]")]
public class AwattarController : ControllerBase
{
    private readonly IAwattarClient _awattarClient;
    private readonly IWebHostEnvironment _environment;

    public AwattarController(
        IAwattarClient awattarClient,
        IWebHostEnvironment environment)
    {
        _awattarClient = awattarClient;
        _environment = environment;
    }

    [HttpGet]
    public async Task<ActionResult<List<AwattarPriceDto>>> GetPrices(
        CancellationToken cancellationToken)
    {
        if (!_environment.IsDevelopment())
            return NotFound();

        var prices = await _awattarClient
            .GetPricesAsync(cancellationToken);

        return Ok(prices);
    }
}