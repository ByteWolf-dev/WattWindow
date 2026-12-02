using Domain;
using Domain.model;
using Mapster;
using Microsoft.EntityFrameworkCore;
using Web.ExternalApis.Awattar;

namespace Web.Services;

public class PriceImportService
{
    private readonly IAwattarClient _awattarClient;
    private readonly WattWindowDbContext _context;

    public PriceImportService(
        IAwattarClient awattarClient,
        WattWindowDbContext context)
    {
        _awattarClient = awattarClient;
        _context = context;
    }

    public async Task ImportPricesAsync(
        CancellationToken cancellationToken = default)
    {
        var prices = await _awattarClient
            .GetPricesAsync(cancellationToken);

        if (prices.Any(p =>
            !string.Equals(p.Unit, "Eur/MWh",
                StringComparison.OrdinalIgnoreCase) ||
            p.EndTimestamp <= p.StartTimestamp))
        {
            throw new InvalidOperationException(
                "Invalid electricity price data.");
        }

        var priceSlots = prices.Adapt<List<PriceSlot>>();

        var timestamps = priceSlots
            .Select(p => p.StartUtc)
            .ToList();

        var existingPrices = await _context.PriceSlots
            .Where(p => p.Market == "AT" &&
                        timestamps.Contains(p.StartUtc))
            .ToDictionaryAsync(
                p => p.StartUtc,
                cancellationToken);

        foreach (var priceSlot in priceSlots)
        {
            if (existingPrices.TryGetValue(
                priceSlot.StartUtc, out var existing))
            {
                existing.PriceEurPerMWh =
                    priceSlot.PriceEurPerMWh;

                existing.EndUtc = priceSlot.EndUtc;
                existing.FetchedAtUtc = priceSlot.FetchedAtUtc;
            }
            else
            {
                _context.PriceSlots.Add(priceSlot);

                existingPrices.Add(
                    priceSlot.StartUtc, priceSlot);
            }
        }

        await _context.SaveChangesAsync(cancellationToken);
    }
}