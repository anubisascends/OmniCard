using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OmniCard.Data;
using OmniCard.Shared.Settings;
using OmniCard.Shared.Tags;
using OmniCard.Web.Services.Dashboard;

namespace OmniCard.Tests.Web.Dashboard;

/// <summary>
/// SQLite queries (OmniCard Personal's custom reports) are one read-only statement: the tokenizer refuses writing
/// and administrative keywords, stacked statements and anything not starting with SELECT/WITH, without being fooled
/// by strings, quoted names or comments; and SQLite's authorizer (<see cref="SqliteReadGuard"/>) refuses anything
/// but reading even when the text gets past the tokenizer.
/// </summary>
public class SqliteQueryValidatorTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly DbContextOptions<OmniCardDbContext> _opts;
    private readonly DashboardSqlRunner _runner;

    public SqliteQueryValidatorTests()
    {
        _conn = new SqliteConnection("Data Source=:memory:");
        _conn.Open();
        _opts = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_conn).Options;
        using var ctx = new OmniCardDbContext(_opts);
        ctx.Database.EnsureCreated();
        ctx.Tags.AddRange(Enumerable.Range(1, 3).Select(i => new Tag { Name = $"tag{i}" }));
        ctx.Users.Add(new User { Username = "boss", PasswordHash = "secret-hash" });
        ctx.SaveChanges();
        _runner = new DashboardSqlRunner(
            [new DashboardSqlTarget(DashboardSqlRunner.MainDatabase, "OmniCard", () => _conn, SqlDialect.Sqlite)]);
    }

    public void Dispose() => _conn.Dispose();

    [Theory]
    [InlineData("SELECT * FROM Tags")]
    [InlineData("select Name from Tags;")]
    [InlineData("SELECT Name FROM Tags; ;  -- trailing comment")]
    [InlineData("WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 5) SELECT i FROM n")]
    [InlineData("VALUES (1, 2)")]
    [InlineData("SELECT 'delete; drop table x' AS note")]
    [InlineData("SELECT \"update\" FROM (SELECT 1 AS \"update\")")]
    [InlineData("SELECT replace(Name, 'tag', 'T') FROM Tags")]
    [InlineData("/* insert */ SELECT 1")]
    [InlineData("SELECT COUNT(*) AS Users FROM Tags")]
    public void ReadOnlyQueries_AreAllowed(string sql) => Assert.Null(SqliteQueryValidator.Validate(sql));

    [Theory]
    [InlineData("", "Enter a SELECT")]
    [InlineData("   ;  ", "Enter a SELECT")]
    [InlineData("INSERT INTO Tags (Name) VALUES ('x')", "Only SELECT")]
    [InlineData("DELETE FROM Tags", "Only SELECT")]
    [InlineData("SELECT 1; DELETE FROM Tags", "exactly one")]
    [InlineData("SELECT 1; SELECT 2", "exactly one")]
    [InlineData("WITH t AS (SELECT 1) DELETE FROM Tags", "DELETE isn't allowed")]
    [InlineData("WITH t AS (SELECT 1) REPLACE INTO Tags (Name) VALUES ('x')", "REPLACE isn't allowed")]
    [InlineData("WITH t AS (SELECT 1) UPDATE Tags SET Name = 'x'", "UPDATE isn't allowed")]
    [InlineData("PRAGMA writable_schema = 1", "Only SELECT")]
    [InlineData("ATTACH DATABASE 'x.db' AS x", "Only SELECT")]
    [InlineData("SELECT load_extension('evil')", "LOAD_EXTENSION isn't allowed")]
    [InlineData("SELECT 1 /* never closed", "isn't closed")]
    [InlineData("SELECT 'never closed", "isn't closed")]
    public void WritingOrStackedQueries_AreRefused(string sql, string expected)
    {
        var problem = SqliteQueryValidator.Validate(sql);
        Assert.NotNull(problem);
        Assert.Contains(expected, problem);
    }

    [Fact]
    public async Task Runner_ReadsThroughTheGuard()
    {
        var result = await _runner.RunAsync("main",
            "WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 3) " +
            "SELECT t.Name, n.i, (SELECT name FROM pragma_table_info('Tags') LIMIT 1) AS col FROM Tags t JOIN n ON n.i = t.Id ORDER BY n.i",
            default);

        Assert.Equal(3, result.Rows.Count);
        Assert.Equal("tag1", result.Rows[0][0]);
        Assert.Equal("Id", result.Rows[0][2]);
    }

    [Theory]
    [InlineData("SELECT PasswordHash FROM Users", "Users table")]
    [InlineData("SELECT * FROM Users", "Users table")]
    [InlineData("SELECT PinHash FROM CustomerKioskPins", "CustomerKioskPins table")]
    [InlineData("SELECT COUNT(*) FROM Users", "Users table")]
    [InlineData("SELECT t.Name FROM Tags t WHERE EXISTS (SELECT 1 FROM Users u WHERE u.Username = 'boss')", "Users table")]
    public async Task Runner_RefusesTheSecretsTable(string sql, string expected)
    {
        var ex = await Assert.ThrowsAsync<DashboardException>(() => _runner.RunAsync("main", sql, default));

        Assert.Equal(DashboardErrorKind.BadRequest, ex.Kind);
        Assert.Contains(expected, ex.Message);
    }

    [Fact]
    public void Guard_RefusesWritesTheTokenizerNeverSaw_AndLeavesTheConnectionAsItWas()
    {
        using (var guard = SqliteReadGuard.Install(_conn))
        {
            foreach (var sql in new[] { "DELETE FROM Tags", "UPDATE Tags SET Name = 'x'", "CREATE TABLE Evil (x INT)",
                         "PRAGMA user_version = 99", "ATTACH DATABASE ':memory:' AS other" })
            {
                using var cmd = _conn.CreateCommand();
                cmd.CommandText = sql;
                Assert.Throws<SqliteException>(() => cmd.ExecuteNonQuery());
            }
            Assert.NotNull(guard.Problem);
        }

        using var ctx = new OmniCardDbContext(_opts);
        Assert.Equal(3, ctx.Tags.Count());
        ctx.Tags.Add(new Tag { Name = "after" });
        ctx.SaveChanges();
        Assert.Equal(4, ctx.Tags.Count());
    }

    [Fact]
    public async Task ARunawayQuery_IsStoppedAtItsTimeLimit()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var ex = await Assert.ThrowsAsync<DashboardException>(() => _runner.RunAsync("main",
            "WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 2000000000) SELECT COUNT(*) FROM n",
            default, new SqlRunLimits(MaxRows: 10, TimeoutSeconds: 1)));

        Assert.Contains("1-second limit", ex.Message);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), $"took {watch.Elapsed}");
        Assert.Equal(1L, (await _runner.RunAsync("main", "SELECT 1", default)).Rows[0][0]);
    }

    [Fact]
    public async Task Limits_CapRowsAndText()
    {
        var result = await _runner.RunAsync("main",
            "WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 50) SELECT i, printf('%.100c', 'x') AS long FROM n",
            default, new SqlRunLimits(MaxRows: 10, TimeoutSeconds: 5, MaxTextLength: 20));

        Assert.Equal(10, result.Rows.Count);
        Assert.True(result.Truncated);
        Assert.Equal(new string('x', 20) + "…", result.Rows[0][1]);
    }
}
