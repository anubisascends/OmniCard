using Microsoft.Data.Sqlite;
using SQLitePCL;

namespace OmniCard.Web.Services.Dashboard;

/// <summary>
/// While installed, SQLite's own authorizer lets a statement on <paramref name="connection"/> only read:
/// <c>SELECT</c>, recursive CTEs, reading columns (never of the
/// <see cref="DashboardSqlValidator.DeniedTables"/>), built-in functions (never <c>load_extension</c>) and a few
/// schema pragma functions (<c>pragma_table_info</c>…). Anything else (writing, DDL, <c>ATTACH</c>,
/// transactions, other pragmas) fails to prepare, whatever text got past <see cref="SqliteQueryValidator"/>.
/// The authorizer is checked when a statement is prepared, so install it after beginning the transaction and
/// dispose it before rolling back. <see cref="Problem"/> says why the last statement was refused.
///
/// <para>It also stops a statement that runs past its time or whose request was cancelled (SQLite's progress
/// handler): Microsoft.Data.Sqlite's command timeout only limits waiting for a lock, not running.</para>
/// </summary>
public sealed class SqliteReadGuard : IDisposable
{
    private static readonly HashSet<string> DeniedFunctions = new(StringComparer.OrdinalIgnoreCase)
    {
        "load_extension", "fts3_tokenizer", "writefile", "readfile", "edit",
    };

    /// <summary>Pragmas that only describe the schema, usable as table functions (<c>pragma_table_info('Lots')</c>).</summary>
    private static readonly HashSet<string> ReadPragmas = new(StringComparer.OrdinalIgnoreCase)
    {
        "table_info", "table_xinfo", "table_list", "index_list", "index_info", "index_xinfo", "foreign_key_list",
        "collation_list", "function_list",
    };

    /// <summary>Virtual machine steps between two looks at the clock.</summary>
    private const int ProgressSteps = 10_000;

    private readonly sqlite3 _db;
    // Kept in fields: SQLite holds only native pointers to the callbacks.
    private readonly strdelegate_authorizer _callback;
    private readonly delegate_progress? _progress;
    private readonly long _deadline;
    private readonly CancellationToken _ct;
    private readonly TimeSpan? _timeout;

    public string? Problem { get; private set; }

    private SqliteReadGuard(SqliteConnection connection, TimeSpan? timeout, CancellationToken ct)
    {
        _db = connection.Handle ?? throw new InvalidOperationException("The connection isn't open.");
        _callback = Authorize;
        raw.sqlite3_set_authorizer(_db, _callback, null);
        if (timeout is not null || ct.CanBeCanceled)
        {
            _timeout = timeout;
            _ct = ct;
            _deadline = timeout is { } t ? Environment.TickCount64 + (long)t.TotalMilliseconds : long.MaxValue;
            _progress = Progress;
            raw.sqlite3_progress_handler(_db, ProgressSteps, _progress, null);
        }
    }

    /// <summary>Puts the guard on <paramref name="connection"/>; with a <paramref name="timeout"/> or a cancellable
    /// <paramref name="ct"/>, a statement still running past either is interrupted.</summary>
    public static SqliteReadGuard Install(SqliteConnection connection, TimeSpan? timeout = null, CancellationToken ct = default) =>
        new(connection, timeout, ct);

    public void Dispose()
    {
        raw.sqlite3_set_authorizer(_db, (strdelegate_authorizer)null!, null);
        if (_progress is not null)
            raw.sqlite3_progress_handler(_db, 0, null!, null);
    }

    private int Progress(object userData)
    {
        if (_ct.IsCancellationRequested)
        {
            Problem ??= "The query was cancelled.";
            return 1;
        }
        if (Environment.TickCount64 > _deadline)
        {
            Problem ??= $"The query ran past its {_timeout!.Value.TotalSeconds:0}-second limit and was stopped.";
            return 1;
        }
        return 0;
    }

    private int Authorize(object userData, int action, string param0, string param1, string dbName, string trigger)
    {
        switch (action)
        {
            case raw.SQLITE_SELECT:
            case raw.SQLITE_RECURSIVE:
                return raw.SQLITE_OK;
            case raw.SQLITE_READ:
                if (param0 is not null && DashboardSqlValidator.DeniedTables.Contains(param0))
                    return Deny($"The {param0} table can't be queried: it holds sign-in secrets.");
                return raw.SQLITE_OK;
            case raw.SQLITE_FUNCTION:
                return param1 is not null && DeniedFunctions.Contains(param1)
                    ? Deny($"The function {param1}() isn't allowed.")
                    : raw.SQLITE_OK;
            case raw.SQLITE_PRAGMA:
                return param0 is not null && ReadPragmas.Contains(param0)
                    ? raw.SQLITE_OK
                    : Deny($"PRAGMA {param0} isn't allowed.");
            default:
                return Deny("Only reading is allowed: reports and widgets can't change the database.");
        }
    }

    private int Deny(string problem)
    {
        Problem ??= problem;
        return raw.SQLITE_DENY;
    }
}
