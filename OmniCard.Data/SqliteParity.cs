using System.Linq.Expressions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace OmniCard.Data;

/// <summary>
/// Makes SQLite (OmniCard Personal; also the test suite) behave like SQL Server where the app depends on
/// it: text compares and sorts case-insensitively, and money sorts, compares and sums in SQL. Every
/// context calls <see cref="OnConfiguring"/> and <see cref="ConfigureConventions"/>; both do nothing on
/// SQL Server, so its model and migrations are untouched.
/// </summary>
public static class SqliteParity
{
    /// <summary>Collation given to every text column and text expression: SQL Server's default collation
    /// is case-insensitive, SQLite's is binary. NOCASE folds ASCII letters only (<c>Contains</c> folds
    /// every letter, see <see cref="CaseInsensitiveInstrInterceptor"/>).</summary>
    public const string TextCollation = "NOCASE";

    public static void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // EF stores decimal as TEXT on SQLite and refuses to sort, compare or sum it in SQL. Money here is
        // 2 dp, which a double carries exactly back to decimal; arithmetic still happens in decimal.
        configurationBuilder.Properties<decimal>().HaveConversion<double>();

        // Case-insensitive equality, sorting and unique indexes, as on SQL Server.
        configurationBuilder.Properties<string>().UseCollation(TextCollation);
    }

    /// <summary>Adds the SQLite interceptors when <paramref name="optionsBuilder"/> is configured for
    /// SQLite; no-op otherwise. Called from each context's <c>OnConfiguring</c>, so every SQLite context
    /// gets them however it was built (DI, tests, tools).</summary>
    public static void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        var relational = optionsBuilder.Options.Extensions.OfType<RelationalOptionsExtension>().FirstOrDefault();
        // The SQLite provider's options type is SqliteOptionsExtension; matched by name to stay off EF's
        // internal namespace.
        if (relational is null || relational.GetType().Name != "SqliteOptionsExtension")
            return;
        var core = optionsBuilder.Options.FindExtension<CoreOptionsExtension>();
        if (core?.Interceptors?.Contains(InstrInterceptor) == true)
            return;
        optionsBuilder.AddInterceptors(InstrInterceptor, TextInterceptor);
        // A connection handed in already open (an in-memory database) never raises ConnectionOpened.
        if (relational.Connection is SqliteConnection { State: System.Data.ConnectionState.Open } open)
            Register(open);
    }

    /// <summary>The database file a SQLite connection string points at (its <c>Data Source</c>), whatever
    /// other keywords it carries.</summary>
    public static string DataSourceOf(string connectionString) =>
        new SqliteConnectionStringBuilder(connectionString).DataSource;

    /// <summary>See <see cref="CaseInsensitiveInstrInterceptor"/>.</summary>
    public static readonly CaseInsensitiveInstrInterceptor InstrInterceptor = new();

    /// <summary>See <see cref="CaseInsensitiveTextInterceptor"/>.</summary>
    public static readonly CaseInsensitiveTextInterceptor TextInterceptor = new();

    /// <summary>
    /// EF translates <c>string.Contains</c> to <c>instr(column, @value) &gt; 0</c>, and SQLite's
    /// <c>instr</c> is case-sensitive whatever the column's collation. This replaces <c>instr</c> on each
    /// connection with an ordinal, case-insensitive one (also covering non-ASCII letters, which NOCASE
    /// doesn't), so searches behave as on SQL Server.
    /// </summary>
    public sealed class CaseInsensitiveInstrInterceptor : DbConnectionInterceptor
    {
        public override void ConnectionOpened(System.Data.Common.DbConnection connection, ConnectionEndEventData eventData) =>
            Register(connection);

        public override Task ConnectionOpenedAsync(System.Data.Common.DbConnection connection,
            ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
        {
            Register(connection);
            return Task.CompletedTask;
        }
    }

    /// <summary>Registers the case-insensitive <c>instr</c> on an open SQLite connection (no-op for
    /// other providers). Safe to call more than once.</summary>
    public static void Register(System.Data.Common.DbConnection connection)
    {
        if (connection is not SqliteConnection sqlite)
            return;
        sqlite.CreateFunction<string?, string?, long?>("instr",
            (haystack, needle) => haystack is null || needle is null
                ? null
                : haystack.IndexOf(needle, StringComparison.OrdinalIgnoreCase) + 1,
            isDeterministic: true);
    }

    /// <summary>
    /// SQLite gives a column's collation only to the bare column: <c>COALESCE(Number, '')</c> compares and
    /// sorts in binary. Query projections do exactly that (<c>CollectionCardMapper</c>:
    /// <c>Number = product.CollectorNumber ?? ""</c>), so <c>cn:b098</c> would miss <c>B098</c>. This marks
    /// every text <c>??</c> in a query <c>COLLATE NOCASE</c> before EF translates it.
    /// </summary>
    public sealed class CaseInsensitiveTextInterceptor : IQueryExpressionInterceptor
    {
        public Expression QueryCompilationStarting(Expression queryExpression, QueryExpressionEventData eventData) =>
            new CollateTextCoalesce().Visit(queryExpression);
    }

    private sealed class CollateTextCoalesce : ExpressionVisitor
    {
        private static readonly System.Reflection.MethodInfo Collate = typeof(RelationalDbFunctionsExtensions)
            .GetMethod(nameof(RelationalDbFunctionsExtensions.Collate))!
            .MakeGenericMethod(typeof(string));

        protected override Expression VisitBinary(BinaryExpression node)
        {
            var visited = base.VisitBinary(node);
            return visited.NodeType == ExpressionType.Coalesce && visited.Type == typeof(string)
                ? Expression.Call(Collate, Expression.Constant(EF.Functions), visited, Expression.Constant(TextCollation))
                : visited;
        }
    }
}
