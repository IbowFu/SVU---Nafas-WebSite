namespace Nafas.Infrastructure.Data;

public enum SqlDialect { Sqlite, Postgres, SqlServer }

public sealed record NewColumn(string Name, string Sqlite, string Postgres, string SqlServer);

public static class SchemaUpgradeSql
{
    public const string Table = "Analyses";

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

        public static IReadOnlyList<string> MissingStatements(SqlDialect d, IEnumerable<string> existingColumns)
    {
        var have = new HashSet<string>(existingColumns, StringComparer.OrdinalIgnoreCase);
        if (have.Count == 0) return Array.Empty<string>();                return AnalysesColumns.Where(c => !have.Contains(c.Name)).Select(c => AddColumnSql(d, c)).ToList();
    }
}
