using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Server.Hub;
using Server.Interfaces;
using Server.Services;
using Shared.DAL;
using Shared.Interfaces;
using Shared.Repositories;
using System;
using System.Globalization;
using System.Threading.Tasks;

namespace Server;

internal class Program
{
    public static async Task Main(string[] args)
    {
        CultureInfo.CurrentUICulture = new CultureInfo("en-US");

        var builder = new ConfigurationBuilder()
            .AddJsonFile("appsettings.json", optional: false, reloadOnChange: true)
            .AddEnvironmentVariables() // Lägg till för att läsa miljövariabler
            .AddUserSecrets<Program>(optional: true); // För lokal utveckling

        var configuration = builder.Build();
        var app = CreateHostBuilder(args, configuration).Build();

        using (var scope = app.Services.GetService<IServiceScopeFactory>().CreateScope())
        {
            // Initiera databasen
            scope.ServiceProvider.GetRequiredService<CarApiDbContext>().EnsureSeedData();

            // Purge köerna vid uppstart
            var queueRepo = scope.ServiceProvider.GetRequiredService<IServerQueueRepository>() as SqsQueueRepository;
            if (queueRepo != null)
            {
                await queueRepo.PurgeQueuesAsync();
            }
        }

        await app.RunAsync();
    }

    static IHostBuilder CreateHostBuilder(string[] args, IConfiguration configuration)
    {
        return Host.CreateDefaultBuilder(args)
            .ConfigureAppConfiguration((context, config) =>
            {
                config.AddJsonFile("appsettings.json", optional: false, reloadOnChange: true)
                      .AddEnvironmentVariables()
                      .AddUserSecrets<Program>(optional: true);
            })
            .ConfigureLogging(logging =>
            {
                logging.AddConsole();
            })
            .ConfigureServices(services =>
            {
                // Hämta RDS_PASSWORD från miljövariabel eller User Secrets
                var rdsPassword = configuration["RDS_PASSWORD"]
                    ?? Environment.GetEnvironmentVariable("RDS_PASSWORD");

                if (string.IsNullOrEmpty(rdsPassword))
                {
                    throw new InvalidOperationException("RDS_PASSWORD miljövariabel saknas! Sätt den via miljövariabel eller User Secrets.");
                }

                // Hämta connection string och ersätt placeholder med faktiskt lösenord
                var connectionString = configuration.GetConnectionString("CarDbConnection");

                // Hantera olika placeholder-format
                if (connectionString.Contains("{RDS_PASSWORD}"))
                {
                    connectionString = connectionString.Replace("{RDS_PASSWORD}", rdsPassword);
                }
                else if (connectionString.Contains("ditt-lösenord") || connectionString.Contains("Password=;"))
                {
                    // Om hårdkodat placeholder finns, bygg om connection string
                    connectionString = $"Server=carapisqlserver.cf6mqicoq5t9.eu-north-1.rds.amazonaws.com,1433;Initial Catalog=CarDb;User Id=admin;Password={rdsPassword};Max Pool Size=100;Encrypt=false;TrustServerCertificate=true";
                }

                // Logga för debugging (ta bort i produktion)
                var maskedConnectionString = connectionString.Replace(rdsPassword, "***MASKED***");
                Console.WriteLine($"Using connection string: {maskedConnectionString}");

                services.AddDbContext<CarApiDbContext>(options =>
                    options.UseSqlServer(connectionString));

                services.AddTransient<ICarRepository, CarRepository>();
                services.AddTransient<ICompanyRepository, CompanyRepository>();

                // SQS Queue repositories
                services.AddSingleton<IServerQueueRepository>(sp =>
                {
                    var config = sp.GetRequiredService<IConfiguration>();
                    // Försök läsa från AWS: först, annars direkt från root
                    var clientQueueUrl = config["AWS:ClientQueueUrl"] ?? config["ClientQueueUrl"];
                    var serverQueueUrl = config["AWS:ServerQueueUrl"] ?? config["ServerQueueUrl"];
                    var region = config["AWS:Region"] ?? config["Region"] ?? "eu-north-1";
                    return new SqsQueueRepository(
                    clientQueueUrl ?? "https://sqs.eu-north-1.amazonaws.com/638735673170/ClientQueue.fifo",
                    serverQueueUrl ?? "https://sqs.eu-north-1.amazonaws.com/638735673170/ServerQueue.fifo",
                    region
                );
                });

                services.AddSingleton<IClientQueueRepository>(sp =>
                {
                    var config = sp.GetRequiredService<IConfiguration>();
                    return new SqsQueueRepository(
                        config["AWS:ClientQueueUrl"],
                        config["AWS:ServerQueueUrl"],
                        config["AWS:Region"]
                    );
                });

                services.AddHostedService<MessageHubService>();
                services.AddTransient<IServerMessageHub, ServerMessageHub>();
            });
    }
}