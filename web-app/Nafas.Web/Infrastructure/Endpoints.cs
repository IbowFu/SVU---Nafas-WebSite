using System.Security.Claims;
using Microsoft.AspNetCore.Localization;
using Nafas.Application.Abstractions;

namespace Nafas.Web.Infrastructure;

public static class Endpoints
{
    public static void MapNafasEndpoints(this WebApplication app)
    {
        // Language switch: sets the culture cookie, then returns to the same page.
        app.MapGet("/culture", (HttpContext ctx, string? culture, string? returnUrl) =>
        {
            var chosen = string.Equals(culture, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "ar";
            ctx.Response.Cookies.Append(
                CookieRequestCultureProvider.DefaultCookieName,
                CookieRequestCultureProvider.MakeCookieValue(new RequestCulture(chosen)),
                new CookieOptions
                {
                    Expires = DateTimeOffset.UtcNow.AddYears(1),
                    IsEssential = true,
                    SameSite = SameSiteMode.Lax,
                    Secure = ctx.Request.IsHttps
                });
            return Results.LocalRedirect(SafeLocalUrl(returnUrl));
        }).AllowAnonymous();

        // Images are served only to their owner (admins cannot browse other people's X-rays).
        app.MapGet("/files/{kind}/{id:guid}", async (
            string kind, Guid id, HttpContext ctx, ClaimsPrincipal user,
            IAnalysisRepository repo, IImageStorage storage, CancellationToken ct) =>
        {
            var userId = user.FindFirstValue(ClaimTypes.NameIdentifier);
            if (userId is null) return Results.Unauthorized();

            var record = await repo.GetForUserAsync(id, userId, ct);
            if (record is null) return Results.NotFound();

            var (path, contentType) = kind switch
            {
                "original" => (record.OriginalPath, "image/png"),
                "heatmap" => (record.HeatmapPath, record.HeatmapContentType),
                _ => (null, null)
            };
            if (path is null || contentType is null) return Results.NotFound();

            try
            {
                var stream = storage.OpenRead(path);
                ctx.Response.Headers.CacheControl = "private, max-age=600";
                return Results.Stream(stream, contentType);
            }
            catch (FileNotFoundException)
            {
                return Results.NotFound();
            }
            catch (DirectoryNotFoundException)
            {
                return Results.NotFound();
            }
        }).RequireAuthorization();
    }

    /// <summary>Only same-site relative paths; anything else becomes "/".</summary>
    public static string SafeLocalUrl(string? url) =>
        !string.IsNullOrEmpty(url) && url[0] == '/' && (url.Length == 1 || (url[1] != '/' && url[1] != '\\'))
            ? url
            : "/";
}
