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
public class ScheduledRunController : ControllerBase
{
    private readonly ScheduledRunService _service;

    public ScheduledRunController(
        ScheduledRunService service)
    {
        _service = service;
    }

    private bool TryGetUserId(out long userId)
    {
        return long.TryParse(
            User.FindFirstValue(ClaimTypes.NameIdentifier),
            out userId) && userId > 0;
    }

    [HttpGet]
    public async Task<ActionResult<List<ScheduledRunDto>>> GetAll(
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        var runs = await _service.GetAllAsync(
            userId,
            cancellationToken);

        return Ok(runs);
    }

    [HttpGet("{id:long}")]
    public async Task<ActionResult<ScheduledRunDto>> GetById(
        long id,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        var run = await _service.GetByIdAsync(
            userId,
            id,
            cancellationToken);

        if (run == null)
            return NotFound();

        return Ok(run);
    }

    [HttpPost]
    public async Task<ActionResult<ScheduledRunDto>> Create(
        [FromBody] CreateScheduledRunDto request,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        if (!request.Date.HasValue)
            return BadRequest("A date must be provided.");

        try
        {
            var run = await _service.CreateAsync(
                userId,
                request.ApplianceId,
                request.Date.Value,
                cancellationToken);

            return CreatedAtAction(
                nameof(GetById),
                new { id = run.Id },
                run);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(ex.Message);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(ex.Message);
        }
        catch (PostgresException ex)
            when (ex.SqlState ==
                  PostgresErrorCodes.SerializationFailure)
        {
            return Conflict(
                "A concurrent scheduling operation occurred. " +
                "Please try again.");
        }
        catch (DbUpdateException ex)
            when (ex.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.SerializationFailure
            })
        {
            return Conflict(
                "A concurrent scheduling operation occurred. " +
                "Please try again.");
        }
        catch (DbUpdateException ex)
            when (ex.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.ForeignKeyViolation
            })
        {
            return Conflict(
                "A referenced resource is no longer available.");
        }
    }

    [HttpPost("{id:long}/cancel")]
    public async Task<ActionResult<ScheduledRunDto>> Cancel(
        long id,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        try
        {
            var run = await _service.CancelAsync(
                userId,
                id,
                cancellationToken);

            if (run == null)
                return NotFound();

            return Ok(run);
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(ex.Message);
        }
        catch (PostgresException ex)
            when (ex.SqlState ==
                  PostgresErrorCodes.SerializationFailure)
        {
            return Conflict(
                "The scheduled run was modified concurrently. " +
                "Please try again.");
        }
        catch (DbUpdateException ex)
            when (ex.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.SerializationFailure
            })
        {
            return Conflict(
                "The scheduled run was modified concurrently. " +
                "Please try again.");
        }
    }
}