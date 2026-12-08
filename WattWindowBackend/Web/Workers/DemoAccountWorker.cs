using Domain;
using Domain.enums;
using Domain.model;
using Domain.model.enums;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Web.Services;

namespace Web.Workers;

/// <summary>
/// Public demo (<c>Demo:Enabled</c>): keeps a shared "demo" account with five simulated plugs,
/// four appliances, about three months of past runs and a few planned runs, and puts it back to that state every
/// <c>Demo:ResetHours</c> (default 24), so visitors can change anything without breaking it for the next one.
/// The past runs are invented sample data with winter-like Austrian spot prices, not real aWATTar prices.
/// </summary>
public class DemoAccountWorker : BackgroundService
{
    public const string Username = "demo";

    // shortcut: fixed device numbers; if another account registers one first, the reset logs an error.
    // Upgrade to numbers reserved by the API if the demo ever shares a server with real users.
    private static readonly (string Name, int Device)[] Plugs =
    [
        ("Kitchen plug", 900_001),
        ("Bathroom plug", 900_002),
        ("Garage plug", 900_003),
        ("Utility room plug", 900_004),
        ("Hallway plug", 900_005)
    ];

    /// <summary>Appliances that get an upcoming run after each reset, in this order.</summary>
    private static readonly string[] PlannedAppliances = ["Dishwasher", "EV charger", "Washing machine"];

    private static readonly TimeZoneInfo Vienna =
        TimeZoneInfo.FindSystemTimeZoneById("Europe/Vienna");

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<DemoAccountWorker> _logger;
    private readonly string _password;
    private readonly TimeSpan _resetEvery;

    public DemoAccountWorker(
        IServiceScopeFactory scopeFactory,
        ILogger<DemoAccountWorker> logger,
        IConfiguration configuration)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        _password = configuration["Demo:Password"]
            ?? throw new InvalidOperationException("Demo:Password not configured.");
        _resetEvery = TimeSpan.FromHours(configuration.GetValue("Demo:ResetHours", 24.0));
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(_resetEvery);

        do
        {
            try
            {
                await using var scope = _scopeFactory.CreateAsyncScope();

                await ResetAsync(
                    scope.ServiceProvider.GetRequiredService<WattWindowDbContext>(),
                    scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>(),
                    _password,
                    DateTime.UtcNow,
                    stoppingToken);

                _logger.LogInformation("Demo account reset.");

                // Tomorrow's prices appear in the afternoon: keep trying for two hours.
                for (var attempt = 0; attempt < 12; attempt++)
                {
                    await using var planScope = _scopeFactory.CreateAsyncScope();

                    var planned = await PlanUpcomingRunsAsync(
                        planScope.ServiceProvider.GetRequiredService<WattWindowDbContext>(),
                        planScope.ServiceProvider.GetRequiredService<ScheduledRunService>(),
                        stoppingToken);

                    if (planned == PlannedAppliances.Length)
                        break;

                    await Task.Delay(TimeSpan.FromMinutes(10), stoppingToken);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Demo account reset failed.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>Deletes everything of the demo account and creates the sample data again.</summary>
    public static async Task ResetAsync(
        WattWindowDbContext context,
        IPasswordHasher<User> hasher,
        string password,
        DateTime nowUtc,
        CancellationToken cancellationToken = default)
    {
        await using var transaction =
            await context.Database.BeginTransactionAsync(cancellationToken);

        var user = await context.Users
            .FirstOrDefaultAsync(u => u.Username == Username, cancellationToken);

        if (user == null)
        {
            user = new User { Username = Username };
            context.Users.Add(user);
        }
        else
        {
            var id = user.Id;

            await context.SwitchCommands
                .Where(c => c.ScheduledRun.Appliance.UserId == id)
                .ExecuteDeleteAsync(cancellationToken);
            await context.ScheduledRuns
                .Where(r => r.Appliance.UserId == id)
                .ExecuteDeleteAsync(cancellationToken);
            await context.Appliances
                .Where(a => a.UserId == id)
                .ExecuteDeleteAsync(cancellationToken);
            await context.SmartPlugs
                .Where(p => p.UserId == id)
                .ExecuteDeleteAsync(cancellationToken);
            await context.UserAchievements
                .Where(a => a.UserId == id)
                .ExecuteDeleteAsync(cancellationToken);
        }

        user.PasswordHash = hasher.HashPassword(user, password);

        var plugs = Plugs
            .Select(p => new SmartPlug
            {
                User = user,
                Name = p.Name,
                CommandTopic = $"wattwindow/plugs/{p.Device}/set",
                StateTopic = $"wattwindow/plugs/{p.Device}/state",
                IsSimulated = true,
                IsOn = false,
                LastStateUpdateUtc = nowUtc
            })
            .ToArray();

        var dishwasher = Appliance(user, plugs[0], "Dishwasher", 150, 1800, "20:00", "07:00", "19:00");
        var washer = Appliance(user, plugs[1], "Washing machine", 120, 2000, "00:00", "00:00", "18:00");
        var charger = Appliance(user, plugs[2], "EV charger", 180, 7400, "22:00", "07:00", "18:00");
        var dryer = Appliance(user, plugs[3], "Tumble dryer", 90, 2500, "09:00", "21:00", "19:00");

        context.SmartPlugs.AddRange(plugs);
        context.Appliances.AddRange(dishwasher, washer, charger, dryer);

        // Same history after every reset, shifted to the current date.
        var random = new Random(2026);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(nowUtc, Vienna));

        for (var daysAgo = 90; daysAgo >= 1; daysAgo--)
        {
            var day = today.AddDays(-daysAgo);

            if (random.NextDouble() < 0.5 || daysAgo == 4)
                context.ScheduledRuns.Add(PastRun(dishwasher, day, 1 + random.Next(3), random,
                    daysAgo == 4 ? ScheduledRunStatus.Failed : ScheduledRunStatus.Completed));

            if (random.NextDouble() < 0.3 || daysAgo == 9)
                context.ScheduledRuns.Add(PastRun(washer, day, random.Next(2) == 0 ? 2 : 12, random,
                    daysAgo == 9 ? ScheduledRunStatus.Cancelled : ScheduledRunStatus.Completed));

            if (random.NextDouble() < 0.25)
                context.ScheduledRuns.Add(PastRun(charger, day, 1 + random.Next(2), random,
                    ScheduledRunStatus.Completed));

            if (random.NextDouble() < 0.2)
                context.ScheduledRuns.Add(PastRun(dryer, day, 13 + random.Next(2), random,
                    ScheduledRunStatus.Completed));
        }

        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>
    /// Plans the cheapest run today or tomorrow for each appliance in <see cref="PlannedAppliances"/>
    /// that has none yet; the scheduler then really switches the simulated plugs.
    /// Returns how many of them have an upcoming run.
    /// </summary>
    public static async Task<int> PlanUpcomingRunsAsync(
        WattWindowDbContext context,
        ScheduledRunService runs,
        CancellationToken cancellationToken = default)
    {
        var user = await context.Users.AsNoTracking()
            .SingleAsync(u => u.Username == Username, cancellationToken);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Vienna));
        var planned = 0;

        foreach (var name in PlannedAppliances)
        {
            var appliance = await context.Appliances.AsNoTracking()
                .SingleAsync(a => a.UserId == user.Id && a.Name == name, cancellationToken);

            if (await context.ScheduledRuns.AnyAsync(
                    r => r.ApplianceId == appliance.Id && r.StartUtc > DateTime.UtcNow &&
                         r.Status == ScheduledRunStatus.Scheduled, cancellationToken))
            {
                planned++;
                continue;
            }

            foreach (var day in new[] { today.AddDays(1), today })
            {
                try
                {
                    await runs.CreateAsync(user.Id, appliance.Id, day, cancellationToken);
                    planned++;
                    break;
                }
                catch (Exception ex) when (ex is BusinessRuleException or ArgumentException)
                {
                    // No prices for that day yet, or its window is already over.
                }
            }
        }

        return planned;
    }

    private static Appliance Appliance(
        User user, SmartPlug plug, string name, int minutes, int watts,
        string earliest, string latest, string baseline) =>
        new()
        {
            User = user,
            SmartPlug = plug,
            Name = name,
            RuntimeMinutes = minutes,
            PowerWatts = watts,
            EarliestStartLocal = TimeOnly.Parse(earliest),
            LatestEndLocal = TimeOnly.Parse(latest),
            BaselineStartLocal = TimeOnly.Parse(baseline)
        };

    private static ScheduledRun PastRun(
        Appliance appliance, DateOnly day, int startHour, Random random, ScheduledRunStatus status)
    {
        var start = Utc(day, new TimeOnly(startHour, 0));
        var end = start.AddMinutes(appliance.RuntimeMinutes);
        var kWh = appliance.PowerWatts / 1000m * appliance.RuntimeMinutes / 60m;

        // Cheap night or midday hours versus the evening peak when the appliance would usually run.
        var price = 0.14m + (decimal)random.NextDouble() * 0.08m;
        var baselinePrice = 0.26m + (decimal)random.NextDouble() * 0.12m;

        var run = new ScheduledRun
        {
            Appliance = appliance,
            SmartPlug = appliance.SmartPlug,
            StartUtc = start,
            EndUtc = end,
            Status = status,
            RuntimeMinutes = appliance.RuntimeMinutes,
            PowerWatts = appliance.PowerWatts,
            EstimatedCostEur = Math.Round(kWh * price, 6),
            BaselineCostEur = Math.Round(kWh * baselinePrice, 6),
            BaselineStartUtc = Utc(day, appliance.BaselineStartLocal),
            CreatedAtUtc = start.AddHours(-6)
        };

        if (status == ScheduledRunStatus.Completed)
        {
            run.ActualStartUtc = start;
            run.ActualEndUtc = end;
            run.SwitchCommands.Add(Command(SwitchAction.On, start, SwitchCommandStatus.Acknowledged));
            run.SwitchCommands.Add(Command(SwitchAction.Off, end, SwitchCommandStatus.Acknowledged));
        }
        else if (status == ScheduledRunStatus.Failed)
        {
            var on = Command(SwitchAction.On, start, SwitchCommandStatus.Failed);
            on.AttemptCount = 3;
            on.LastError = "The plug did not acknowledge the switch command.";
            run.SwitchCommands.Add(on);
        }

        return run;
    }

    private static SwitchCommand Command(SwitchAction action, DateTime dueUtc, SwitchCommandStatus status) =>
        new()
        {
            Action = action,
            DueAtUtc = dueUtc,
            Status = status,
            AttemptCount = 1,
            LastAttemptAtUtc = dueUtc,
            AcknowledgedAtUtc = status == SwitchCommandStatus.Acknowledged ? dueUtc.AddSeconds(1) : null
        };

    private static DateTime Utc(DateOnly day, TimeOnly time) =>
        TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(time), Vienna);
}
