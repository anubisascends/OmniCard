using Microsoft.Data.Sqlite;

namespace OmniCard.Data;

/// <summary>Helpers over SQLite database files shared by OmniCard Personal's backups and transfer files.</summary>
public static class SqliteSnapshot
{
    /// <summary>Writes a consistent copy of <paramref name="source"/> to <paramref name="target"/>
    /// (<c>VACUUM INTO</c>: safe while the app is writing to it).</summary>
    public static void Create(string source, string target)
    {
        using var connection = new SqliteConnection(SqliteStore.ConnectionString(source));
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "VACUUM INTO $target";
        command.Parameters.AddWithValue("$target", target);
        command.ExecuteNonQuery();
    }

    /// <summary>A connection string that doesn't pool (so the file can be deleted or moved afterwards).</summary>
    public static string Unpooled(string path, bool readOnly = false) => new SqliteConnectionStringBuilder
    {
        DataSource = path,
        Pooling = false,
        DefaultTimeout = 30,
        Mode = readOnly ? SqliteOpenMode.ReadOnly : SqliteOpenMode.ReadWriteCreate,
    }.ToString();

    /// <summary>The last EF migration applied to the store in <paramref name="database"/>, or null.</summary>
    public static string? LastMigration(string database)
    {
        using var connection = new SqliteConnection(Unpooled(database, readOnly: true));
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT MigrationId FROM __EFMigrationsHistory ORDER BY MigrationId DESC LIMIT 1";
        try
        {
            return command.ExecuteScalar() as string;
        }
        catch (SqliteException)
        {
            return null;
        }
    }

    /// <summary>Rows per table of <paramref name="database"/> (SQLite's own and EF's history left out).</summary>
    public static Dictionary<string, long> RowCounts(string database)
    {
        using var connection = new SqliteConnection(Unpooled(database, readOnly: true));
        connection.Open();
        var tables = new List<string>();
        using (var list = connection.CreateCommand())
        {
            list.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' " +
                               "AND name <> '__EFMigrationsHistory' AND name <> '__EFMigrationsLock' ORDER BY name";
            using var reader = list.ExecuteReader();
            while (reader.Read())
                tables.Add(reader.GetString(0));
        }
        var counts = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var table in tables)
        {
            using var count = connection.CreateCommand();
            count.CommandText = $"SELECT COUNT(*) FROM \"{table.Replace("\"", "\"\"")}\"";
            counts[table] = Convert.ToInt64(count.ExecuteScalar());
        }
        return counts;
    }
}
