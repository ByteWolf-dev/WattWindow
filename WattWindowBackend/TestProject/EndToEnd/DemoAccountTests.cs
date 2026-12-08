using System.Net;
using System.Net.Http.Json;
using Domain.model;
using Domain.model.enums;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Web.Dtos;
using Web.Workers;

namespace TestProject.EndToEnd;

[Collection(ApiCollection.Name)]
public class DemoAccountTests
{
    private const string DemoPassword = "demo-password-for-tests";

    private readonly WattWindowApiFactory _factory;

    public DemoAccountTests(WattWindowApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Reset_CreatesSampleDataOnceAndTheDemoCanSignIn()
    {
        var now = DateTime.UtcNow;

        // Twice: a reset replaces the data instead of adding to it, and visitor changes are gone.
        for (var i = 0; i < 2; i++)
        {
            await _factory.UseDbAsync(context => DemoAccountWorker.ResetAsync(
                context, new PasswordHasher<User>(), DemoPassword, now));
        }

        var (plugs, appliances, runs) = await _factory.UseDbAsync(async context =>
        {
            var user = await context.Users.SingleAsync(u => u.Username == DemoAccountWorker.Username);
            return (
                await context.SmartPlugs.CountAsync(p => p.UserId == user.Id),
                await context.Appliances.CountAsync(a => a.UserId == user.Id),
                await context.ScheduledRuns
                    .Where(r => r.Appliance.UserId == user.Id)
                    .Select(r => new { r.Status, r.StartUtc, r.EstimatedCostEur, r.BaselineCostEur })
                    .ToListAsync());
        });

        Assert.Equal(3, plugs);
        Assert.Equal(3, appliances);
        Assert.InRange(runs.Count, 50, 150);
        Assert.Single(runs, r => r.Status == ScheduledRunStatus.Failed);
        Assert.Single(runs, r => r.Status == ScheduledRunStatus.Cancelled);
        Assert.All(runs, r => Assert.True(r.StartUtc < now && r.EstimatedCostEur < r.BaselineCostEur));

        var client = _factory.CreateClient();
        await client.RefreshCsrfAsync();
        var login = await client.PostAsJsonAsync("/api/auth/login",
            new LoginDto { Username = DemoAccountWorker.Username, Password = DemoPassword });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Fact]
    public async Task Options_OfferTheDemoOnlyWhenEnabled_AndClosedRegistrationRefusesAccounts()
    {
        var normal = await _factory.CreateClient().GetFromJsonAsync<AuthOptionsDto>("/api/auth/options");
        Assert.True(normal!.RegistrationOpen);
        Assert.Null(normal.Demo);

        using var demo = _factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Demo:Enabled", "true");
            builder.UseSetting("Demo:Password", DemoPassword);
            builder.UseSetting("Auth:RegistrationEnabled", "false");
        });

        var client = demo.CreateClient();
        var offered = await client.GetFromJsonAsync<AuthOptionsDto>("/api/auth/options");
        Assert.False(offered!.RegistrationOpen);
        Assert.Equal(DemoAccountWorker.Username, offered.Demo!.Username);
        Assert.Equal(DemoPassword, offered.Demo.Password);

        var username = ApiTestHelpers.NewUsername();
        await client.RefreshCsrfAsync();
        var register = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterDto { Username = username, Password = ApiTestHelpers.Password });
        Assert.Equal(HttpStatusCode.Forbidden, register.StatusCode);
        Assert.False(await _factory.UseDbAsync(context => context.Users.AnyAsync(u => u.Username == username)));
    }

    [Fact]
    public async Task Production_OffersSimulatedPlugsOnlyWhenTheSimulatorIsEnabled()
    {
        foreach (var (enabled, expected) in new[] { ("false", HttpStatusCode.NotFound), ("true", HttpStatusCode.OK) })
        {
            using var factory = _factory.WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Production");
                builder.UseSetting("Simulator:Enabled", enabled);
            });

            var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
            await client.RefreshCsrfAsync();
            var username = ApiTestHelpers.NewUsername();
            await client.PostAsJsonAsync("/api/auth/register",
                new RegisterDto { Username = username, Password = ApiTestHelpers.Password });
            await client.PostAsJsonAsync("/api/auth/login",
                new LoginDto { Username = username, Password = ApiTestHelpers.Password });

            Assert.Equal(expected, (await client.GetAsync("/api/smartplug")).StatusCode);
        }
    }
}
