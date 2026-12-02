namespace Web.Dtos;

public class RecommendationResponseDto
{
    public DateTime StartUtc { get; set; }
    public DateTime EndUtc { get; set; }
    public decimal EstimatedCostEur { get; set; }
    public decimal EnergyKWh { get; set; }
    public double RuntimeMinutes { get; set; }
}