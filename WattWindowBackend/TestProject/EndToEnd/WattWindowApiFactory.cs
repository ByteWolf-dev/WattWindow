using Domain;
using Domain.model;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using TestProject.Helpers;
using Testcontainers.PostgreSql;
using Web.ExternalApis.Awattar;

namespace TestProject.EndToEnd;

public sealed class WattWindowApiFactory
    : WebApplicationFactory<api.Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _database =
        new PostgreSqlBuilder("postgres:17-alpine")
            .Build();

    private readonly IContainer _broker =
        new ContainerBuilder("eclipse-mosquitto:2")
            .WithPortBinding(1883, true)
            .WithCommand("mosquitto", "-c", "/mosquitto-no-auth.conf")
            .WithWaitStrategy(Wait.ForUnixContainer()
                .UntilMessageIsLogged("mosquitto version .* running"))
            .Build();

    public FakeAwattarClient Awattar { get; } = new();

    public string MqttHost => _broker.Hostname;

    public int MqttPort => _broker.GetMappedPublicPort(1883);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");

        builder.UseSetting(
            "ConnectionStrings:DefaultConnection",
            _database.GetConnectionString());

        builder.UseSetting("Mqtt:Host", MqttHost);
        builder.UseSetting("Mqtt:Port", MqttPort.ToString());

        builder.UseSetting("Auth:RegistrationEnabled", "true");
        builder.UseSetting("Achievements:Enabled", "false");
        builder.UseSetting("Scheduler:Enabled", "false");

        // Every test client shares one (empty) IP; SecurityTests check the real limits.
        builder.UseSetting("RateLimiting:PermitsPerMinute", "1000000");
        builder.UseSetting("RateLimiting:AuthPermitsPerMinute", "1000000");

        builder.ConfigureTestServices(services =>
        {
            var workers = services
                .Where(d =>
                    d.ServiceType == typeof(IHostedService) &&
                    d.ImplementationType?.Namespace == "Web.Workers")
                .ToList();

            foreach (var worker in workers)
                services.Remove(worker);

            services.RemoveAll<IAwattarClient>();
            services.AddSingleton<IAwattarClient>(Awattar);
        });
    }

    public async Task InitializeAsync()
    {
        await _database.StartAsync();
        await _broker.StartAsync();

        await using var scope = Services.CreateAsyncScope();

        var context = scope.ServiceProvider
            .GetRequiredService<WattWindowDbContext>();

        await context.Database.MigrateAsync();
    }

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
        await _database.DisposeAsync();
        await _broker.DisposeAsync();
    }

    public async Task UseDbAsync(Func<WattWindowDbContext, Task> action)
    {
        await using var scope = Services.CreateAsyncScope();

        var context = scope.ServiceProvider
            .GetRequiredService<WattWindowDbContext>();

        await action(context);
    }

    public async Task<T> UseDbAsync<T>(Func<WattWindowDbContext, Task<T>> action)
    {
        await using var scope = Services.CreateAsyncScope();

        var context = scope.ServiceProvider
            .GetRequiredService<WattWindowDbContext>();

        return await action(context);
    }

    public async Task<T> UseServiceAsync<TService, T>(
        Func<TService, Task<T>> action)
        where TService : notnull
    {
        await using var scope = Services.CreateAsyncScope();

        var service = scope.ServiceProvider
            .GetRequiredService<TService>();

        return await action(service);
    }

    public Task ReplacePricesAsync(IEnumerable<PriceSlot> prices)
    {
        return UseDbAsync(async context =>
        {
            await context.PriceSlots.ExecuteDeleteAsync();

            context.PriceSlots.AddRange(prices);

            await context.SaveChangesAsync();
        });
    }
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<WattWindowApiFactory>
{
    public const string Name = "api";
}
