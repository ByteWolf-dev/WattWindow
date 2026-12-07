using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Web.MQTT;

namespace TestProject.EndToEnd;

[Collection(ApiCollection.Name)]
public class HealthEndpointTests
{
    private readonly WattWindowApiFactory _factory;

    public HealthEndpointTests(WattWindowApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Health_IsUnhealthyUntilMqttIsReady_ThenHealthy()
    {
        // Own host, so its MqttService is not connected yet (the test factory removes MqttWorker).
        using var factory = _factory.WithWebHostBuilder(builder =>
            builder.UseSetting("Mqtt:ClientId", "health-test-" + Guid.NewGuid()));
        var client = factory.CreateClient();

        var before = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, before.StatusCode);
        Assert.Equal("Unhealthy", await before.Content.ReadAsStringAsync());

        await factory.Services.GetRequiredService<MqttService>().ConnectAsync();

        var after = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, after.StatusCode);
        Assert.Equal("Healthy", await after.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Health_IsUnhealthy_WhenDatabaseIsUnreachable()
    {
        using var factory = _factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Mqtt:ClientId", "health-test-" + Guid.NewGuid());
            builder.UseSetting(
                "ConnectionStrings:DefaultConnection",
                "Host=127.0.0.1;Port=1;Database=none;Username=none;Timeout=2");
        });

        await factory.Services.GetRequiredService<MqttService>().ConnectAsync();

        var response = await factory.CreateClient().GetAsync("/health");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }
}
