using Domain;
using Domain.model;
using TestProject.Helpers;
using Web.Services;

namespace TestProject.Services;

public class PriceImportServiceTests : IDisposable
{
    private readonly WattWindowDbContext _context = TestDb.Create();
    private readonly FakeAwattarClient _client = new();
    private readonly PriceImportService _service;

    private static readonly DateTime Start =
        new(2026, 12, 2, 0, 0, 0, DateTimeKind.Utc);

    public PriceImportServiceTests()
    {
        _service = new PriceImportService(_client, _context);
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    [Fact]
    public async Task ImportPricesAsync_StoresAllSlots()
    {
        _client.Prices =
        [
            FakeAwattarClient.Price(Start, Start.AddHours(1), 80m),
            FakeAwattarClient.Price(Start.AddHours(1), Start.AddHours(2), 95.5m)
        ];

        await _service.ImportPricesAsync();

        var slots = _context.PriceSlots
            .OrderBy(p => p.StartUtc)
            .ToList();

        Assert.Equal(2, slots.Count);
        Assert.Equal(Start, slots[0].StartUtc);
        Assert.Equal(80m, slots[0].PriceEurPerMWh);
        Assert.Equal(95.5m, slots[1].PriceEurPerMWh);
        Assert.All(slots, s => Assert.Equal("AT", s.Market));
    }

    [Fact]
    public async Task ImportPricesAsync_UpdatesExistingSlotInsteadOfDuplicating()
    {
        _context.PriceSlots.Add(new PriceSlot
        {
            Market = "AT",
            StartUtc = Start,
            EndUtc = Start.AddHours(1),
            PriceEurPerMWh = 10m,
            FetchedAtUtc = Start.AddDays(-1)
        });

        await _context.SaveChangesAsync();

        _client.Prices =
        [
            FakeAwattarClient.Price(Start, Start.AddHours(1), 42m)
        ];

        await _service.ImportPricesAsync();

        var slot = Assert.Single(_context.PriceSlots);
        Assert.Equal(42m, slot.PriceEurPerMWh);
        Assert.True(slot.FetchedAtUtc > Start.AddDays(-1));
    }

    [Fact]
    public async Task ImportPricesAsync_WithDuplicateSlotsInResponse_KeepsOne()
    {
        _client.Prices =
        [
            FakeAwattarClient.Price(Start, Start.AddHours(1), 50m),
            FakeAwattarClient.Price(Start, Start.AddHours(1), 60m)
        ];

        await _service.ImportPricesAsync();

        var slot = Assert.Single(_context.PriceSlots);
        Assert.Equal(60m, slot.PriceEurPerMWh);
    }

    [Fact]
    public async Task ImportPricesAsync_WithWrongUnit_Throws()
    {
        _client.Prices =
        [
            FakeAwattarClient.Price(Start, Start.AddHours(1), 50m, "Eur/kWh")
        ];

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _service.ImportPricesAsync());

        Assert.Empty(_context.PriceSlots);
    }

    [Fact]
    public async Task ImportPricesAsync_WithInvalidInterval_Throws()
    {
        _client.Prices =
        [
            FakeAwattarClient.Price(Start, Start.AddHours(1), 50m),
            FakeAwattarClient.Price(Start.AddHours(2), Start.AddHours(2), 50m)
        ];

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _service.ImportPricesAsync());

        Assert.Empty(_context.PriceSlots);
    }

    [Fact]
    public async Task ImportPricesAsync_AcceptsUnitCaseInsensitive()
    {
        _client.Prices =
        [
            FakeAwattarClient.Price(Start, Start.AddHours(1), 50m, "EUR/MWH")
        ];

        await _service.ImportPricesAsync();

        Assert.Single(_context.PriceSlots);
    }
}
