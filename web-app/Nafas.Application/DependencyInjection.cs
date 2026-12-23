using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Nafas.Application.Abstractions;
using Nafas.Application.Options;
using Nafas.Application.Services;

namespace Nafas.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddNafasApplication(this IServiceCollection services, IConfiguration config)
    {
        services.Configure<UploadOptions>(config.GetSection(UploadOptions.Section));
        services.AddScoped<IAnalysisService, AnalysisService>();
        return services;
    }
}
