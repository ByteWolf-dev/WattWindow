using Domain;
using Domain.model;
using Microsoft.Extensions.Logging.Abstractions;
using TestProject.Helpers;
using Web.Services;

namespace TestProject.Services;

public class SmartPlugStateServiceTests : IDisposable
{
    private readonly WattWindowDbContext _context = TestDb.Create();
    private readonly SmartPlugStateService _service;
    private readonly SmartPlug _plug;

    public SmartPlugStateServiceTests()
    {
        _plug = new SmartPlug
        {
            UserId = 1,
            Name = "Plug",
            CommandTopic = "wattwindow/plugs/1/set",
            StateTopic = "wattwindow/plugs/1/state"
        };

        _context.SmartPlugs.Add(_plug);
        _context.SaveChanges();

        _service = new SmartPlugStateService(
            _context,
            NullLogger<SmartPlugStateService>.Instance);
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    [Theory]
    [InlineData("ON", true)]
    [InlineData("on", true)]
    [InlineData(" OFF ", false)]
    [InlineData("off\n", false)]
    public async Task HandleStateAsync_UpdatesPlugState(
        string payload,
        bool expected)
    {
        var before = DateTime.UtcNow;

        await _service.HandleStateAsync(
            _plug.StateTopic,
            payload);

        Assert.Equal(expected, _plug.IsOn);
        Assert.NotNull(_plug.LastStateUpdateUtc);
        Assert.True(_plug.LastStateUpdateUtc >= before);
    }

    [Theory]
    [InlineData("")]
    [InlineData("TOGGLE")]
    [InlineData("{\"state\":\"ON\"}")]
    public async Task HandleStateAsync_WithInvalidPayload_DoesNothing(
        string payload)
    {
        await _service.HandleStateAsync(
            _plug.StateTopic,
            payload);

        Assert.Null(_plug.IsOn);
        Assert.Null(_plug.LastStateUpdateUtc);
    }

    [Fact]
    public async Task HandleStateAsync_WithUnknownTopic_DoesNothing()
    {
        await _service.HandleStateAsync(
            "wattwindow/plugs/999/state",
            "ON");

        Assert.Null(_plug.IsOn);
    }

    [Fact]
    public async Task HandleStateAsync_IgnoresCommandTopic()
    {
        await _service.HandleStateAsync(
            _plug.CommandTopic,
            "ON");

        Assert.Null(_plug.IsOn);
    }
}
