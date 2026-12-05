using Domain;
using Domain.model;
using Mapster;
using Microsoft.EntityFrameworkCore;
using Web.Dtos;

namespace Web.Services;

public class ApplianceService
{
    private readonly WattWindowDbContext _context;

    public ApplianceService(WattWindowDbContext context)
    {
        _context = context;
    }

    public async Task<List<ApplianceDto>> GetAllAsync(
        long userId,
        CancellationToken cancellationToken = default)
    {
        var appliances = await _context.Appliances
            .AsNoTracking()
            .Where(a => a.UserId == userId)
            .OrderBy(a => a.Id)
            .ToListAsync(cancellationToken);

        return appliances.Adapt<List<ApplianceDto>>();
    }

    public async Task<ApplianceDto?> GetByIdAsync(
        long userId,
        long id,
        CancellationToken cancellationToken = default)
    {
        var appliance = await _context.Appliances
            .AsNoTracking()
            .FirstOrDefaultAsync(
                a => a.Id == id && a.UserId == userId,
                cancellationToken);

        return appliance?.Adapt<ApplianceDto>();
    }

    public async Task<ApplianceDto> CreateAsync(
        long userId,
        CreateApplianceDto request,
        CancellationToken cancellationToken = default)
    {
        var userExists = await _context.Users
            .AnyAsync(
                u => u.Id == userId,
                cancellationToken);

        if (!userExists)
            throw new KeyNotFoundException(
                "User does not exist.");

        ValidateOperatingWindow(
            request.EarliestStartLocal,
            request.LatestEndLocal,
            request.RuntimeMinutes);

        await ValidateSmartPlugAsync(
            userId,
            request.SmartPlugId,
            cancellationToken);

        var appliance = request.Adapt<Appliance>();

        appliance.UserId = userId;

        _context.Appliances.Add(appliance);

        await _context.SaveChangesAsync(cancellationToken);

        return appliance.Adapt<ApplianceDto>();
    }

    public async Task<ApplianceDto?> UpdateAsync(
        long userId,
        long id,
        UpdateApplianceDto request,
        CancellationToken cancellationToken = default)
    {
        var appliance = await _context.Appliances
            .FirstOrDefaultAsync(
                a => a.Id == id && a.UserId == userId,
                cancellationToken);

        if (appliance == null)
            return null;

        ValidateOperatingWindow(
            request.EarliestStartLocal,
            request.LatestEndLocal,
            request.RuntimeMinutes);

        await ValidateSmartPlugAsync(
            userId,
            request.SmartPlugId,
            cancellationToken);

        request.Adapt(appliance);

        await _context.SaveChangesAsync(cancellationToken);

        return appliance.Adapt<ApplianceDto>();
    }

    public async Task<bool> DeleteAsync(
        long userId,
        long id,
        CancellationToken cancellationToken = default)
    {
        var appliance = await _context.Appliances
            .FirstOrDefaultAsync(
                a => a.Id == id && a.UserId == userId,
                cancellationToken);

        if (appliance == null)
            return false;

        var hasScheduledRuns = await _context.ScheduledRuns
            .AnyAsync(
                r => r.ApplianceId == id,
                cancellationToken);

        if (hasScheduledRuns)
            throw new InvalidOperationException(
                "Appliance has scheduled run history. Disable it instead.");

        _context.Appliances.Remove(appliance);

        await _context.SaveChangesAsync(cancellationToken);

        return true;
    }

    private async Task ValidateSmartPlugAsync(
        long userId,
        long? smartPlugId,
        CancellationToken cancellationToken)
    {
        if (!smartPlugId.HasValue)
            return;

        var plugExists = await _context.SmartPlugs
            .AnyAsync(
                p => p.Id == smartPlugId.Value &&
                     p.UserId == userId,
                cancellationToken);

        if (!plugExists)
            throw new ArgumentException(
                "The selected smart plug is unavailable.");
    }

    private static void ValidateOperatingWindow(
        TimeOnly earliestStart,
        TimeOnly latestEnd,
        int runtimeMinutes)
    {
        if (runtimeMinutes <= 0)
            throw new ArgumentException(
                "Runtime must be greater than zero.");

        var availableDuration =
            latestEnd.ToTimeSpan() -
            earliestStart.ToTimeSpan();

        if (availableDuration <= TimeSpan.Zero)
        {
            availableDuration += TimeSpan.FromDays(1);
        }

        if (TimeSpan.FromMinutes(runtimeMinutes) >
            availableDuration)
        {
            throw new ArgumentException(
                "Appliance runtime exceeds the available operating window.");
        }
    }
}