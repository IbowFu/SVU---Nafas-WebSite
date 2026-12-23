using System.Globalization;

namespace Nafas.Application.Options;

/// <summary>
/// Maps the platform variables Railway provides (DATABASE_URL, AI_SERVICE_URL, PORT, RAILWAY_VOLUME_MOUNT_PATH) onto the
/// app's own configuration keys. Pure and side-effect free. An explicitly configured value (environment variable such as
/// Storage__RootPath) ALWAYS wins, and with none of these variables set the result is empty: local runs are unchanged.
/// </summary>
public static class DeploymentDefaults
{
    /// <summary>Configuration overrides to add on top of appsettings.json (keys use ':' separators).</summary>
    public static IReadOnlyDictionary<string, string?> FromEnvironment(Func<string, string?> env)
    {
        var result = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        bool Explicit(string name) => !string.IsNullOrWhiteSpace(env(name));

        // ---- PostgreSQL (Railway plugin). SQLite stays the default when DATABASE_URL is absent. ----
        var pg = DatabaseUrl.ToNpgsqlConnectionString(env("DATABASE_URL"));
        var usesPostgres = pg is not null && !Explicit("ConnectionStrings__Default") && !Explicit("Database__Provider");
        if (usesPostgres)
        {
            result["Database:Provider"] = "Postgres";
            result["ConnectionStrings:Default"] = pg;
        }

        // ---- AI service address ----
        var ai = env("AI_SERVICE_URL")?.Trim();
        if (!string.IsNullOrEmpty(ai) && !Explicit("AiService__BaseUrl")
            && Uri.TryCreate(ai, UriKind.Absolute, out var aiUri) && aiUri.Scheme is "http" or "https")
            result["AiService:BaseUrl"] = ai.TrimEnd('/');

        // ---- Railway Volume: uploads, SQLite file (only when Postgres is not used) and auth cookie keys survive redeploys ----
        var mount = env("RAILWAY_VOLUME_MOUNT_PATH")?.Trim();
        if (!string.IsNullOrEmpty(mount) && mount.StartsWith('/'))
        {
            mount = mount.TrimEnd('/');
            if (!Explicit("Storage__RootPath")) result["Storage:RootPath"] = mount + "/storage";
            if (!Explicit("DataProtection__KeysPath")) result["DataProtection:KeysPath"] = mount + "/keys";
            if (!usesPostgres && !Explicit("ConnectionStrings__Default"))
                result["ConnectionStrings:Default"] = "Data Source=" + mount + "/nafas.db";
        }
        return result;
    }

    /// <summary>"http://0.0.0.0:{PORT}" when the platform dictates a port and no URL was configured explicitly; otherwise null.</summary>
    public static string? ListenUrl(Func<string, string?> env)
    {
        // Only an explicit URL list blocks PORT. ASPNETCORE_HTTP_PORTS is deliberately NOT checked: the official .NET 8
        // container images preset it to 8080, and the platform's PORT must win over that default.
        if (!string.IsNullOrWhiteSpace(env("ASPNETCORE_URLS")) || !string.IsNullOrWhiteSpace(env("DOTNET_URLS")))
            return null;
        return int.TryParse(env("PORT"), NumberStyles.None, CultureInfo.InvariantCulture, out var port) && port is > 0 and < 65536
            ? $"http://0.0.0.0:{port}"
            : null;
    }
}

/// <summary>Converts a postgres:// URL (Railway's DATABASE_URL) into an Npgsql connection string.</summary>
public static class DatabaseUrl
{
    public static string? ToNpgsqlConnectionString(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)) return null;
        if (uri.Scheme is not ("postgres" or "postgresql") || string.IsNullOrEmpty(uri.Host)) return null;

        var database = Uri.UnescapeDataString(uri.AbsolutePath.Trim('/'));
        if (database.Length == 0) return null;

        var user = string.Empty;
        var password = string.Empty;
        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            var parts = uri.UserInfo.Split(':', 2);
            user = Uri.UnescapeDataString(parts[0]);
            if (parts.Length > 1) password = Uri.UnescapeDataString(parts[1]);
        }

        // sslmode from the query string wins; Railway's internal network does not need TLS, its public proxy does.
        var sslMode = "Prefer";
        foreach (var pair in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = pair.Split('=', 2);
            if (kv.Length == 2 && kv[0].Equals("sslmode", StringComparison.OrdinalIgnoreCase))
                sslMode = kv[1].ToLowerInvariant() switch
                {
                    "disable" => "Disable",
                    "require" or "verify-ca" or "verify-full" => "Require",
                    _ => "Prefer"
                };
        }

        var port = uri.Port > 0 ? uri.Port : 5432;
        var parts2 = new List<string>
        {
            "Host=" + Quote(uri.Host),
            "Port=" + port.ToString(CultureInfo.InvariantCulture),
            "Database=" + Quote(database),
            "Username=" + Quote(user),
            "Password=" + Quote(password),
            "SSL Mode=" + sslMode
        };
        if (sslMode != "Disable") parts2.Add("Trust Server Certificate=true");
        return string.Join(';', parts2);
    }

    private static string Quote(string value) =>
        value.IndexOfAny(new[] { ';', '"', '\'', '=' }) >= 0 || value != value.Trim()
            ? "\"" + value.Replace("\"", "\"\"") + "\""
            : value;
}
