namespace Web.Dtos;

public sealed record RunSavingsDto(
    long RunId,
    long ApplianceId,
    string ApplianceName,
    DateTime StartUtc,
    int RuntimeMinutes,
    int PowerWatts,
    decimal EstimatedEnergyKwh,
    decimal BaselineCostEur,
    decimal EstimatedCostEur,
    decimal EstimatedSavingsEur);

public sealed record SavingsDto(
    int Year,
    int Month,
    int CompletedRuns,
    decimal TotalEstimatedEnergyKwh,
    decimal TotalBaselineCostEur,
    decimal TotalEstimatedCostEur,
    decimal TotalEstimatedSavingsEur,
    IReadOnlyList<RunSavingsDto> Runs);