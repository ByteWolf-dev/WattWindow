using Mapster;
using Microsoft.AspNetCore.Mvc;
using Web.Dtos;
using Web.ExternalApis.Awattar.Dtos;
using Web.Services;

namespace Web.Controllers;

[ApiController]
[Route("api/[controller]")]
public class RecommendationController : ControllerBase
{
    private readonly RecommendationService _service;

    public RecommendationController(
        RecommendationService service)
    {
        _service = service;
    }

    [HttpPost]
    public async Task<ActionResult<RecommendationResponseDto>>
        GetRecommendation(
            [FromBody] RecommendationRequestDto request,
            CancellationToken cancellationToken)
    {
        if (request.EarliestStartUtc is null ||
            request.LatestEndUtc is null)
        {
            return BadRequest("Start and end are required.");
        }

        var start = request.EarliestStartUtc.Value.UtcDateTime;
        var end = request.LatestEndUtc.Value.UtcDateTime;

        if (start >= end)
            return BadRequest(
                "Earliest start must be before latest end.");

        if (start < DateTime.UtcNow)
            return BadRequest(
                "Earliest start cannot be in the past.");

        if (end - start > TimeSpan.FromDays(7))
            return BadRequest(
                "Maximum recommendation range is seven days.");

        if (end - start <
            TimeSpan.FromMinutes(request.RuntimeMinutes))
        {
            return BadRequest(
                "Appliance runtime exceeds the available window.");
        }

        var recommendation =
            await _service.GetRecommendationAsync(
                request.RuntimeMinutes,
                request.PowerWatts,
                start,
                end,
                cancellationToken);

        if (recommendation == null)
            return NotFound(
                "No suitable operating window was found.");

        return Ok(
            recommendation.Adapt<RecommendationResponseDto>());
    }
}