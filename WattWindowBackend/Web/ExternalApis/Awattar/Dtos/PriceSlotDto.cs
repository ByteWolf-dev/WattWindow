namespace Web.ExternalApis.Awattar.Dtos;

public class PriceSlotDto
{
    public long Id { get; set; }
    public string Market { get; set; } = string.Empty;
    public DateTime StartUtc { get; set; }
    public DateTime EndUtc { get; set; }
    public decimal PriceEurPerMWh { get; set; }
    public decimal PriceEurPerKWh { get; set; }
    public DateTime FetchedAtUtc { get; set; }
}