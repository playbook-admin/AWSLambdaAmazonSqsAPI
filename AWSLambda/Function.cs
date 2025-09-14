using Amazon.Lambda.AspNetCoreServer;
using Amazon.Lambda.Core;
using Microsoft.AspNetCore.Hosting;

[assembly: LambdaSerializer(typeof(Amazon.Lambda.Serialization.SystemTextJson.DefaultLambdaJsonSerializer))]

namespace AWSLambda;

/// <summary>
/// Entrypoint för Lambda som hostar ASP.NET Core Web API
/// </summary>
public class Function : APIGatewayHttpApiV2ProxyFunction
{
    /// <summary>
    /// Skapar ASP.NET Core host
    /// </summary>
    protected override void Init(IWebHostBuilder builder)
    {
        builder
            .UseStartup<Client.LambdaStartup>(); // Peka på din LambdaStartup
    }
}

