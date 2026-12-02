using Domain;
using Mapster;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Web.ExternalApis.Awattar.Dtos;

namespace Web.Controllers;

[ApiController]
[Route("api/[controller]")]
public class PricesController : ControllerBase
{
    private readonly WattWindowDbContext _context;

    private static readonly TimeZoneInfo AustrianTimeZone =
        TimeZoneInfo.FindSystemTimeZoneById("Europe/Vienna");

    public PricesController(WattWindowDbContext context)
    {
        _context = context;
    }

    [HttpGet("current")]
    public async Task<ActionResult<PriceSlotDto>> GetCurrent(
        CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;

        var price = await _context.PriceSlots
            .AsNoTracking()
            .Where(p => p.Market == "AT")
            .Where(p => p.StartUtc <= now &&
                        p.EndUtc > now)
            .OrderByDescending(p => p.StartUtc)
            .FirstOrDefaultAsync(cancellationToken);

        if (price == null)
            return NotFound("No current price available.");

        return Ok(price.Adapt<PriceSlotDto>());
    }

    [HttpGet("today")]
    public async Task<ActionResult<List<PriceSlotDto>>> GetToday(
        CancellationToken cancellationToken)
    {
        var today = GetAustrianDate();

        return Ok(await GetPricesForDayAsync(
            today, cancellationToken));
    }

    [HttpGet("tomorrow")]
    public async Task<ActionResult<List<PriceSlotDto>>> GetTomorrow(
        CancellationToken cancellationToken)
    {
        var tomorrow = GetAustrianDate().AddDays(1);

        return Ok(await GetPricesForDayAsync(
            tomorrow, cancellationToken));
    }

    [HttpGet("range")]
    public async Task<ActionResult<List<PriceSlotDto>>> GetRange(
        [FromQuery] DateTimeOffset? start,
        [FromQuery] DateTimeOffset? end,
        CancellationToken cancellationToken)
    {
        if (start == null || end == null)
            return BadRequest("Start and end are required.");

        if (start >= end)
            return BadRequest("Start must be before end.");

        if (end.Value - start.Value > TimeSpan.FromDays(31))
            return BadRequest("Maximum range is 31 days.");

        return Ok(await GetPricesAsync(
            start.Value.UtcDateTime,
            end.Value.UtcDateTime,
            cancellationToken));
    }

    private async Task<List<PriceSlotDto>> GetPricesAsync(
        DateTime startUtc,
        DateTime endUtc,
        CancellationToken cancellationToken)
    {
        var prices = await _context.PriceSlots
            .AsNoTracking()
            .Where(p => p.Market == "AT")
            .Where(p => p.StartUtc < endUtc && p.EndUtc > startUtc)
            .OrderBy(p => p.StartUtc)
            .ToListAsync(cancellationToken);

        return prices.Adapt<List<PriceSlotDto>>();
    }

    private async Task<List<PriceSlotDto>> GetPricesForDayAsync(
        DateOnly date,
        CancellationToken cancellationToken)
    {
        var startUtc = TimeZoneInfo.ConvertTimeToUtc(
            date.ToDateTime(TimeOnly.MinValue),
            AustrianTimeZone);

        var endUtc = TimeZoneInfo.ConvertTimeToUtc(
            date.AddDays(1).ToDateTime(TimeOnly.MinValue),
            AustrianTimeZone);

        return await GetPricesAsync(
            startUtc, endUtc, cancellationToken);
    }

    private static DateOnly GetAustrianDate()
    {
        var localTime = TimeZoneInfo.ConvertTimeFromUtc(
            DateTime.UtcNow,
            AustrianTimeZone);

        return DateOnly.FromDateTime(localTime);
    }
}