using Domain;
using Microsoft.EntityFrameworkCore;
using Web.ExternalApis.Awattar;
using Web.ExternalApis.Awattar.Dtos;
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
        
        builder.Services.AddHttpClient<IAwattarClient, AwattarClient>(
            client =>
            {
                client.BaseAddress = new Uri(
                    builder.Configuration["Awattar:BaseUrl"] ?? throw new InvalidOperationException("Awattar BaseUrl not configured."));

                client.Timeout = TimeSpan.FromSeconds(builder.Configuration.GetValue<int>("Awattar:TimeoutSeconds", 30));
            });
        
        builder.Services.AddScoped<PriceImportService>();
        builder.Services.AddHostedService<PriceFetchWorker>();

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