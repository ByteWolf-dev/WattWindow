namespace Domain.model;

public class PriceSlot
{
    public long Id { get; set; }
    public string Market { get; set; } = "AT";

    public DateTime StartUtc { get; set; }
    public DateTime EndUtc { get; set; }

    public decimal PriceEurPerMWh { get; set; }
    public DateTime FetchedAtUtc { get; set; }
}