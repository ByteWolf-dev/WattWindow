using Core;
using Domain;
using Microsoft.EntityFrameworkCore;

namespace Web.Services;

public class RecommendationService
{
    private readonly WattWindowDbContext _context;
    private readonly CheapestWindowCalculator _calculator;

    public RecommendationService(
        WattWindowDbContext context,
        CheapestWindowCalculator calculator)
    {
        _context = context;
        _calculator = calculator;
    }

    public async Task<WindowRecommendation?> GetRecommendationAsync(
        int runtimeMinutes,
        int powerWatts,
        DateTime earliestStartUtc,
        DateTime latestEndUtc,
        CancellationToken cancellationToken = default)
    {
        var prices = await _context.PriceSlots
            .AsNoTracking()
            .Where(p => p.Market == "AT")
            .Where(p => p.StartUtc < latestEndUtc &&
                        p.EndUtc > earliestStartUtc)
            .OrderBy(p => p.StartUtc)
            .ToListAsync(cancellationToken);

        return _calculator.Calculate(
            prices,
            runtimeMinutes,
            powerWatts,
            earliestStartUtc,
            latestEndUtc);
    }
}