#:package Microsoft.Data.SqlClient@6.1.1

// Drops the SQL Server databases an E2E run made: `dotnet run DropE2EDatabases.cs -- <prefix> <runId>`,
// connection (no database) in OMNICARD_E2E_SQL_CONNECTION. Drops this run's `<prefix><runId>` and
// `<prefix><runId>_<catalog>` databases, plus any `<prefix>…` database older than a day (a crashed
// run's). Never touches a database whose name doesn't start with the prefix.
using Microsoft.Data.SqlClient;

if (args.Length != 2 || !args[0].StartsWith("OmniCardE2E", StringComparison.Ordinal))
{
    Console.Error.WriteLine("usage: DropE2EDatabases.cs <OmniCardE2E_ prefix> <runId>");
    return 2;
}
var (prefix, runId) = (args[0], args[1]);
var connection = Environment.GetEnvironmentVariable("OMNICARD_E2E_SQL_CONNECTION");
if (string.IsNullOrWhiteSpace(connection))
{
    Console.Error.WriteLine("OMNICARD_E2E_SQL_CONNECTION is not set.");
    return 2;
}

var master = new SqlConnectionStringBuilder(connection) { InitialCatalog = "master" };
using var db = new SqlConnection(master.ConnectionString);
db.Open();

var names = new List<string>();
using (var find = db.CreateCommand())
{
    // LIKE treats _ as a wildcard: escape it so the prefix is matched literally.
    find.CommandText = """
        SELECT name FROM sys.databases
        WHERE name LIKE @prefix ESCAPE '\'
          AND (name = @run OR name LIKE @runCatalogs ESCAPE '\' OR create_date < DATEADD(day, -1, GETDATE()))
        """;
    static string Like(string s) => s.Replace(@"\", @"\\").Replace("_", @"\_").Replace("%", @"\%").Replace("[", @"\[");
    find.Parameters.AddWithValue("@prefix", Like(prefix) + "%");
    find.Parameters.AddWithValue("@run", prefix + runId);
    find.Parameters.AddWithValue("@runCatalogs", Like(prefix + runId + "_") + "%");
    using var reader = find.ExecuteReader();
    while (reader.Read())
        names.Add(reader.GetString(0));
}

foreach (var name in names)
{
    var quoted = "[" + name.Replace("]", "]]") + "]";
    using var drop = db.CreateCommand();
    drop.CommandText = $"ALTER DATABASE {quoted} SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE {quoted};";
    try
    {
        drop.ExecuteNonQuery();
        Console.WriteLine($"Dropped {name}");
    }
    catch (SqlException ex)
    {
        Console.Error.WriteLine($"Could not drop {name}: {ex.Message}");
    }
}
return 0;
