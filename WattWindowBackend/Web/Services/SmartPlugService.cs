using Domain;
using Domain.model;
using Domain.enums;
using Domain.model.enums;
using Mapster;
using Microsoft.EntityFrameworkCore;
using Web.Dtos;
using Web.MQTT;

namespace Web.Services;

public class SmartPlugService
{
    private readonly WattWindowDbContext _context;
    private readonly MqttService _mqttService;

    public SmartPlugService(
        WattWindowDbContext context,
        MqttService mqttService)
    {
        _context = context;
        _mqttService = mqttService;
    }

    public async Task<List<SmartPlugDto>> GetAllAsync(
        long userId,
        CancellationToken cancellationToken = default)
    {
        var plugs = await _context.SmartPlugs
            .AsNoTracking()
            .Where(p => p.UserId == userId)
            .OrderBy(p => p.Id)
            .ToListAsync(cancellationToken);

        return plugs.Adapt<List<SmartPlugDto>>();
    }

    public async Task<SmartPlugDto?> GetByIdAsync(
        long userId,
        long id,
        CancellationToken cancellationToken = default)
    {
        var plug = await _context.SmartPlugs
            .AsNoTracking()
            .FirstOrDefaultAsync(
                p => p.Id == id && p.UserId == userId,
                cancellationToken);

        return plug?.Adapt<SmartPlugDto>();
    }

    public async Task<SmartPlugDto> CreateAsync(
        long userId,
        CreateSmartPlugDto request,
        CancellationToken cancellationToken = default)
    {
        if (!await _context.Users.AnyAsync(
                u => u.Id == userId,
                cancellationToken))
        {
            throw new KeyNotFoundException(
                "User not found.");
        }

        var plug = request.Adapt<SmartPlug>();

        plug.UserId = userId;
        plug.IsSimulated = true;
        plug.IsEnabled = true;

        var exists = await _context.SmartPlugs
            .AnyAsync(
                p => p.CommandTopic == plug.CommandTopic ||
                     p.StateTopic == plug.StateTopic,
                cancellationToken);

        if (exists)
        {
            throw new InvalidOperationException(
                "Smart plug device number is already registered.");
        }

        _context.SmartPlugs.Add(plug);

        await _context.SaveChangesAsync(cancellationToken);

        return plug.Adapt<SmartPlugDto>();
    }

    public async Task<SmartPlugDto?> UpdateAsync(
        long userId,
        long id,
        UpdateSmartPlugDto request,
        CancellationToken cancellationToken = default)
    {
        var plug = await _context.SmartPlugs
            .FirstOrDefaultAsync(
                p => p.Id == id && p.UserId == userId,
                cancellationToken);

        if (plug == null)
            return null;

        plug.Name = request.Name;
        plug.IsEnabled = request.IsEnabled;

        await _context.SaveChangesAsync(cancellationToken);

        return plug.Adapt<SmartPlugDto>();
    }

    public async Task<bool> DeleteAsync(
        long userId,
        long id,
        CancellationToken cancellationToken = default)
    {
        var plug = await _context.SmartPlugs
            .FirstOrDefaultAsync(
                p => p.Id == id && p.UserId == userId,
                cancellationToken);

        if (plug == null)
            return false;

        if (plug.IsOn != false)
        {
            throw new InvalidOperationException(
                "Smart plug must be confirmed OFF before deletion.");
        }

        var hasAppliances = await _context.Appliances
            .AnyAsync(
                a => a.SmartPlugId == id,
                cancellationToken);

        if (hasAppliances)
        {
            throw new InvalidOperationException(
                "Smart plug is assigned to an appliance.");
        }

        var hasScheduledRuns = await _context.ScheduledRuns
            .AnyAsync(
                r => r.SmartPlugId == id,
                cancellationToken);

        if (hasScheduledRuns)
        {
            throw new InvalidOperationException(
                "Smart plug has scheduled run history.");
        }

        _context.SmartPlugs.Remove(plug);

        await _context.SaveChangesAsync(cancellationToken);

        return true;
    }

    public async Task SwitchAsync(
        long userId,
        long id,
        bool turnOn,
        CancellationToken cancellationToken = default)
    {
        var plug = await _context.SmartPlugs
            .AsNoTracking()
            .FirstOrDefaultAsync(
                p => p.Id == id && p.UserId == userId,
                cancellationToken)
            ?? throw new KeyNotFoundException(
                "Smart plug not found.");

        if (!plug.IsSimulated)
        {
            throw new InvalidOperationException(
                "Only simulated plugs can be switched.");
        }

        if (turnOn && !plug.IsEnabled)
        {
            throw new InvalidOperationException(
                "Smart plug is disabled.");
        }

        // Prevent manual commands from interfering
        // with active scheduled runs.

        var hasActiveRun = await _context.ScheduledRuns
            .AnyAsync(
                r => r.SmartPlugId == plug.Id &&
                     (
                         r.Status == ScheduledRunStatus.Pending ||
                         r.Status == ScheduledRunStatus.Scheduled ||
                         r.Status == ScheduledRunStatus.Running
                     ),
                cancellationToken);

        if (hasActiveRun)
        {
            throw new InvalidOperationException(
                "Manual switching is unavailable while " +
                "the plug has an active scheduled run.");
        }

        if (!_mqttService.IsConnected)
        {
            throw new InvalidOperationException(
                "MQTT broker is unavailable.");
        }

        await _mqttService.PublishAsync(
            plug.CommandTopic,
            turnOn ? "ON" : "OFF",
            cancellationToken);
    }
}