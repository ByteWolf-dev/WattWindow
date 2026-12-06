using Domain;
using Domain.enums;
using Domain.model;
using Domain.model.enums;
using TestProject.Helpers;
using Web.MQTT;
using Web.Services;

namespace TestProject.Services;

public class SimulatorCommandGuardTests : IDisposable
{
    private readonly WattWindowDbContext _context = TestDb.Create();
    private readonly SimulatorCommandGuard _guard;

    private readonly SmartPlug _plug;
    private readonly Appliance _appliance;
    private readonly ScheduledRun _run;
    private readonly SwitchCommand _on;
    private readonly SwitchCommand _off;

    public SimulatorCommandGuardTests()
    {
        var user = new User { Username = "anna" };

        _context.Users.Add(user);
        _context.SaveChanges();

        _plug = new SmartPlug
        {
            UserId = user.Id,
            Name = "Plug",
            CommandTopic = "wattwindow/plugs/1/set",
            StateTopic = "wattwindow/plugs/1/state"
        };

        _context.SmartPlugs.Add(_plug);
        _context.SaveChanges();

        _appliance = new Appliance
        {
            UserId = user.Id,
            SmartPlugId = _plug.Id,
            Name = "Dishwasher",
            RuntimeMinutes = 60,
            PowerWatts = 1000
        };

        _context.Appliances.Add(_appliance);
        _context.SaveChanges();

        var now = DateTime.UtcNow;

        _run = new ScheduledRun
        {
            ApplianceId = _appliance.Id,
            SmartPlugId = _plug.Id,
            StartUtc = now.AddMinutes(-5),
            EndUtc = now.AddMinutes(55),
            Status = ScheduledRunStatus.Scheduled,
            RuntimeMinutes = 60,
            PowerWatts = 1000
        };

        _on = new SwitchCommand
        {
            Action = SwitchAction.On,
            DueAtUtc = _run.StartUtc,
            Status = SwitchCommandStatus.Published,
            AttemptCount = 1,
            LastAttemptAtUtc = now.AddMinutes(-1)
        };

        _off = new SwitchCommand
        {
            Action = SwitchAction.Off,
            DueAtUtc = _run.EndUtc,
            Status = SwitchCommandStatus.Pending
        };

        _run.SwitchCommands.Add(_on);
        _run.SwitchCommands.Add(_off);

        _context.ScheduledRuns.Add(_run);
        _context.SaveChanges();

        _guard = new SimulatorCommandGuard(_context);
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private MqttSwitchRequest OnRequest()
    {
        return new MqttSwitchRequest(
            _on.Id,
            _on.AttemptCount,
            "ON",
            _run.EndUtc);
    }

    private Task<string?> ValidateAsync(MqttSwitchRequest request)
    {
        return _guard.ValidateScheduledAsync(
            _plug.Id,
            _plug.UserId,
            request);
    }

    [Fact]
    public async Task ValidateScheduledAsync_WithValidOnCommand_ReturnsNull()
    {
        Assert.Null(await ValidateAsync(OnRequest()));
    }

    [Fact]
    public async Task ValidateScheduledAsync_WithUnknownCommand_ReturnsError()
    {
        var result = await ValidateAsync(
            OnRequest() with { CommandId = 9999 });

        Assert.Equal("Unknown scheduled command.", result);
    }

    [Fact]
    public async Task ValidateScheduledAsync_ForOtherPlug_ReturnsError()
    {
        var result = await _guard.ValidateScheduledAsync(
            _plug.Id + 1,
            _plug.UserId,
            OnRequest());

        Assert.Equal("Command does not belong to this plug.", result);
    }

    [Fact]
    public async Task ValidateScheduledAsync_ForOtherUser_ReturnsError()
    {
        var result = await _guard.ValidateScheduledAsync(
            _plug.Id,
            _plug.UserId + 1,
            OnRequest());

        Assert.Equal("Command does not belong to this plug.", result);
    }

    [Theory]
    [InlineData(ScheduledRunStatus.Cancelled)]
    [InlineData(ScheduledRunStatus.Completed)]
    [InlineData(ScheduledRunStatus.Failed)]
    public async Task ValidateScheduledAsync_WithInactiveRun_ReturnsError(
        ScheduledRunStatus status)
    {
        _run.Status = status;
        await _context.SaveChangesAsync();

        var result = await ValidateAsync(OnRequest());

        Assert.Equal("Scheduled run is no longer active.", result);
    }

    [Fact]
    public async Task ValidateScheduledAsync_WithStaleAttempt_ReturnsError()
    {
        var result = await ValidateAsync(
            OnRequest() with { AttemptNumber = 2 });

        Assert.Equal("Command is stale or has not been claimed.", result);
    }

    [Fact]
    public async Task ValidateScheduledAsync_WithUnclaimedCommand_ReturnsError()
    {
        _on.Status = SwitchCommandStatus.Pending;
        await _context.SaveChangesAsync();

        var result = await ValidateAsync(OnRequest());

        Assert.Equal("Command is stale or has not been claimed.", result);
    }

    [Fact]
    public async Task ValidateScheduledAsync_BeforeDueTime_ReturnsError()
    {
        _on.DueAtUtc = DateTime.UtcNow.AddMinutes(10);
        await _context.SaveChangesAsync();

        var result = await ValidateAsync(OnRequest());

        Assert.Equal("Command is not due yet.", result);
    }

    [Fact]
    public async Task ValidateScheduledAsync_WithWrongAction_ReturnsError()
    {
        var result = await ValidateAsync(
            OnRequest() with { Action = "OFF" });

        Assert.Equal(
            "Requested action does not match the stored command.",
            result);
    }

    [Fact]
    public async Task ValidateScheduledAsync_OnAfterOffAttempt_ReturnsError()
    {
        _off.AttemptCount = 1;
        await _context.SaveChangesAsync();

        var result = await ValidateAsync(OnRequest());

        Assert.Equal("The activation phase has ended.", result);
    }

    [Fact]
    public async Task ValidateScheduledAsync_OnForDisabledAppliance_ReturnsError()
    {
        _appliance.IsEnabled = false;
        await _context.SaveChangesAsync();

        var result = await ValidateAsync(OnRequest());

        Assert.Equal(
            "Appliance configuration no longer permits activation.",
            result);
    }

    [Fact]
    public async Task ValidateScheduledAsync_OnWithWrongExpiry_ReturnsError()
    {
        var result = await ValidateAsync(
            OnRequest() with { ExpiresAtUtc = _run.EndUtc.AddMinutes(30) });

        Assert.Equal(
            "ON expiration does not match the scheduled run.",
            result);
    }

    [Fact]
    public async Task ValidateScheduledAsync_OffWithoutActivation_ReturnsError()
    {
        var now = DateTime.UtcNow;

        _on.Status = SwitchCommandStatus.Failed;
        _on.AttemptCount = 0;

        _off.Status = SwitchCommandStatus.Published;
        _off.AttemptCount = 1;
        _off.DueAtUtc = now.AddMinutes(-1);
        _off.LastAttemptAtUtc = now;

        await _context.SaveChangesAsync();

        var result = await ValidateAsync(
            new MqttSwitchRequest(_off.Id, 1, "OFF", null));

        Assert.Equal("Activation was never attempted.", result);
    }

    [Fact]
    public async Task ValidateScheduledAsync_WithValidOffCommand_ReturnsNull()
    {
        var now = DateTime.UtcNow;

        _off.Status = SwitchCommandStatus.Published;
        _off.AttemptCount = 1;
        _off.DueAtUtc = now.AddMinutes(-1);
        _off.LastAttemptAtUtc = now;

        await _context.SaveChangesAsync();

        var result = await ValidateAsync(
            new MqttSwitchRequest(_off.Id, 1, "OFF", null));

        Assert.Null(result);
    }

    [Fact]
    public async Task HasActiveRunAsync_ReflectsRunStatus()
    {
        Assert.True(await _guard.HasActiveRunAsync(_plug.Id));

        _run.Status = ScheduledRunStatus.Completed;
        await _context.SaveChangesAsync();

        Assert.False(await _guard.HasActiveRunAsync(_plug.Id));
    }
}
