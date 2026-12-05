namespace Web.Services;

internal enum AchievementMetric
{
    CompletedRuns,
    EstimatedSavingsEur,
    EstimatedEnergyKwh
}

internal sealed record AchievementRule(
    string Code,
    string Name,
    string Description,
    AchievementMetric Metric,
    decimal RequiredValue,
    string Unit);

internal static class AchievementCatalog
{
    public static IReadOnlyList<AchievementRule> Rules { get; } =
        Array.AsReadOnly(new[]
        {
            new AchievementRule(
                "FIRST_SPARK",
                "First Spark",
                "Complete your first scheduled run.",
                AchievementMetric.CompletedRuns,
                1m,
                "runs"),

            new AchievementRule(
                "SMART_SCHEDULER",
                "Smart Scheduler",
                "Complete 10 scheduled runs.",
                AchievementMetric.CompletedRuns,
                10m,
                "runs"),

            new AchievementRule(
                "AUTOMATION_MASTER",
                "Automation Master",
                "Complete 100 scheduled runs.",
                AchievementMetric.CompletedRuns,
                100m,
                "runs"),

            new AchievementRule(
                "FIRST_SAVINGS",
                "First Savings",
                "Reach 1 EUR in estimated savings.",
                AchievementMetric.EstimatedSavingsEur,
                1m,
                "EUR"),

            new AchievementRule(
                "BUDGET_OPTIMIZER",
                "Budget Optimizer",
                "Reach 10 EUR in estimated savings.",
                AchievementMetric.EstimatedSavingsEur,
                10m,
                "EUR"),

            new AchievementRule(
                "ENERGY_STRATEGIST",
                "Energy Strategist",
                "Reach 50 EUR in estimated savings.",
                AchievementMetric.EstimatedSavingsEur,
                50m,
                "EUR"),

            new AchievementRule(
                "POWER_PLANNER",
                "Power Planner",
                "Reach 100 kWh of estimated completed consumption.",
                AchievementMetric.EstimatedEnergyKwh,
                100m,
                "kWh")
        });
}