using Microsoft.EntityFrameworkCore;

namespace OmniCard.Data.Catalogs;

/// <summary>Additive schema helpers for the per-game catalog DBs. Catalogs use EnsureCreated (not
/// migrations), which never alters an existing database — so a column added to a catalog entity after
/// a DB was first created must be added explicitly, idempotently, at startup.</summary>
public static class CatalogSchema
{
    /// <summary>Adds <paramref name="column"/> to <paramref name="table"/> on SQL Server when it isn't
    /// there yet. <paramref name="definition"/> is the T-SQL type + constraints (a NOT NULL column needs a
    /// DEFAULT so existing rows get a value). No-op for other providers.</summary>
    public static void AddSqlServerColumnIfMissing(DbContext context, string table, string column, string definition)
    {
        if (!context.Database.IsSqlServer())
            return;
        // Identifiers come from code, never user input — interpolation is safe here.
#pragma warning disable EF1002
        context.Database.ExecuteSqlRaw(
            $"IF COL_LENGTH('{table}', '{column}') IS NULL ALTER TABLE [{table}] ADD [{column}] {definition};");
#pragma warning restore EF1002
    }

    /// <summary>Adds <paramref name="column"/> to <paramref name="table"/> on whichever provider the
    /// context runs on, when it isn't there yet: <paramref name="sqlServerDefinition"/> is the T-SQL type
    /// + constraints, <paramref name="sqliteDefinition"/> the SQLite one (a NOT NULL column needs a
    /// DEFAULT on both). Idempotent.</summary>
    public static void AddColumnIfMissing(DbContext context, string table, string column,
        string sqlServerDefinition, string sqliteDefinition)
    {
        if (context.Database.IsSqlServer())
        {
            AddSqlServerColumnIfMissing(context, table, column, sqlServerDefinition);
            return;
        }
        if (!context.Database.IsSqlite())
            return;

        var conn = context.Database.GetDbConnection();
        var opened = conn.State != System.Data.ConnectionState.Open;
        if (opened)
            conn.Open();
        try
        {
            using var check = conn.CreateCommand();
            check.CommandText = $"SELECT COUNT(*) FROM pragma_table_info('{table}') WHERE name = '{column}'";
            if (Convert.ToInt64(check.ExecuteScalar()) > 0)
                return;
            using var alter = conn.CreateCommand();
            alter.CommandText = $"ALTER TABLE \"{table}\" ADD COLUMN \"{column}\" {sqliteDefinition}";
            alter.ExecuteNonQuery();
        }
        finally
        {
            if (opened)
                conn.Close();
        }
    }
}
