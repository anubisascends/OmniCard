using System.Collections;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace OmniCard.Data.Transfer;

/// <summary>
/// Copies the store's rows from one database to another keeping every id, on any provider pair (the
/// transfer: SQLite → SQL Server; the tests: SQLite → SQLite). Foreign keys are switched off for the copy
/// so table order doesn't matter, and checked again at the end. The caller owns the transaction: on SQL
/// Server the constraint switches and <c>IDENTITY_INSERT</c> are part of it, so a failure leaves nothing.
/// </summary>
public static class StoreCopier
{
    public const int BatchSize = 1000;

    /// <summary>The tables of the store that hold rows: one root entity type per table, owned types left
    /// to their owners.</summary>
    public static IReadOnlyList<IEntityType> Tables(DbContext context) =>
        context.Model.GetEntityTypes()
            .Where(e => e.BaseType is null && !e.IsOwned() && !e.HasSharedClrType && e.FindPrimaryKey() is not null
                        && e.GetTableName() is not null)
            .OrderBy(e => e.GetTableName(), StringComparer.Ordinal)
            .ToList();

    /// <summary>Properties a no-tracking read would lose (shadow properties other than SQL Server's row
    /// version, which the target makes itself). The copy refuses a model that has any.</summary>
    public static IEnumerable<string> UncopyableProperties(DbContext context) =>
        Tables(context).SelectMany(e => e.GetProperties()
            .Where(p => p.IsShadowProperty() && !p.IsConcurrencyToken && !p.IsKey())
            .Select(p => $"{e.ClrType.Name}.{p.Name}"));

    /// <summary>Switches foreign-key checking off for <paramref name="target"/>'s tables. Call before the
    /// transaction begins on SQLite (it ignores the pragma inside one); on SQL Server it may be inside.</summary>
    public static void DisableConstraints(DbContext target)
    {
        if (target.Database.IsSqlServer())
            foreach (var table in Tables(target))
                Execute(target, $"ALTER TABLE {Quote(table)} NOCHECK CONSTRAINT ALL");
        else if (target.Database.IsSqlite())
            target.Database.ExecuteSqlRaw("PRAGMA foreign_keys = OFF");
    }

    /// <summary>Checks every foreign key again (inside the transaction) and throws if a row points nowhere.</summary>
    public static void CheckConstraints(DbContext target)
    {
        if (target.Database.IsSqlServer())
        {
            foreach (var table in Tables(target))
                Execute(target, $"ALTER TABLE {Quote(table)} WITH CHECK CHECK CONSTRAINT ALL");
        }
        else if (target.Database.IsSqlite())
        {
            var broken = target.Database.SqlQueryRaw<string>("SELECT \"table\" AS \"Value\" FROM pragma_foreign_key_check").ToList();
            if (broken.Count > 0)
                throw new TransferException(
                    $"The transfer file's data doesn't hold together ({string.Join(", ", broken.Distinct())}).");
        }
    }

    /// <summary>After the transaction, on SQLite: foreign keys back on.</summary>
    public static void EnableConstraints(DbContext target)
    {
        if (target.Database.IsSqlite())
            target.Database.ExecuteSqlRaw("PRAGMA foreign_keys = ON");
    }

    /// <summary>
    /// Copies the rows of <paramref name="entity"/> from <paramref name="source"/> to <paramref name="target"/>
    /// in batches, passing each through <paramref name="transform"/>. <paramref name="identity"/>: the
    /// target column is an identity column (SQL Server needs <c>IDENTITY_INSERT</c> to take the ids).
    /// Returns the rows copied.
    /// </summary>
    public static int CopyTable(DbContext source, TransferTargetContext target, IEntityType entity, bool identity,
        Action<object>? transform, Action<int>? copied, CancellationToken ct)
    {
        var targetEntity = target.Model.FindEntityType(entity.ClrType)
            ?? throw new InvalidOperationException($"{entity.ClrType.Name} isn't part of the target store.");
        var sqlServerIdentity = identity && target.Database.IsSqlServer();
        var table = Quote(targetEntity);
        var count = 0;
        var batch = new List<object>(BatchSize);

        void Flush()
        {
            if (batch.Count == 0)
                return;
            if (sqlServerIdentity)
                Execute(target, $"SET IDENTITY_INSERT {table} ON");
            target.AddRange(batch);
            target.SaveChanges();
            if (sqlServerIdentity)
                Execute(target, $"SET IDENTITY_INSERT {table} OFF");
            target.ChangeTracker.Clear();
            count += batch.Count;
            copied?.Invoke(batch.Count);
            batch.Clear();
        }

        foreach (var row in Rows(source, entity.ClrType))
        {
            ct.ThrowIfCancellationRequested();
            transform?.Invoke(row);
            batch.Add(row);
            if (batch.Count >= BatchSize)
                Flush();
        }
        Flush();
        return count;
    }

    /// <summary>The rows of one entity type, streamed without tracking.</summary>
    public static IEnumerable<object> Rows(DbContext context, Type clrType)
    {
        var query = (IQueryable)SetMethod.MakeGenericMethod(clrType).Invoke(context, null)!;
        var noTracking = AsNoTrackingMethod.MakeGenericMethod(clrType).Invoke(null, [query])!;
        foreach (var row in (IEnumerable)noTracking)
            yield return row;
    }

    /// <summary>How many rows one entity type has.</summary>
    public static int Count(DbContext context, Type clrType)
    {
        var query = SetMethod.MakeGenericMethod(clrType).Invoke(context, null)!;
        return (int)CountMethod.MakeGenericMethod(clrType).Invoke(null, [query])!;
    }

    /// <summary>The ids SQL Server generates itself (identity columns), from the store's own model.</summary>
    public static bool IsIdentity(IEntityType entity) =>
        entity.FindPrimaryKey() is { Properties.Count: 1 } key
        && key.Properties[0].ValueGenerated == ValueGenerated.OnAdd
        && (key.Properties[0].ClrType == typeof(int) || key.Properties[0].ClrType == typeof(long));

    /// <summary>Runs SQL built from model names (never from input).</summary>
    internal static void Execute(DbContext context, string sql) => context.Database.ExecuteSqlRaw(sql);

    public static string Quote(IEntityType entity)
    {
        var schema = entity.GetSchema();
        var table = entity.GetTableName()!;
        return schema is null ? $"[{table}]" : $"[{schema}].[{table}]";
    }

    private static readonly System.Reflection.MethodInfo SetMethod = typeof(DbContext).GetMethods()
        .Single(m => m.Name == nameof(DbContext.Set) && m.IsGenericMethodDefinition && m.GetParameters().Length == 0);

    private static readonly System.Reflection.MethodInfo AsNoTrackingMethod =
        typeof(EntityFrameworkQueryableExtensions).GetMethod(nameof(EntityFrameworkQueryableExtensions.AsNoTracking))!;

    private static readonly System.Reflection.MethodInfo CountMethod = typeof(Queryable).GetMethods()
        .Single(m => m.Name == nameof(Queryable.Count) && m.GetParameters().Length == 1);
}
