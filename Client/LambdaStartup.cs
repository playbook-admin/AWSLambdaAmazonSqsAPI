using Client.DAL;
using Client.Hub;
using Client.Interfaces;
using Client.Models;
using Client.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Shared.Interfaces;
using Shared.Repositories;
using System;
using System.Globalization;

namespace Client;

public class LambdaStartup
{
    public void ConfigureServices(IServiceCollection services)
    {
        // Använd environment variables i Lambda för connection strings
        var rdsPassword = Environment.GetEnvironmentVariable("RDS_PASSWORD");
        var connectionString = Environment.GetEnvironmentVariable("ApplicationDbConnection");
        var clientQueueUrl = Environment.GetEnvironmentVariable("ClientQueueUrl");
        var serverQueueUrl = Environment.GetEnvironmentVariable("ServerQueueUrl");
        var region = Environment.GetEnvironmentVariable("Region");

        if (string.IsNullOrEmpty(connectionString) && !string.IsNullOrEmpty(rdsPassword))
        {
            connectionString = $"Server=carapisqlserver.cf6mqicoq5t9.eu-north-1.rds.amazonaws.com,1433;Initial Catalog=ASPNETDb;User Id=admin;Password={rdsPassword};Max Pool Size=100;Encrypt=false;TrustServerCertificate=true";
        }

        if (string.IsNullOrEmpty(clientQueueUrl))
            clientQueueUrl = "https://sqs.eu-north-1.amazonaws.com/638735673170/ClientQueue.fifo";

        if (string.IsNullOrEmpty(serverQueueUrl))
            serverQueueUrl = "https://sqs.eu-north-1.amazonaws.com/638735673170/ServerQueue.fifo";

        if (string.IsNullOrEmpty(region))
            region = "eu-north-1";

        services.AddDbContext<ApplicationDbContext>(options =>
            options.UseSqlServer(connectionString));
        services.AddTransient<ApplicationDbContext>();
        services.AddTransient<IdentityDbContext<ApplicationUser>>();

        services.AddIdentity<ApplicationUser, IdentityRole>()
            .AddEntityFrameworkStores<ApplicationDbContext>()
            .AddDefaultTokenProviders();

        services.AddTransient<IEmailSender, EmailSender>();

        services.AddControllersWithViews();
        services.AddRazorPages();

        var sqsRepo = new SqsQueueRepository(clientQueueUrl, serverQueueUrl, region);
        services.AddSingleton<IClientQueueRepository>(sqsRepo);
        services.AddSingleton<IServerQueueRepository>(sqsRepo);

        services.AddTransient<IClientMessageHub, ClientMessageHub>();
        services.AddSingleton<JobStatusManager>();
    }

    public void Configure(IApplicationBuilder app, IWebHostEnvironment env)
    {
        CultureInfo.CurrentUICulture = new CultureInfo("en-US");

        var envIsDevelopment = env.IsDevelopment();

        if (envIsDevelopment)
        {
            app.UseDeveloperExceptionPage();
        }
        else
        {
            app.UseExceptionHandler("/Home/Error");
        }

        app.UseRouting();
        app.UseAuthentication();
        app.UseAuthorization();

        app.UseEndpoints(endpoints =>
        {
            endpoints.MapControllers(); // För API controllers
            endpoints.MapControllerRoute(
                name: "default",
                pattern: "{controller=Home}/{action=Index}/{id?}");
            endpoints.MapRazorPages(); // Om du har Razor pages
        });
    }
}
