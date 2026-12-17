using System.Data;
using System.Data.Common;
using Microsoft.Data.Sqlite;
using OmniCard.Api.Contracts;

namespace OmniCard.Web.Services.Dashboard;

public enum DashboardErrorKind { NotFound, Forbidden, BadRequest }

/// <summary>A dashboard rule was broken; the controller maps <see cref="Kind"/> to an HTTP status.</summary>
public sealed class DashboardException(DashboardErrorKind kind, string message) : Exception(message)
{
    public DashboardErrorKind Kind { get; } = kind;
}

/// <summary>Which SQL a target speaks: T-SQL (OmniCard Server) or SQLite (OmniCard Personal).</summary>
public enum SqlDialect { SqlServer, Sqlite }

/// <summary>A database SQL widgets and custom reports can query: <see cref="Key"/> <c>main</c> (the unified
/// store) or a game id (that game's catalog). <see cref="Connect"/> returns a connection — opened or not; one
/// that comes back closed is opened and disposed by the runner, one already open is left as it is.
/// <see cref="Dialect"/> picks the validator (<see cref="DashboardSqlValidator"/> or
/// <see cref="SqliteQueryValidator"/>) and, on SQLite, puts <see cref="SqliteReadGuard"/> on the statement.</summary>
public sealed record DashboardSqlTarget(string Key, string Label, Func<DbConnection> Connect, SqlDialect Dialect = SqlDialect.SqlServer);

/// <summary>How much one query may return and take: rows, seconds, and (when set) characters per text value.</summary>
public sealed record SqlRunLimits(int MaxRows, int TimeoutSeconds, int? MaxTextLength = null);

/// <summary>
/// Runs SQL widgets' and custom reports' queries. Each query is first checked by the target's validator, then
/// runs inside a transaction that is always rolled back (READ UNCOMMITTED on SQL Server, so it neither changes
/// nor blocks anything; on SQLite under <see cref="SqliteReadGuard"/>), with a timeout and a row cap
/// (<see cref="TimeoutSeconds"/> / <see cref="MaxRows"/> unless the caller passes <see cref="SqlRunLimits"/>).
/// </summary>
public sealed class DashboardSqlRunner(IReadOnlyList<DashboardSqlTarget> targets)
{
    public const string MainDatabase = "main";
    public const int MaxRows = 1000;
    public const int TimeoutSeconds = 30;
    private const int MaxBinaryBytes = 32;

    public IReadOnlyList<DashboardSqlTarget> Targets => targets;

    public DashboardSqlTarget Target(string? key) =>
        targets.FirstOrDefault(t => string.Equals(t.Key, string.IsNullOrWhiteSpace(key) ? MainDatabase : key, StringComparison.OrdinalIgnoreCase))
        ?? throw new DashboardException(DashboardErrorKind.BadRequest, $"Unknown database '{key}'.");

    /// <summary>Why <paramref name="sql"/> can't run on <paramref name="target"/>, or null when it can.</summary>
    public static string? Validate(DashboardSqlTarget target, string? sql) =>
        target.Dialect == SqlDialect.Sqlite ? SqliteQueryValidator.Validate(sql) : DashboardSqlValidator.Validate(sql);

    public async Task<DashboardDataDto> RunAsync(string? database, string? sql, CancellationToken ct, SqlRunLimits? limits = null)
    {
        var target = Target(database);
        if (Validate(target, sql) is { } problem)
            throw new DashboardException(DashboardErrorKind.BadRequest, problem);
        var maxRows = limits?.MaxRows ?? MaxRows;
        var maxText = limits?.MaxTextLength;
        var sqlite = target.Dialect == SqlDialect.Sqlite;

        return await WithConnectionAsync(target, async conn =>
        {
            // SQLite has no READ UNCOMMITTED outside a shared cache (and the pragma would stay on a pooled
            // connection): a deferred transaction (never BEGIN IMMEDIATE, which takes the write lock) reads a
            // snapshot without blocking writers in WAL mode.
            await using var tx = sqlite && conn is SqliteConnection deferrable
                ? deferrable.BeginTransaction(deferred: true)
                : await conn.BeginTransactionAsync(IsolationLevel.ReadUncommitted, ct);
            SqliteReadGuard? guard = null;
            try
            {
                await using var cmd = conn.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = sql!;
                var timeout = limits?.TimeoutSeconds ?? TimeoutSeconds;
                cmd.CommandTimeout = timeout;
                if (sqlite && conn is SqliteConnection sqliteConn)
                    guard = SqliteReadGuard.Install(sqliteConn, TimeSpan.FromSeconds(timeout), ct);
                await using var reader = await cmd.ExecuteReaderAsync(ct);

                var columns = Columns(reader);
                var rows = new List<List<object?>>();
                var truncated = false;
                while (await reader.ReadAsync(ct))
                {
                    if (rows.Count == maxRows)
                    {
                        truncated = true;
                        break;
                    }
                    var row = new List<object?>(reader.FieldCount);
                    for (var i = 0; i < reader.FieldCount; i++)
                        row.Add(reader.IsDBNull(i) ? null : Shorten(ToJsonValue(reader.GetValue(i)), maxText));
                    rows.Add(row);
                }
                return new DashboardDataDto { Columns = columns, Rows = rows, Truncated = truncated };
            }
            catch (DbException) when (guard?.Problem is { } refused)
            {
                // SQLite refused the statement (authorizer) or stopped it (time, cancel): say why in words.
                throw new DashboardException(DashboardErrorKind.BadRequest, refused);
            }
            finally
            {
                guard?.Dispose();
                await tx.RollbackAsync(CancellationToken.None);
            }
        }, ct);
    }

    private static object? Shorten(object? value, int? maxLength) =>
        value is string text && maxLength is { } max && text.Length > max ? text[..max] + "…" : value;

    /// <summary>The tables a query may read in <paramref name="database"/> (dbo only, minus the
    /// <see cref="DashboardSqlValidator.DeniedTables"/>), with their columns, A→Z.</summary>
    public async Task<DashboardSqlSchemaDto> SchemaAsync(string? database, CancellationToken ct) =>
        await WithConnectionAsync(Target(database), async conn =>
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandTimeout = TimeoutSeconds;
            cmd.CommandText = conn.GetType().Name.Contains("Sqlite", StringComparison.Ordinal)
                ? "SELECT m.name, p.name, p.type FROM sqlite_master m JOIN pragma_table_info(m.name) p " +
                  "WHERE m.type = 'table' AND m.name NOT LIKE 'sqlite_%' ORDER BY m.name, p.cid"
                : "SELECT TABLE_NAME, COLUMN_NAME, DATA_TYPE FROM INFORMATION_SCHEMA.COLUMNS " +
                  "WHERE TABLE_SCHEMA = 'dbo' ORDER BY TABLE_NAME, ORDINAL_POSITION";
            var tables = new List<DashboardSqlTableDto>();
            await using var reader = await cmd.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                var table = reader.GetString(0);
                if (DashboardSqlValidator.DeniedTables.Contains(table) || table.StartsWith("__", StringComparison.Ordinal))
                    continue;
                if (tables.Count == 0 || tables[^1].Name != table)
                    tables.Add(new DashboardSqlTableDto(table, []));
                tables[^1].Columns.Add(new DashboardSqlColumnDto(reader.GetString(1), reader.IsDBNull(2) ? "" : reader.GetString(2)));
            }
            return new DashboardSqlSchemaDto(tables.OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase).ToList());
        }, ct);

    private static async Task<T> WithConnectionAsync<T>(DashboardSqlTarget target, Func<DbConnection, Task<T>> work, CancellationToken ct)
    {
        var conn = target.Connect();
        var owned = conn.State != ConnectionState.Open;
        try
        {
            if (owned)
                await conn.OpenAsync(ct);
            return await work(conn);
        }
        catch (DbException ex)
        {
            throw new DashboardException(DashboardErrorKind.BadRequest, ex.Message);
        }
        catch (InvalidOperationException ex) when (ex.InnerException is DbException inner)
        {
            throw new DashboardException(DashboardErrorKind.BadRequest, inner.Message);
        }
        finally
        {
            if (owned)
                await conn.DisposeAsync();
        }
    }

    /// <summary>The result's columns: unnamed ones become Column1…, repeated names get a _2, _3 suffix.</summary>
    private static List<DashboardColumnDto> Columns(DbDataReader reader)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var columns = new List<DashboardColumnDto>(reader.FieldCount);
        for (var i = 0; i < reader.FieldCount; i++)
        {
            var name = reader.GetName(i);
            if (string.IsNullOrWhiteSpace(name))
                name = $"Column{i + 1}";
            var key = name;
            for (var n = 2; !used.Add(key); n++)
                key = $"{name}_{n}";
            columns.Add(new DashboardColumnDto(key, KindOf(reader, i)));
        }
        return columns;
    }

    private static string KindOf(DbDataReader reader, int i)
    {
        var dataType = SafeDataTypeName(reader, i);
        if (dataType is "money" or "smallmoney")
            return "money";
        var type = Nullable.GetUnderlyingType(reader.GetFieldType(i)) ?? reader.GetFieldType(i);
        if (type == typeof(bool))
            return "bool";
        if (type == typeof(DateTime) || type == typeof(DateTimeOffset) || type == typeof(DateOnly))
            return "date";
        if (type == typeof(byte) || type == typeof(short) || type == typeof(int) || type == typeof(long)
            || type == typeof(decimal) || type == typeof(double) || type == typeof(float))
            return "number";
        return "text";
    }

    private static string SafeDataTypeName(DbDataReader reader, int i)
    {
        try { return reader.GetDataTypeName(i).ToLowerInvariant(); }
        catch (Exception) { return ""; }
    }

    /// <summary>A value as something the JSON writer can send: binary as short hex, non-finite floats as
    /// null, and anything unusual (Guid, TimeSpan, spatial…) as its text.</summary>
    internal static object? ToJsonValue(object value) => value switch
    {
        string or bool or int or long or short or byte or decimal => value,
        double d => double.IsFinite(d) ? d : null,
        float f => float.IsFinite(f) ? f : null,
        DateTime dt => dt,
        DateTimeOffset dto => dto,
        DateOnly date => date.ToString("yyyy-MM-dd"),
        byte[] bytes => "0x" + Convert.ToHexString(bytes, 0, Math.Min(bytes.Length, MaxBinaryBytes))
                        + (bytes.Length > MaxBinaryBytes ? "…" : ""),
        _ => value.ToString(),
    };
}
