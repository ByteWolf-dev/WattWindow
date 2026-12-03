using Domain.model;

namespace Core;

public class CheapestWindowCalculator
{
    public WindowRecommendation? Calculate(
        IEnumerable<PriceSlot> prices,
        int runtimeMinutes,
        int powerWatts,
        DateTime earliestStartUtc,
        DateTime latestEndUtc)
    {
        if (runtimeMinutes <= 0)
            throw new ArgumentOutOfRangeException(
                nameof(runtimeMinutes));

        if (powerWatts <= 0)
            throw new ArgumentOutOfRangeException(
                nameof(powerWatts));

        var runtime = TimeSpan.FromMinutes(runtimeMinutes);

        if (latestEndUtc - earliestStartUtc < runtime)
            return null;

        var slots = prices
            .Where(p => p.Market == "AT")
            .Where(p => p.EndUtc > earliestStartUtc &&
                        p.StartUtc < latestEndUtc)
            .OrderBy(p => p.StartUtc)
            .ToList();

        for (int i = 0; i < slots.Count; i++)
        {
            if (slots[i].EndUtc <= slots[i].StartUtc)
                throw new InvalidOperationException(
                    "Invalid price interval.");

            if (i > 0 &&
                slots[i].StartUtc < slots[i - 1].EndUtc)
                throw new InvalidOperationException(
                    "Overlapping price intervals.");
        }

        var latestStartUtc = latestEndUtc - runtime;

        var candidates = new HashSet<DateTime>
        {
            earliestStartUtc,
            latestStartUtc
        };

        foreach (var slot in slots)
        {
            candidates.Add(slot.StartUtc);
            candidates.Add(slot.EndUtc);
            candidates.Add(slot.StartUtc - runtime);
            candidates.Add(slot.EndUtc - runtime);
        }

        WindowRecommendation? best = null;

        foreach (var start in candidates
                     .Where(t => t >= earliestStartUtc &&
                                 t <= latestStartUtc)
                     .OrderBy(t => t))
        {
            var end = start + runtime;

            var cost = CalculateCost(
                slots,
                start,
                end,
                powerWatts);

            if (cost == null)
                continue;

            if (best == null ||
                cost.Value < best.EstimatedCostEur)
            {
                best = new WindowRecommendation
                {
                    StartUtc = start,
                    EndUtc = end,
                    EstimatedCostEur = cost.Value,
                    EnergyKWh =
                        powerWatts / 1000m *
                        runtimeMinutes / 60m
                };
            }
        }

        return best;
    }

    private static decimal? CalculateCost(
        List<PriceSlot> prices,
        DateTime start,
        DateTime end,
        int powerWatts)
    {
        decimal totalCost = 0;

        var cursor = start;

        foreach (var price in prices)
        {
            if (price.EndUtc <= cursor)
                continue;

            if (price.StartUtc > cursor)
                return null;

            var segmentEnd = price.EndUtc < end
                ? price.EndUtc
                : end;

            var duration = segmentEnd - cursor;

            decimal hours =
                (decimal)duration.Ticks /
                TimeSpan.TicksPerHour;

            decimal energyKWh =
                powerWatts / 1000m * hours;

            totalCost +=
                energyKWh *
                (price.PriceEurPerMWh / 1000m);

            cursor = segmentEnd;

            if (cursor == end)
                return totalCost;
        }

        return null;
    }
}