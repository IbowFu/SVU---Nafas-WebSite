namespace Nafas.Infrastructure.Data;

public enum SqlDialect { Sqlite, Postgres, SqlServer }

public sealed record NewColumn(string Name, string Sqlite, string Postgres, string SqlServer);

/// <summary>
/// SQL for the additive schema upgrade. The project uses EnsureCreated (no EF migrations), which never alters an
/// existing table, so columns added after a database was created must be added explicitly. Every new column is
/// NULLABLE with no default: existing rows stay valid and old code keeps working. Pure text: no EF/ADO dependency.
/// </summary>
public static class SchemaUpgradeSql
{
    public const string Table = "Analyses";

    /// <summary>Must mirror the property configuration in NafasDbContext (same lengths).</summary>
    public static readonly IReadOnlyList<NewColumn> AnalysesColumns = new[]
    {
        new NewColumn("LocalizationStatus", "TEXT", "character varying(32)", "nvarchar(32)"),
        new NewColumn("LocalizationJson", "TEXT", "text", "nvarchar(max)"),
        new NewColumn("LocalizedPath", "TEXT", "character varying(260)", "nvarchar(260)"),
        new NewColumn("DetectorVersion", "TEXT", "character varying(64)", "nvarchar(64)"),
    };

    public static SqlDialect? DialectFor(string? efProviderName)
    {
        if (efProviderName is null) return null;
        if (efProviderName.Contains("Sqlite", StringComparison.OrdinalIgnoreCase)) return SqlDialect.Sqlite;
        if (efProviderName.Contains("Npgsql", StringComparison.OrdinalIgnoreCase)) return SqlDialect.Postgres;
        if (efProviderName.Contains("SqlServer", StringComparison.OrdinalIgnoreCase)) return SqlDialect.SqlServer;
        return null;
    }

    /// <summary>Single-column result set: the names of the existing columns of the table.</summary>
    public static string ListColumnsSql(SqlDialect d) => d switch
    {
        SqlDialect.Sqlite => $"SELECT name FROM pragma_table_info('{Table}')",
        SqlDialect.Postgres => $"SELECT column_name FROM information_schema.columns WHERE table_name = '{Table}' AND table_schema = current_schema()",
        _ => $"SELECT COLUMN_NAME FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_NAME = '{Table}'"
    };

    public static string AddColumnSql(SqlDialect d, NewColumn c) => d switch
    {
        SqlDialect.Sqlite => $"ALTER TABLE \"{Table}\" ADD COLUMN \"{c.Name}\" {c.Sqlite} NULL",
        SqlDialect.Postgres => $"ALTER TABLE \"{Table}\" ADD COLUMN IF NOT EXISTS \"{c.Name}\" {c.Postgres} NULL",
        _ => $"ALTER TABLE [{Table}] ADD [{c.Name}] {c.SqlServer} NULL"
    };

    /// <summary>Statements for the columns that are not there yet (empty when the schema is already current).</summary>
    public static IReadOnlyList<string> MissingStatements(SqlDialect d, IEnumerable<string> existingColumns)
    {
        var have = new HashSet<string>(existingColumns, StringComparer.OrdinalIgnoreCase);
        if (have.Count == 0) return Array.Empty<string>();        // table does not exist: EnsureCreated owns creation
        return AnalysesColumns.Where(c => !have.Contains(c.Name)).Select(c => AddColumnSql(d, c)).ToList();
    }
}
