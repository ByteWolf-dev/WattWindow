namespace Web.Dtos;

public sealed record ApplianceStatisticsDto(
    long ApplianceId,
    string ApplianceName,
    int CompletedRuns,
    decimal EstimatedEnergyKwh,
    decimal BaselineCostEur,
    decimal EstimatedCostEur,
    decimal EstimatedSavingsEur);

public sealed record StatisticsDto(
    int Year,
    int Month,
    int TotalRuns,
    int CompletedRuns,
    int FailedRuns,
    int CancelledRuns,
    int PendingRuns,
    int ScheduledRuns,
    int RunningRuns,
    decimal EstimatedEnergyKwh,
    decimal BaselineCostEur,
    decimal EstimatedCostEur,
    decimal EstimatedSavingsEur,
    IReadOnlyList<ApplianceStatisticsDto> Appliances);