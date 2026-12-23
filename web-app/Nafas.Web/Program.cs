using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.ResponseCompression;
using Nafas.Application;
using Nafas.Application.Options;
using Nafas.Domain.Constants;
using Nafas.Infrastructure;
using Nafas.Infrastructure.Data;
using Nafas.Web;
using Nafas.Web.Infrastructure;
using Nafas.Web.Localization;

const int MaxRequestBytes = 12 * 1024 * 1024; // upload limit (10 MB) + multipart overhead

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

// ------------------------------------------------- deployment (Railway / containers)
// Platform variables (DATABASE_URL, AI_SERVICE_URL, PORT, RAILWAY_VOLUME_MOUNT_PATH) are mapped onto the app's own
// settings. With none of them set (a local `dotnet run` / run-all.ps1) this adds nothing: behaviour is unchanged,
// and anything configured explicitly (appsettings, Storage__RootPath, ...) still wins.
config.AddInMemoryCollection(DeploymentDefaults.FromEnvironment(Environment.GetEnvironmentVariable));
if (DeploymentDefaults.ListenUrl(Environment.GetEnvironmentVariable) is { } listenUrl)
    builder.WebHost.UseUrls(listenUrl);

// Behind Railway's TLS-terminating proxy: trust X-Forwarded-For/Proto so HTTPS redirection, secure cookies and the
// rate limiter see the real scheme and client. Off by default; the Dockerfile enables it (ForwardedHeaders__Enabled).
var forwardedHeaders = config.GetValue<bool>("ForwardedHeaders:Enabled");
if (forwardedHeaders)
{
    builder.Services.Configure<ForwardedHeadersOptions>(o =>
    {
        o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        o.KnownNetworks.Clear();   // the platform proxy's address is not known in advance
        o.KnownProxies.Clear();
    });
}

// Optional CORS (comma separated origins). The site itself is same-origin, so the default is no CORS headers at all.
var corsOrigins = (config["Cors:AllowedOrigins"] ?? string.Empty)
    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
if (corsOrigins.Length > 0)
{
    builder.Services.AddCors(o => o.AddPolicy("nafas", p => p
        .WithOrigins(corsOrigins)
        .WithMethods("GET", "POST")
        .WithHeaders("Content-Type", "RequestVerificationToken", "X-Requested-With")));
}

// Keep login cookies and antiforgery tokens valid across redeploys when a persistent folder (Railway Volume) exists.
var keysPath = config["DataProtection:KeysPath"];
if (!string.IsNullOrWhiteSpace(keysPath))
{
    Directory.CreateDirectory(keysPath);
    builder.Services.AddDataProtection()
        .SetApplicationName("Nafas")
        .PersistKeysToFileSystem(new DirectoryInfo(keysPath));
}

// ---------------------------------------------------------------- services
builder.Services.AddNafasApplication(config);
builder.Services.AddNafasInfrastructure(config);
builder.Services.AddNafasIdentity().AddErrorDescriber<LocalizedIdentityErrorDescriber>();

builder.Services.ConfigureApplicationCookie(o =>
{
    o.LoginPath = "/Account/Login";
    o.AccessDeniedPath = "/Account/AccessDenied";
    o.Cookie.Name = "Nafas.Auth";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Lax;
    o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    o.ExpireTimeSpan = TimeSpan.FromHours(8);
    o.SlidingExpiration = true;
});

builder.Services.AddLocalization(o => o.ResourcesPath = "Resources");
var supportedCultures = new[] { new CultureInfo("ar"), new CultureInfo("en") };
builder.Services.Configure<RequestLocalizationOptions>(o =>
{
    o.DefaultRequestCulture = new RequestCulture("ar");   // Arabic-first
    o.SupportedCultures = supportedCultures;
    o.SupportedUICultures = supportedCultures;
    // Only the explicit cookie decides: a browser sending Accept-Language: en does not flip an Arabic-first site.
    o.RequestCultureProviders = new List<IRequestCultureProvider> { new CookieRequestCultureProvider() };
});

builder.Services.AddAuthorization(o =>
    o.AddPolicy("AdminOnly", p => p.RequireRole(AppRoles.Admin)));

builder.Services
    .AddRazorPages(o =>
    {
        o.Conventions.AuthorizeFolder("/");
        foreach (var page in new[] { "/Index", "/About", "/ModelInfo", "/Error", "/Account/Login", "/Account/Register", "/Account/AccessDenied" })
            o.Conventions.AllowAnonymousToPage(page);
        o.Conventions.AuthorizeFolder("/Admin", "AdminOnly");
    })
    .AddViewLocalization()
    .AddDataAnnotationsLocalization(o =>
        o.DataAnnotationLocalizerProvider = (_, factory) => factory.Create(typeof(SharedResource)));

// Razor's default encoder turns every Arabic letter into &#x...; (huge pages). Allow all of Unicode: <, >, &, quotes stay escaped.
builder.Services.AddWebEncoders(o => o.TextEncoderSettings = new TextEncoderSettings(UnicodeRanges.All));

builder.Services.AddAntiforgery(o =>
{
    o.HeaderName = "RequestVerificationToken";
    o.Cookie.Name = "Nafas.Antiforgery";
});

builder.Services.Configure<FormOptions>(o => o.MultipartBodyLengthLimit = MaxRequestBytes);
builder.WebHost.ConfigureKestrel(o =>
{
    o.AddServerHeader = false;
    o.Limits.MaxRequestBodySize = MaxRequestBytes;
});

builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("analyze", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.User.Identity?.Name ?? ctx.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    o.AddPolicy("auth", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});

builder.Services.AddResponseCompression(o =>
{
    o.EnableForHttps = true;
    o.Providers.Add<BrotliCompressionProvider>();
    o.Providers.Add<GzipCompressionProvider>();
    o.MimeTypes = ResponseCompressionDefaults.MimeTypes.Concat(new[] { "image/svg+xml" });
});

// ---------------------------------------------------------------- pipeline
var app = builder.Build();

if (forwardedHeaders) app.UseForwardedHeaders();

// Liveness probe for the platform health check. Answers before HTTPS redirection, auth and the database.
app.MapWhen(ctx => ctx.Request.Path == "/healthz", branch => branch.Run(async ctx =>
{
    ctx.Response.ContentType = "text/plain";
    await ctx.Response.WriteAsync("ok");
}));

await DbInitializer.InitializeAsync(app.Services);

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseStatusCodePagesWithReExecute("/Error", "?code={0}");
app.UseResponseCompression();
app.UseMiddleware<SecurityHeadersMiddleware>();

app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx =>
    {
        var path = ctx.Context.Request.Path;
        var versioned = ctx.Context.Request.Query.ContainsKey("v");
        if (versioned || path.StartsWithSegments("/fonts"))
            ctx.Context.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
        else if (path.StartsWithSegments("/lib"))
            ctx.Context.Response.Headers.CacheControl = "public, max-age=604800";
    }
});

app.UseRouting();
if (corsOrigins.Length > 0) app.UseCors("nafas");
app.UseRequestLocalization();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapRazorPages();
app.MapNafasEndpoints();

app.Run();
