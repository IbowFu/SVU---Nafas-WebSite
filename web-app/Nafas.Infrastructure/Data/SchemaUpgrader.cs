using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Nafas.Infrastructure.Data;

/// <summary>Adds columns introduced after a database was first created. Idempotent; a no-op on a fresh database.</summary>
public static class SchemaUpgrader
{
    public static async Task UpgradeAsync(NafasDbContext db, ILogger log, CancellationToken ct = default)
    {
        var dialect = SchemaUpgradeSql.DialectFor(db.Database.ProviderName);
        if (dialect is null)
        {
            log.LogWarning("Schema upgrade skipped: unsupported provider {Provider}.", db.Database.ProviderName);
            return;
        }

        var connection = db.Database.GetDbConnection();
        var opened = connection.State != ConnectionState.Open;
        if (opened) await connection.OpenAsync(ct);
        try
        {
            var existing = new List<string>();
            await using (var list = connection.CreateCommand())
            {
                list.CommandText = SchemaUpgradeSql.ListColumnsSql(dialect.Value);
                await using var reader = await list.ExecuteReaderAsync(ct);
                while (await reader.ReadAsync(ct)) existing.Add(reader.GetString(0));
            }

            foreach (var sql in SchemaUpgradeSql.MissingStatements(dialect.Value, existing))
            {
                await using var alter = connection.CreateCommand();
                alter.CommandText = sql;
                await alter.ExecuteNonQueryAsync(ct);
                log.LogInformation("Schema upgraded: {Sql}", sql);
            }
        }
        finally
        {
            if (opened) await connection.CloseAsync();
        }
    }
}
