using Core;
using Domain;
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

        builder.Services.AddDbContext<WattWindowDbContext>(options =>
            options.UseNpgsql(
                builder.Configuration.GetConnectionString("DefaultConnection")
                ?? throw new InvalidOperationException(
                    "DefaultConnection not found.")
            )
        );

        builder.Services.AddControllers();
        builder.Services.AddEndpointsApiExplorer();
        builder.Services.AddSwaggerGen();
        builder.Services.AddProblemDetails();
        builder.Services.AddSingleton<MqttService>();
        builder.Services.AddHostedService<MqttWorker>();
        
        if (builder.Environment.IsDevelopment())
        {
            builder.Services
                .AddHostedService<SimulatedSmartPlugWorker>();
        }
        
        builder.Services.AddHttpClient<IAwattarClient, AwattarClient>(
                client =>
                {
                    client.BaseAddress = new Uri(
                        builder.Configuration["Awattar:BaseUrl"]
                        ?? throw new InvalidOperationException(
                            "Awattar BaseUrl not configured."));

                    client.Timeout = TimeSpan.FromSeconds(45);
                })
            .AddStandardResilienceHandler(options =>
            {
                options.Retry.MaxRetryAttempts = 2;
                options.Retry.Delay = TimeSpan.FromSeconds(2);
                options.Retry.BackoffType = DelayBackoffType.Exponential;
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
        builder.Services.AddSingleton<CheapestWindowCalculator>();
        builder.Services.AddScoped<RecommendationService>();

        var app = builder.Build();

        app.UseExceptionHandler();
        app.UseStatusCodePages();

        if (app.Environment.IsDevelopment())
        {
            app.UseSwagger();
            app.UseSwaggerUI();
        }

        app.UseHttpsRedirection();

        app.MapControllers();

        app.Run();
    }
}