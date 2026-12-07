using Core;
using Domain;
using Domain.model;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Polly;
using Web.ExternalApis.Awattar;
using Web.ExternalApis.Awattar.Dtos;
using Web.Health;
using Web.MQTT;
using Web.Security;
using Web.Services;
using Web.Workers;

namespace api;

public class Program
{
    public static void Main(string[] args)
    {
        MappingConfig.RegisterMappings();

        var builder = WebApplication.CreateBuilder(args);

        builder.Services.AddDbContext<WattWindowDbContext>(
            options => options.UseNpgsql(
                builder.Configuration.GetConnectionString(
                    "DefaultConnection")
                ?? throw new InvalidOperationException(
                    "DefaultConnection not found.")
            )
        );

        // CSRF check on every POST/PUT/DELETE; the SPA sends the X-XSRF-TOKEN header from /api/auth/csrf.
        builder.Services.AddControllersWithViews(options =>
            options.Filters.Add(
                new AutoValidateAntiforgeryTokenAttribute()));
        builder.Services.AddEndpointsApiExplorer();
        builder.Services.AddSwaggerGen();
        builder.Services.AddProblemDetails();

        builder.Services.AddScoped<AuthService>();

        builder.Services.AddScoped<
            IPasswordHasher<User>,
            PasswordHasher<User>>();

        builder.AddWattWindowSecurity();

        builder.Services.AddSingleton<MqttService>();
        builder.Services.AddHostedService<MqttWorker>();

        builder.Services.AddScoped<SmartPlugService>();
        builder.Services.AddScoped<SmartPlugStateService>();

        builder.Services.AddScoped<SimulatorCommandGuard>();

        if (builder.Environment.IsDevelopment())
        {
            builder.Services
                .AddHostedService<SimulatedSmartPlugWorker>();
        }

        builder.Services
            .AddHttpClient<IAwattarClient, AwattarClient>(
                client =>
                {
                    client.BaseAddress = new Uri(
                        builder.Configuration["Awattar:BaseUrl"]
                        ?? throw new InvalidOperationException(
                            "Awattar:BaseUrl not configured."));

                    client.Timeout =
                        TimeSpan.FromSeconds(45);
                })
            .AddStandardResilienceHandler(options =>
            {
                options.Retry.MaxRetryAttempts = 2;

                options.Retry.Delay =
                    TimeSpan.FromSeconds(2);

                options.Retry.BackoffType =
                    DelayBackoffType.Exponential;

                options.Retry.UseJitter = true;

                options.AttemptTimeout.Timeout =
                    TimeSpan.FromSeconds(8);

                options.TotalRequestTimeout.Timeout =
                    TimeSpan.FromSeconds(30);

                options.CircuitBreaker.FailureRatio = 0.5;

                options.CircuitBreaker.MinimumThroughput = 3;

                options.CircuitBreaker.SamplingDuration =
                    TimeSpan.FromHours(2);

                options.CircuitBreaker.BreakDuration =
                    TimeSpan.FromMinutes(15);
            });

        builder.Services.AddScoped<PriceImportService>();

        builder.Services.AddHostedService<PriceFetchWorker>();

        builder.Services
            .AddSingleton<CheapestWindowCalculator>();

        builder.Services.AddScoped<RecommendationService>();

        builder.Services
            .AddScoped<ApplianceRecommendationService>();

        builder.Services.AddScoped<ApplianceService>();

        builder.Services.AddScoped<SavingsService>();
        builder.Services.AddScoped<StatisticsService>();

        builder.Services.AddScoped<AchievementService>();

        if (builder.Configuration.GetValue<bool>(
                "Achievements:Enabled", true))
        {
            builder.Services
                .AddHostedService<AchievementWorker>();
        }

        builder.Services.AddScoped<ScheduledRunService>();

        builder.Services.AddScoped<SwitchCommandService>();

        builder.Services
            .AddScoped<SwitchCommandAcknowledgementService>();

        if (builder.Configuration.GetValue(
                "Scheduler:Enabled", true))
        {
            builder.Services.AddHostedService<SchedulerWorker>();
        }

        builder.Services.AddHealthChecks()
            .AddCheck<PostgresHealthCheck>("postgres")
            .AddCheck<MqttHealthCheck>("mqtt");

        var app = builder.Build();

        app.UseWattWindowSecurityHeaders();

        app.UseExceptionHandler();
        app.UseStatusCodePages();

        if (app.Environment.IsDevelopment())
        {
            app.UseSwagger();
            app.UseSwaggerUI();
        }
        else
        {
            app.UseHttpsRedirection();
        }

        app.UseRouting();

        app.UseAuthentication();
        app.UseAuthorization();

        app.UseRateLimiter();

        app.MapControllers();

        // For Docker / the reverse proxy: 200 "Healthy" or 503 "Unhealthy", no details.
        app.MapHealthChecks("/health")
            .AllowAnonymous()
            .DisableRateLimiting();

        app.Run();
    }
}