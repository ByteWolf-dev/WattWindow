using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Web.Dtos;
using Web.Services;

namespace Web.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
[AutoValidateAntiforgeryToken]
public class ApplianceController : ControllerBase
{
    private readonly ApplianceService _service;
    
    private readonly ApplianceRecommendationService _recommendationService;

    public ApplianceController(
        ApplianceService service,
        ApplianceRecommendationService recommendationService)
    {
        _service = service;
        _recommendationService = recommendationService;
    }

    private bool TryGetUserId(out long userId)
    {
        return long.TryParse(
            User.FindFirstValue(ClaimTypes.NameIdentifier),
            out userId) && userId > 0;
    }

    [HttpGet]
    public async Task<ActionResult<List<ApplianceDto>>> GetAll(
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        var appliances = await _service.GetAllAsync(
            userId,
            cancellationToken);

        return Ok(appliances);
    }

    [HttpGet("{id:long}")]
    public async Task<ActionResult<ApplianceDto>> GetById(
        long id,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        var appliance = await _service.GetByIdAsync(
            userId,
            id,
            cancellationToken);

        if (appliance == null)
            return NotFound();

        return Ok(appliance);
    }

    [HttpPost]
    public async Task<ActionResult<ApplianceDto>> Create(
        [FromBody] CreateApplianceDto request,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        try
        {
            var appliance = await _service.CreateAsync(
                userId,
                request,
                cancellationToken);

            return CreatedAtAction(
                nameof(GetById),
                new { id = appliance.Id },
                appliance);
        }
        catch (KeyNotFoundException)
        {
            return Unauthorized();
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ex.Message);
        }
        catch (DbUpdateException ex)
            when (ex.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.ForeignKeyViolation
            })
        {
            return Conflict(
                "The referenced resource is no longer available.");
        }
    }

    [HttpPut("{id:long}")]
    public async Task<ActionResult<ApplianceDto>> Update(
        long id,
        [FromBody] UpdateApplianceDto request,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        try
        {
            var appliance = await _service.UpdateAsync(
                userId,
                id,
                request,
                cancellationToken);

            if (appliance == null)
                return NotFound();

            return Ok(appliance);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ex.Message);
        }
        catch (DbUpdateException ex)
            when (ex.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.ForeignKeyViolation
            })
        {
            return Conflict(
                "The referenced resource is no longer available.");
        }
    }

    [HttpDelete("{id:long}")]
    public async Task<IActionResult> Delete(
        long id,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        try
        {
            var deleted = await _service.DeleteAsync(
                userId,
                id,
                cancellationToken);

            if (!deleted)
                return NotFound();

            return NoContent();
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(ex.Message);
        }
        catch (DbUpdateException ex)
            when (ex.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.ForeignKeyViolation
            })
        {
            return Conflict(
                "Appliance is referenced by other records.");
        }
    }
    
    [HttpGet("{id:long}/recommendation")]
    public async Task<ActionResult<RecommendationResponseDto>>
        GetRecommendation(
            long id,
            [FromQuery] DateOnly? date,
            CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        if (!date.HasValue)
            return BadRequest("A date must be provided.");

        var appliance = await _service.GetByIdAsync(
            userId,
            id,
            cancellationToken);

        if (appliance == null)
            return NotFound();

        try
        {
            var recommendation =
                await _recommendationService.RecommendAsync(
                    appliance,
                    date.Value,
                    cancellationToken);

            if (recommendation == null)
            {
                return NotFound(
                    "No suitable operating window is available.");
            }

            return Ok(recommendation);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ex.Message);
        }
    }
}