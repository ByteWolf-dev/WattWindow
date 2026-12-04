using Microsoft.AspNetCore.Mvc;
using Web.MQTT;

namespace Web.Controllers;

[ApiController]
[Route("api/[controller]")]
public class MqttController : ControllerBase
{
    private readonly MqttService _mqttService;
    private readonly IWebHostEnvironment _environment;

    public MqttController(
        MqttService mqttService,
        IWebHostEnvironment environment)
    {
        _mqttService = mqttService;
        _environment = environment;
    }

    [HttpGet("status")]
    public IActionResult GetStatus()
    {
        if (!_environment.IsDevelopment())
            return NotFound();

        return Ok(new
        {
            IsConnected = _mqttService.IsConnected
        });
    }

    [HttpPost("connect")]
    public async Task<IActionResult> Connect(
        CancellationToken cancellationToken)
    {
        if (!_environment.IsDevelopment())
            return NotFound();

        await _mqttService.ConnectAsync(cancellationToken);

        return Ok("Connected to MQTT broker.");
    }

    [HttpPost("publish")]
    public async Task<IActionResult> Publish(
        [FromQuery] string message,
        CancellationToken cancellationToken)
    {
        if (!_environment.IsDevelopment())
            return NotFound();

        await _mqttService.PublishAsync(
            "wattwindow/test",
            message,
            cancellationToken);

        return Ok("Message published.");
    }

    [HttpPost("subscribe")]
    public async Task<IActionResult> Subscribe(
        CancellationToken cancellationToken)
    {
        if (!_environment.IsDevelopment())
            return NotFound();

        await _mqttService.SubscribeAsync(
            "wattwindow/#",
            cancellationToken);

        return Ok("Subscribed to WattWindow topics.");
    }
}