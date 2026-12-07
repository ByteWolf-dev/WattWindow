using Domain;
using Domain.enums;
using Domain.model.enums;
using Microsoft.EntityFrameworkCore;
using Web.MQTT;

namespace Web.Services;

public class SwitchCommandAcknowledgementService
{
    private readonly WattWindowDbContext _context;

    private readonly ILogger<SwitchCommandAcknowledgementService>
        _logger;

    private static readonly TimeSpan RetryDelay =
        TimeSpan.FromSeconds(15);

    // Savings are estimated for the planned window; a run that started or
    // stopped later than this did not run as planned and is not counted.
    private static readonly TimeSpan ExecutionTolerance =
        TimeSpan.FromMinutes(5);

    public SwitchCommandAcknowledgementService(
        WattWindowDbContext context,
        ILogger<SwitchCommandAcknowledgementService> logger)
    {
        _context = context;
        _logger = logger;
    }

    public async Task HandleAsync(
        string topic,
        MqttSwitchAcknowledgement acknowledgement,
        CancellationToken cancellationToken = default)
    {
        if (acknowledgement.CommandId <= 0 ||
            acknowledgement.AttemptNumber <= 0)
        {
            return;
        }

        await SerializableTransaction.RunAsync(
            _context,
            async () =>
            {
                await HandleInTransactionAsync(
                    topic, acknowledgement, cancellationToken);

                return true;
            },
            cancellationToken);
    }

    private async Task HandleInTransactionAsync(
        string topic,
        MqttSwitchAcknowledgement acknowledgement,
        CancellationToken cancellationToken)
    {
        var command = await _context.SwitchCommands
            .Include(c => c.ScheduledRun)
                .ThenInclude(r => r.SmartPlug)
            .Include(c => c.ScheduledRun)
                .ThenInclude(r => r.SwitchCommands)
            .FirstOrDefaultAsync(
                c => c.Id == acknowledgement.CommandId,
                cancellationToken);

        if (command == null)
        {
            _logger.LogWarning(
                "Acknowledgement for unknown command {CommandId}.",
                acknowledgement.CommandId);

            return;
        }

        var run = command.ScheduledRun;
        var plug = run.SmartPlug;

        if (plug == null ||
            !plug.IsSimulated ||
            !plug.CommandTopic.EndsWith(
                "/set",
                StringComparison.Ordinal))
        {
            return;
        }

        var expectedTopic =
            plug.CommandTopic[..^4] + "/ack";

        if (!string.Equals(
                topic,
                expectedTopic,
                StringComparison.Ordinal))
        {
            _logger.LogWarning(
                "Unexpected acknowledgement topic: {Topic}",
                MqttCommandProtocol.ForLog(topic));

            return;
        }

        if (command.AttemptCount !=
            acknowledgement.AttemptNumber)
        {
            _logger.LogWarning(
                "Stale acknowledgement for command {CommandId}.",
                command.Id);

            return;
        }

        var expectedAction =
            command.Action == SwitchAction.On
                ? "ON"
                : "OFF";

        if (acknowledgement.Action != expectedAction)
        {
            _logger.LogWarning(
                "Acknowledgement action mismatch for {CommandId}.",
                command.Id);

            return;
        }

        if (command.Status != SwitchCommandStatus.Published &&
            command.Status != SwitchCommandStatus.RetryPending)
        {
            return;
        }

        if (run.Status != ScheduledRunStatus.Scheduled &&
            run.Status != ScheduledRunStatus.Running)
        {
            return;
        }

        var now = DateTime.UtcNow;
        
        if (!command.LastAttemptAtUtc.HasValue ||
            command.DueAtUtc > now)
        {
            _logger.LogWarning(
                "Premature acknowledgement for command {CommandId}.",
                command.Id);

            return;
        }

        if (command.Action == SwitchAction.On)
        {
            var offCommand = run.SwitchCommands
                .Single(c => c.Action == SwitchAction.Off);

            if (now >= run.EndUtc ||
                offCommand.AttemptCount > 0)
            {
                _logger.LogWarning(
                    "Late ON acknowledgement ignored for {CommandId}.",
                    command.Id);

                return;
            }
        }

        var expectedState =
            command.Action == SwitchAction.On;

        if (!acknowledgement.Success ||
            acknowledgement.IsOn != expectedState)
        {
            command.Status =
                SwitchCommandStatus.RetryPending;

            command.NextAttemptAtUtc =
                now.Add(RetryDelay);

            command.LastError =
                acknowledgement.Error ??
                "Device state does not match the requested action.";

            await _context.SaveChangesAsync(
                cancellationToken);

            _logger.LogWarning(
                "Device rejected command {CommandId}: {Error}",
                command.Id,
                command.LastError);

            return;
        }

        command.Status =
            SwitchCommandStatus.Acknowledged;

        command.AcknowledgedAtUtc = now;
        command.NextAttemptAtUtc = null;
        command.LastError = null;

        if (command.Action == SwitchAction.On)
        {
            run.Status = ScheduledRunStatus.Running;

            run.ActualStartUtc ??= now;
        }
        else
        {
            var onCommand = run.SwitchCommands
                .Single(c => c.Action == SwitchAction.On);

            run.ActualEndUtc = now;

            if (onCommand.Status ==
                    SwitchCommandStatus.Acknowledged &&
                run.ActualStartUtc.HasValue)
            {
                var onPlan =
                    run.ActualStartUtc <=
                        run.StartUtc + ExecutionTolerance &&
                    now <= run.EndUtc + ExecutionTolerance;

                run.Status = onPlan
                    ? ScheduledRunStatus.Completed
                    : ScheduledRunStatus.Failed;

                if (!onPlan)
                {
                    command.LastError =
                        "Run deviated from its planned window; " +
                        "savings are not counted.";
                }
            }
            else
            {
                onCommand.Status =
                    SwitchCommandStatus.Failed;

                onCommand.NextAttemptAtUtc = null;

                onCommand.LastError ??=
                    "Activation was never confirmed.";

                run.Status =
                    ScheduledRunStatus.Failed;
            }
        }

        await _context.SaveChangesAsync(
            cancellationToken);

        _logger.LogInformation(
            "Command {CommandId} acknowledged. " +
            "Scheduled run {RunId} is now {Status}.",
            command.Id,
            run.Id,
            run.Status);
    }
}