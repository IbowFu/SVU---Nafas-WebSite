using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Data.Sqlite;
using Nafas.Application.Abstractions;
using Nafas.Application.Options;
using Nafas.Infrastructure.Ai;
using Nafas.Infrastructure.Data;
using Nafas.Infrastructure.Identity;
using Nafas.Infrastructure.Imaging;
using Nafas.Infrastructure.Reports;
using Nafas.Infrastructure.Repositories;
using Nafas.Infrastructure.Storage;
using Polly;

namespace Nafas.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddNafasInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        services.Configure<AiServiceOptions>(config.GetSection(AiServiceOptions.Section));
        services.Configure<StorageOptions>(config.GetSection(StorageOptions.Section));

        // ---- Database: SQLite by default; Database:Provider=SqlServer or Postgres to switch (Postgres is selected
        //      automatically on Railway when DATABASE_URL exists, see DeploymentDefaults).
        var provider = config["Database:Provider"] ?? "Sqlite";
        var connection = config.GetConnectionString("Default") ?? "Data Source=App_Data/nafas.db";
        services.AddDbContext<NafasDbContext>((sp, options) =>
        {
            if (provider.Equals("SqlServer", StringComparison.OrdinalIgnoreCase))
            {
                options.UseSqlServer(connection);
            }
            else if (provider.Equals("Postgres", StringComparison.OrdinalIgnoreCase)
                     || provider.Equals("PostgreSQL", StringComparison.OrdinalIgnoreCase)
                     || provider.Equals("Npgsql", StringComparison.OrdinalIgnoreCase))
            {
                options.UseNpgsql(connection);
            }
            else
            {
                options.UseSqlite(ResolveSqlitePath(connection, sp.GetRequiredService<IHostEnvironment>()));
            }
        });

        services.AddScoped<IAnalysisRepository, AnalysisRepository>();
        services.AddScoped<IUserAdminService, UserAdminService>();
        services.AddSingleton<IImageStorage, LocalImageStorage>();
        services.AddSingleton<IImageProcessor, ImageSharpProcessor>();
        services.AddSingleton<IReportService, PdfReportService>();
        services.AddMemoryCache();

        // ---- AI service: typed client + resilience pipeline (outer total timeout -> retry -> per-attempt timeout).
        var ai = config.GetSection(AiServiceOptions.Section).Get<AiServiceOptions>() ?? new AiServiceOptions();
        services.AddHttpClient<IAiServiceClient, AiServiceClient>(client =>
            {
                client.BaseAddress = new Uri(ai.BaseUrl.TrimEnd('/') + "/");
                client.Timeout = Timeout.InfiniteTimeSpan; // the pipeline below owns all timeouts
                if (!string.IsNullOrWhiteSpace(ai.ApiKey))
                    client.DefaultRequestHeaders.Add("X-API-Key", ai.ApiKey);
            })
            .AddResilienceHandler("nafas-ai", builder =>
            {
                builder.AddTimeout(TimeSpan.FromSeconds(ai.TotalTimeoutSeconds));
                builder.AddRetry(new HttpRetryStrategyOptions
                {
                    MaxRetryAttempts = ai.RetryCount,
                    BackoffType = DelayBackoffType.Exponential,
                    UseJitter = true,
                    Delay = TimeSpan.FromMilliseconds(500)
                });
                builder.AddTimeout(TimeSpan.FromSeconds(ai.AttemptTimeoutSeconds));
            });

        return services;
    }

    /// <summary>Identity with Doctor/Student/Admin roles. The web project adds cookie and error-describer settings.</summary>
    public static IdentityBuilder AddNafasIdentity(this IServiceCollection services)
    {
        return services
            .AddIdentity<ApplicationUser, IdentityRole>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.Password.RequiredLength = 8;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(10);
            })
            .AddEntityFrameworkStores<NafasDbContext>();
    }

    private static string ResolveSqlitePath(string connectionString, IHostEnvironment env)
    {
        var builder = new SqliteConnectionStringBuilder(connectionString);
        if (!string.IsNullOrWhiteSpace(builder.DataSource) && builder.DataSource != ":memory:" && !Path.IsPathRooted(builder.DataSource))
            builder.DataSource = Path.Combine(env.ContentRootPath, builder.DataSource);

        var dir = Path.GetDirectoryName(builder.DataSource);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        return builder.ToString();
    }
}
