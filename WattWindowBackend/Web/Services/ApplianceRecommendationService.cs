using Core;
using Domain;
using Mapster;
using Microsoft.EntityFrameworkCore;
using Web.Dtos;
using Web.ExternalApis.Awattar.Dtos;

namespace Web.Services;

public class ApplianceRecommendationService
{
    private readonly WattWindowDbContext _context;
    private readonly CheapestWindowCalculator _calculator;

    private static readonly TimeZoneInfo AustriaTimeZone =
        TimeZoneInfo.FindSystemTimeZoneById("Europe/Vienna");

    public ApplianceRecommendationService(
        WattWindowDbContext context,
        CheapestWindowCalculator calculator)
    {
        _context = context;
        _calculator = calculator;
    }

    public async Task<RecommendationResponseDto?> RecommendAsync(
        ApplianceDto appliance,
        DateOnly date,
        CancellationToken cancellationToken = default)
    {
        var nowUtc = DateTime.UtcNow;

        var todayLocal = DateOnly.FromDateTime(
            TimeZoneInfo.ConvertTimeFromUtc(
                nowUtc,
                AustriaTimeZone));

        if (date < todayLocal || date > todayLocal.AddDays(7))
        {
            throw new ArgumentException(
                "Date must be within the next seven days.");
        }

        var startLocal = date.ToDateTime(
            appliance.EarliestStartLocal);

        var endDate = date;

        if (appliance.LatestEndLocal <=
            appliance.EarliestStartLocal)
        {
            endDate = endDate.AddDays(1);
        }

        var endLocal = endDate.ToDateTime(
            appliance.LatestEndLocal);

        var startUtc = ConvertToUtc(startLocal);
        var endUtc = ConvertToUtc(endLocal);

        if (startUtc < nowUtc)
        {
            startUtc = nowUtc;
        }

        if (endUtc - startUtc <
            TimeSpan.FromMinutes(appliance.RuntimeMinutes))
        {
            return null;
        }

        var prices = await _context.PriceSlots
            .AsNoTracking()
            .Where(p =>
                p.Market == "AT" &&
                p.StartUtc < endUtc &&
                p.EndUtc > startUtc)
            .OrderBy(p => p.StartUtc)
            .ToListAsync(cancellationToken);

        var recommendation = _calculator.Calculate(
            prices,
            appliance.RuntimeMinutes,
            appliance.PowerWatts,
            startUtc,
            endUtc);

        return recommendation?
            .Adapt<RecommendationResponseDto>();
    }

    private static DateTime ConvertToUtc(
        DateTime localDateTime)
    {
        if (AustriaTimeZone.IsInvalidTime(localDateTime))
        {
            throw new ArgumentException(
                "The selected local time does not exist due " +
                "to a daylight-saving transition.");
        }

        if (AustriaTimeZone.IsAmbiguousTime(localDateTime))
        {
            throw new ArgumentException(
                "The selected local time is ambiguous due " +
                "to a daylight-saving transition.");
        }

        return TimeZoneInfo.ConvertTimeToUtc(
            localDateTime,
            AustriaTimeZone);
    }
}