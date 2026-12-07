using Domain;
using Microsoft.EntityFrameworkCore;
using Web.MQTT;

namespace Web.Services;

public class SmartPlugStateService
{
    private readonly WattWindowDbContext _context;
    private readonly ILogger<SmartPlugStateService> _logger;

    public SmartPlugStateService(
        WattWindowDbContext context,
        ILogger<SmartPlugStateService> logger)
    {
        _context = context;
        _logger = logger;
    }

    public async Task HandleStateAsync(
        string topic,
        string payload,
        CancellationToken cancellationToken = default)
    {
        bool? isOn = payload.Trim().ToUpperInvariant() switch
        {
            "ON" => true,
            "OFF" => false,
            _ => null
        };

        if (isOn == null)
        {
            _logger.LogWarning(
                "Invalid smart plug state: {Payload}",
                MqttCommandProtocol.ForLog(payload));

            return;
        }

        var plug = await _context.SmartPlugs
            .FirstOrDefaultAsync(
                p => p.StateTopic == topic,
                cancellationToken);

        if (plug == null)
        {
            _logger.LogWarning(
                "Unknown smart plug topic: {Topic}",
                MqttCommandProtocol.ForLog(topic));

            return;
        }

        plug.IsOn = isOn.Value;
        plug.LastStateUpdateUtc = DateTime.UtcNow;

        await _context.SaveChangesAsync(cancellationToken);

        _logger.LogInformation(
            "Smart plug {Id} updated to {State}",
            plug.Id,
            isOn.Value ? "ON" : "OFF");
    }
}