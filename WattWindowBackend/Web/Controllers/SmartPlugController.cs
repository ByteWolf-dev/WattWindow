using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MQTTnet.Exceptions;
using Npgsql;
using Web.Dtos;
using Web.Services;

namespace Web.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
[AutoValidateAntiforgeryToken]
public class SmartPlugController : ControllerBase
{
    private readonly SmartPlugService _service;
    private readonly IWebHostEnvironment _environment;

    public SmartPlugController(
        SmartPlugService service,
        IWebHostEnvironment environment)
    {
        _service = service;
        _environment = environment;
    }

    private bool TryGetUserId(out long userId)
    {
        return long.TryParse(
            User.FindFirstValue(ClaimTypes.NameIdentifier),
            out userId) && userId > 0;
    }

    [HttpGet]
    public async Task<ActionResult<List<SmartPlugDto>>> GetAll(
        CancellationToken cancellationToken)
    {
        if (!_environment.IsDevelopment())
            return NotFound();

        if (!TryGetUserId(out var userId))
            return Unauthorized();

        var plugs = await _service.GetAllAsync(
            userId,
            cancellationToken);

        return Ok(plugs);
    }

    [HttpGet("{id:long}")]
    public async Task<ActionResult<SmartPlugDto>> GetById(
        long id,
        CancellationToken cancellationToken)
    {
        if (!_environment.IsDevelopment())
            return NotFound();

        if (!TryGetUserId(out var userId))
            return Unauthorized();

        var plug = await _service.GetByIdAsync(
            userId,
            id,
            cancellationToken);

        if (plug == null)
            return NotFound();

        return Ok(plug);
    }

    [HttpPost]
    public async Task<ActionResult<SmartPlugDto>> Create(
        [FromBody] CreateSmartPlugDto request,
        CancellationToken cancellationToken)
    {
        if (!_environment.IsDevelopment())
            return NotFound();

        if (!TryGetUserId(out var userId))
            return Unauthorized();

        try
        {
            var plug = await _service.CreateAsync(
                userId,
                request,
                cancellationToken);

            return CreatedAtAction(
                nameof(GetById),
                new { id = plug.Id },
                plug);
        }
        catch (KeyNotFoundException ex)
        {
            return BadRequest(ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(ex.Message);
        }
        catch (DbUpdateException ex)
            when (ex.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation
            })
        {
            return Conflict("Device already registered.");
        }
    }

    [HttpPut("{id:long}")]
    public async Task<ActionResult<SmartPlugDto>> Update(
        long id,
        [FromBody] UpdateSmartPlugDto request,
        CancellationToken cancellationToken)
    {
        if (!_environment.IsDevelopment())
            return NotFound();

        if (!TryGetUserId(out var userId))
            return Unauthorized();

        var plug = await _service.UpdateAsync(
            userId,
            id,
            request,
            cancellationToken);

        if (plug == null)
            return NotFound();

        return Ok(plug);
    }

    [HttpDelete("{id:long}")]
    public async Task<IActionResult> Delete(
        long id,
        CancellationToken cancellationToken)
    {
        if (!_environment.IsDevelopment())
            return NotFound();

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
                "Smart plug is referenced by other records.");
        }
    }

    [HttpPost("{id:long}/on")]
    public async Task<IActionResult> SwitchOn(
        long id,
        CancellationToken cancellationToken)
    {
        return await SwitchAsync(
            id,
            true,
            cancellationToken);
    }

    [HttpPost("{id:long}/off")]
    public async Task<IActionResult> SwitchOff(
        long id,
        CancellationToken cancellationToken)
    {
        return await SwitchAsync(
            id,
            false,
            cancellationToken);
    }

    [HttpGet("{id:long}/state")]
    public async Task<IActionResult> GetState(
        long id,
        CancellationToken cancellationToken)
    {
        if (!_environment.IsDevelopment())
            return NotFound();

        if (!TryGetUserId(out var userId))
            return Unauthorized();

        var plug = await _service.GetByIdAsync(
            userId,
            id,
            cancellationToken);

        if (plug == null)
            return NotFound();

        return Ok(new
        {
            plug.Id,
            plug.IsOn,
            plug.LastStateUpdateUtc
        });
    }

    private async Task<IActionResult> SwitchAsync(
        long id,
        bool turnOn,
        CancellationToken cancellationToken)
    {
        if (!_environment.IsDevelopment())
            return NotFound();

        if (!TryGetUserId(out var userId))
            return Unauthorized();

        try
        {
            await _service.SwitchAsync(
                userId,
                id,
                turnOn,
                cancellationToken);

            return Accepted(new
            {
                SmartPlugId = id,
                Command = turnOn ? "ON" : "OFF",
                Message = "Command published. Awaiting device state."
            });
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(ex.Message);
        }
        catch (MqttCommunicationException)
        {
            return StatusCode(
                503, "MQTT communication failed.");
        }
    }
}