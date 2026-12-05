using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Web.Dtos;
using Web.Services;

namespace Web.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public sealed class StatisticsController : ControllerBase
{
    private readonly StatisticsService _statisticsService;

    public StatisticsController(
        StatisticsService statisticsService)
    {
        _statisticsService = statisticsService;
    }

    [HttpGet("monthly")]
    public async Task<ActionResult<StatisticsDto>> GetMonthly(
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

        var result = await _statisticsService.GetMonthlyAsync(
            userId,
            year,
            month,
            cancellationToken);

        return Ok(result);
    }

    private bool TryGetUserId(out long userId)
    {
        return long.TryParse(
            User.FindFirstValue(ClaimTypes.NameIdentifier),
            out userId) && userId > 0;
    }
}