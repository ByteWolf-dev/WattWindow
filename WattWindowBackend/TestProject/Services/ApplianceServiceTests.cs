using Domain;
using Domain.model;
using TestProject.Helpers;
using Web.Dtos;
using Web.Services;

namespace TestProject.Services;

public class ApplianceServiceTests : IDisposable
{
    private readonly WattWindowDbContext _context = TestDb.Create();
    private readonly ApplianceService _service;

    private readonly User _owner = new() { Username = "owner" };
    private readonly User _otherUser = new() { Username = "other" };

    public ApplianceServiceTests()
    {
        _context.Users.AddRange(_owner, _otherUser);
        _context.SaveChanges();

        _service = new ApplianceService(_context);
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private static CreateApplianceDto CreateRequest(
        int runtimeMinutes = 120,
        TimeOnly? earliestStart = null,
        TimeOnly? latestEnd = null,
        long? smartPlugId = null)
    {
        return new CreateApplianceDto
        {
            Name = "Dishwasher",
            RuntimeMinutes = runtimeMinutes,
            PowerWatts = 1800,
            SmartPlugId = smartPlugId,
            EarliestStartLocal = earliestStart ?? new TimeOnly(8, 0),
            LatestEndLocal = latestEnd ?? new TimeOnly(20, 0),
            BaselineStartLocal = new TimeOnly(18, 0)
        };
    }

    private SmartPlug AddPlug(User user)
    {
        var plug = new SmartPlug
        {
            UserId = user.Id,
            Name = "Plug",
            CommandTopic = $"wattwindow/plugs/{user.Id}/set",
            StateTopic = $"wattwindow/plugs/{user.Id}/state"
        };

        _context.SmartPlugs.Add(plug);
        _context.SaveChanges();

        return plug;
    }

    [Fact]
    public async Task CreateAsync_StoresApplianceForUser()
    {
        var result = await _service.CreateAsync(
            _owner.Id,
            CreateRequest());

        Assert.True(result.Id > 0);
        Assert.Equal(_owner.Id, result.UserId);
        Assert.Equal("Dishwasher", result.Name);
        Assert.True(result.IsEnabled);

        var stored = Assert.Single(_context.Appliances);
        Assert.Equal(_owner.Id, stored.UserId);
    }

    [Fact]
    public async Task CreateAsync_WithUnknownUser_Throws()
    {
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _service.CreateAsync(999, CreateRequest()));
    }

    [Fact]
    public async Task CreateAsync_WithRuntimeLongerThanWindow_Throws()
    {
        var request = CreateRequest(
            runtimeMinutes: 180,
            earliestStart: new TimeOnly(10, 0),
            latestEnd: new TimeOnly(12, 0));

        await Assert.ThrowsAsync<ArgumentException>(() =>
            _service.CreateAsync(_owner.Id, request));

        Assert.Empty(_context.Appliances);
    }

    [Fact]
    public async Task CreateAsync_WithOvernightWindow_IsAllowed()
    {
        var request = CreateRequest(
            runtimeMinutes: 480,
            earliestStart: new TimeOnly(22, 0),
            latestEnd: new TimeOnly(6, 0));

        var result = await _service.CreateAsync(
            _owner.Id,
            request);

        Assert.Equal(480, result.RuntimeMinutes);
    }

    [Fact]
    public async Task CreateAsync_WithSameStartAndEnd_AllowsFullDay()
    {
        var request = CreateRequest(
            runtimeMinutes: 1440,
            earliestStart: new TimeOnly(7, 0),
            latestEnd: new TimeOnly(7, 0));

        var result = await _service.CreateAsync(
            _owner.Id,
            request);

        Assert.Equal(1440, result.RuntimeMinutes);
    }

    [Fact]
    public async Task CreateAsync_WithZeroRuntime_Throws()
    {
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _service.CreateAsync(
                _owner.Id,
                CreateRequest(runtimeMinutes: 0)));
    }

    [Fact]
    public async Task CreateAsync_WithOwnSmartPlug_AssignsPlug()
    {
        var plug = AddPlug(_owner);

        var result = await _service.CreateAsync(
            _owner.Id,
            CreateRequest(smartPlugId: plug.Id));

        Assert.Equal(plug.Id, result.SmartPlugId);
    }

    [Fact]
    public async Task CreateAsync_WithForeignSmartPlug_Throws()
    {
        var foreignPlug = AddPlug(_otherUser);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            _service.CreateAsync(
                _owner.Id,
                CreateRequest(smartPlugId: foreignPlug.Id)));
    }

    [Fact]
    public async Task GetAllAsync_ReturnsOnlyOwnAppliances()
    {
        await _service.CreateAsync(_owner.Id, CreateRequest());
        await _service.CreateAsync(_owner.Id, CreateRequest());
        await _service.CreateAsync(_otherUser.Id, CreateRequest());

        var result = await _service.GetAllAsync(_owner.Id);

        Assert.Equal(2, result.Count);
        Assert.All(result, a => Assert.Equal(_owner.Id, a.UserId));
    }

    [Fact]
    public async Task GetByIdAsync_ForOtherUser_ReturnsNull()
    {
        var created = await _service.CreateAsync(
            _owner.Id,
            CreateRequest());

        var result = await _service.GetByIdAsync(
            _otherUser.Id,
            created.Id);

        Assert.Null(result);
    }

    [Fact]
    public async Task UpdateAsync_ChangesValues()
    {
        var created = await _service.CreateAsync(
            _owner.Id,
            CreateRequest());

        var result = await _service.UpdateAsync(
            _owner.Id,
            created.Id,
            new UpdateApplianceDto
            {
                Name = "Washing machine",
                RuntimeMinutes = 90,
                PowerWatts = 2200,
                EarliestStartLocal = new TimeOnly(9, 0),
                LatestEndLocal = new TimeOnly(17, 0),
                BaselineStartLocal = new TimeOnly(9, 0),
                IsEnabled = false
            });

        Assert.NotNull(result);
        Assert.Equal(created.Id, result!.Id);
        Assert.Equal("Washing machine", result.Name);
        Assert.Equal(2200, result.PowerWatts);
        Assert.False(result.IsEnabled);
        Assert.Equal(_owner.Id, result.UserId);
    }

    [Fact]
    public async Task UpdateAsync_ForOtherUser_ReturnsNull()
    {
        var created = await _service.CreateAsync(
            _owner.Id,
            CreateRequest());

        var result = await _service.UpdateAsync(
            _otherUser.Id,
            created.Id,
            new UpdateApplianceDto
            {
                Name = "Hijacked",
                RuntimeMinutes = 60,
                PowerWatts = 100,
                EarliestStartLocal = new TimeOnly(8, 0),
                LatestEndLocal = new TimeOnly(10, 0),
                BaselineStartLocal = new TimeOnly(8, 0)
            });

        Assert.Null(result);
        Assert.Equal("Dishwasher", _context.Appliances.Single().Name);
    }

    [Fact]
    public async Task DeleteAsync_RemovesAppliance()
    {
        var created = await _service.CreateAsync(
            _owner.Id,
            CreateRequest());

        var deleted = await _service.DeleteAsync(
            _owner.Id,
            created.Id);

        Assert.True(deleted);
        Assert.Empty(_context.Appliances);
    }

    [Fact]
    public async Task DeleteAsync_ForOtherUser_ReturnsFalse()
    {
        var created = await _service.CreateAsync(
            _owner.Id,
            CreateRequest());

        var deleted = await _service.DeleteAsync(
            _otherUser.Id,
            created.Id);

        Assert.False(deleted);
        Assert.Single(_context.Appliances);
    }

    [Fact]
    public async Task DeleteAsync_WithRunHistory_Throws()
    {
        var created = await _service.CreateAsync(
            _owner.Id,
            CreateRequest());

        _context.ScheduledRuns.Add(new ScheduledRun
        {
            ApplianceId = created.Id,
            StartUtc = DateTime.UtcNow,
            EndUtc = DateTime.UtcNow.AddHours(2),
            RuntimeMinutes = 120,
            PowerWatts = 1800
        });

        await _context.SaveChangesAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _service.DeleteAsync(_owner.Id, created.Id));
    }
}
