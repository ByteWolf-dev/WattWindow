using Core;
using Domain;
using Domain.model;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Polly;
using Web.ExternalApis.Awattar;
using Web.ExternalApis.Awattar.Dtos;
using Web.MQTT;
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

        builder.Services.AddControllersWithViews();
        builder.Services.AddEndpointsApiExplorer();
        builder.Services.AddSwaggerGen();
        builder.Services.AddProblemDetails();

        builder.Services.AddScoped<AuthService>();

        builder.Services.AddScoped<
            IPasswordHasher<User>,
            PasswordHasher<User>>();

        builder.Services
            .AddAuthentication(
                CookieAuthenticationDefaults.AuthenticationScheme)
            .AddCookie(options =>
            {
                options.Cookie.Name = "WattWindow.Auth";
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = SameSiteMode.Lax;

                options.Cookie.SecurePolicy =
                    builder.Environment.IsDevelopment()
                        ? CookieSecurePolicy.SameAsRequest
                        : CookieSecurePolicy.Always;

                options.ExpireTimeSpan =
                    TimeSpan.FromHours(8);

                options.SlidingExpiration = true;

                options.Events.OnRedirectToLogin = context =>
                {
                    context.Response.StatusCode =
                        StatusCodes.Status401Unauthorized;

                    return Task.CompletedTask;
                };

                options.Events.OnRedirectToAccessDenied = context =>
                {
                    context.Response.StatusCode =
                        StatusCodes.Status403Forbidden;

                    return Task.CompletedTask;
                };
            });

        builder.Services.AddAuthorization();

        builder.Services.AddAntiforgery(options =>
        {
            options.HeaderName = "X-XSRF-TOKEN";

            options.Cookie.Name =
                "WattWindow.Antiforgery";

            options.Cookie.HttpOnly = true;

            options.Cookie.SameSite =
                SameSiteMode.Strict;

            options.Cookie.SecurePolicy =
                builder.Environment.IsDevelopment()
                    ? CookieSecurePolicy.SameAsRequest
                    : CookieSecurePolicy.Always;
        });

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

        if (builder.Environment.IsDevelopment() &&
            builder.Configuration.GetValue<bool>(
                "Scheduler:Enabled"))
        {
            var testRunId = builder.Configuration
                .GetValue<long>("Scheduler:TestRunId");

            if (testRunId <= 0)
            {
                throw new InvalidOperationException(
                    "A valid scheduler test run ID is required.");
            }

            builder.Services.AddHostedService<SchedulerWorker>();
        }

        var app = builder.Build();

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

        app.MapControllers();

        app.Run();
    }
}