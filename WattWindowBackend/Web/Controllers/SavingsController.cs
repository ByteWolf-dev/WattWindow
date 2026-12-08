using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Web.Dtos;
using Web.Services;

namespace Web.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public sealed class SavingsController : ControllerBase
{
    private readonly SavingsService _savingsService;

    public SavingsController(SavingsService savingsService)
    {
        _savingsService = savingsService;
    }

    [HttpGet("monthly")]
    public async Task<ActionResult<SavingsDto>> GetMonthly(
        [FromQuery] int year,
        [FromQuery] int month,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        if (year is < 2000 or > 9998)
            return BadRequest("Invalid year.");

        if (month is < 1 or > 12)
            return BadRequest("Invalid month.");

        var result = await _savingsService.GetMonthlyAsync(
            userId,
            year,
            month,
            cancellationToken);

        return Ok(result);
    }

    /// <summary>The savings of <paramref name="months"/> months (1–24) ending with year/month, oldest first.</summary>
    [HttpGet("history")]
    public async Task<ActionResult<List<SavingsDto>>> GetHistory(
        [FromQuery] int year,
        [FromQuery] int month,
        [FromQuery] int months,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        if (year is < 2000 or > 9998)
            return BadRequest("Invalid year.");

        if (month is < 1 or > 12)
            return BadRequest("Invalid month.");

        if (months is < 1 or > 24)
            return BadRequest("Months must be between 1 and 24.");

        var result = new List<SavingsDto>(months);
        var first = new DateOnly(year, month, 1).AddMonths(1 - months);

        for (var i = 0; i < months; i++)
        {
            var day = first.AddMonths(i);
            result.Add(await _savingsService.GetMonthlyAsync(
                userId, day.Year, day.Month, cancellationToken));
        }

        return Ok(result);
    }

    private bool TryGetUserId(out long userId)
    {
        return long.TryParse(
            User.FindFirstValue(ClaimTypes.NameIdentifier),
            out userId) && userId > 0;
    }
}