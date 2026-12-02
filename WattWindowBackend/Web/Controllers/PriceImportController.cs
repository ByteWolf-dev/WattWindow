using Microsoft.AspNetCore.Mvc;
using Web.Services;

namespace Web.Controllers;

[ApiController]
[Route("api/[controller]")]
public class PriceImportController : ControllerBase
{
    private readonly PriceImportService _priceImportService;

    public PriceImportController(
        PriceImportService priceImportService)
    {
        _priceImportService = priceImportService;
    }

    [HttpPost]
    public async Task<IActionResult> ImportPrices(
        CancellationToken cancellationToken)
    {
        await _priceImportService
            .ImportPricesAsync(cancellationToken);

        return Ok(new
        {
            Message = "Prices imported successfully.",
            ImportedAtUtc = DateTime.UtcNow
        });
    }
}