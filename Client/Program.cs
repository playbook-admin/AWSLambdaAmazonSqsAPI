using Client;
using Client.DAL;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System;

var builder = WebApplication.CreateBuilder(args);

builder.Configuration
       .AddJsonFile("appsettings.json", optional: false, reloadOnChange: true)
       .AddEnvironmentVariables() // Environment variables kan override:a JSON
       .AddUserSecrets<Program>(optional: true); // För lokal utveckling med User Secrets

// Hämta RDS_PASSWORD från miljövariabel eller User Secrets
var rdsPassword = builder.Configuration["RDS_PASSWORD"]
    ?? Environment.GetEnvironmentVariable("RDS_PASSWORD");

if (string.IsNullOrEmpty(rdsPassword))
{
    throw new InvalidOperationException("RDS_PASSWORD miljövariabel saknas! Sätt den via miljövariabel eller User Secrets.");
}

// Hämta connection string och ersätt placeholder med faktiskt lösenord
var connectionString = builder.Configuration.GetConnectionString("ApplicationDbConnection");
if (connectionString.Contains("{RDS_PASSWORD}"))
{
    connectionString = connectionString.Replace("{RDS_PASSWORD}", rdsPassword);
}
else if (connectionString.Contains("ditt-lösenord") || connectionString.Contains("Password=;"))
{
    // Om du har hårdkodat placeholder, ersätt det
    connectionString = $"Server=carapisqlserver.cf6mqicoq5t9.eu-north-1.rds.amazonaws.com,1433;Initial Catalog=ASPNETDb;User Id=admin;Password={rdsPassword};Max Pool Size=100;Encrypt=false;TrustServerCertificate=true";
}

// Sätt den uppdaterade connection string i configuration
builder.Configuration["ConnectionStrings:ApplicationDbConnection"] = connectionString;

// Hämta AWS-konfigurationer
var clientQueueUrl = builder.Configuration["AWS:ClientQueueUrl"];
var serverQueueUrl = builder.Configuration["AWS:ServerQueueUrl"];
var region = builder.Configuration["AWS:Region"];

// VIKTIGT: Lägg till MVC med Views innan startup
builder.Services.AddControllersWithViews();
builder.Services.AddRazorPages();

var startup = new LambdaStartup();
startup.ConfigureServices(builder.Services);

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

    context.Database.EnsureCreated();

    try
    {
        context.Database.ExecuteSqlRaw("ALTER ROLE db_owner ADD MEMBER [admin];");
    }
    catch 
    {
    }
}

app.UseStaticFiles();

startup.Configure(app, app.Environment);

// MVC routing för Views
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

// API controllers
app.MapControllers();

// Razor pages om du har några
app.MapRazorPages();

// Kör lokalt
await app.RunAsync().ConfigureAwait(false);