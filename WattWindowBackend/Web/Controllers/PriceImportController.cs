using Microsoft.AspNetCore.Mvc;
using Web.Services;

namespace Web.Controllers;

// Development tool: in production PriceFetchWorker imports prices on its own,
// and a public trigger would let anyone hammer the aWATTar API through us.
[ApiController]
[Route("api/[controller]")]
public class PriceImportController : ControllerBase
{
    private readonly PriceImportService _priceImportService;
    private readonly IWebHostEnvironment _environment;

    public PriceImportController(
        PriceImportService priceImportService,
        IWebHostEnvironment environment)
    {
        _priceImportService = priceImportService;
        _environment = environment;
    }

    [HttpPost]
    public async Task<IActionResult> ImportPrices(
        CancellationToken cancellationToken)
    {
        if (!_environment.IsDevelopment())
            return NotFound();

        await _priceImportService
            .ImportPricesAsync(cancellationToken);

        return Ok(new
        {
            Message = "Prices imported successfully.",
            ImportedAtUtc = DateTime.UtcNow
        });
    }
}