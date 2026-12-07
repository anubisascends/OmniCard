using System.Linq.Expressions;
using System.Reflection;

namespace OmniCard.CardMatching.Search;

/// <summary>
/// Puts a search value into a hand-built expression tree so EF sends it as a SQL <b>parameter</b>.
/// <para>
/// <c>Expression.Constant(value)</c> is inlined into the SQL text (<c>LIKE N'%bolt%'</c>), so every
/// distinct search is a brand-new statement: SQL Server compiles and caches a single-use ad-hoc plan for
/// it, and EF compiles and caches another query in the web process. Reading the value through a member of
/// a captured object (the shape a C# closure produces) makes EF lift it into a parameter instead, so a
/// search's plan is reused whatever was typed. The tree still runs unchanged as LINQ-to-objects.
/// </para>
/// Use it for anything that comes from the user (text, numbers, dates, set codes). Values that can only
/// be one of a few fixed things (true/false/null, a game enum, fixed buckets) may stay constants.
/// </summary>
public static class QueryValue
{
    private static readonly MethodInfo OfMethod =
        typeof(QueryValue).GetMethod(nameof(Of), 1, [Type.MakeGenericMethodParameter(0)])!;

    /// <summary>An expression that reads <paramref name="value"/> as a query parameter of type <typeparamref name="T"/>.</summary>
    public static Expression Of<T>(T value) =>
        Expression.Field(Expression.Constant(new Box<T>(value)), nameof(Box<T>.Value));

    /// <summary>As <see cref="Of{T}(T)"/> for a type known only at run time (e.g. a nullable column's type).</summary>
    public static Expression Of(object? value, Type type) =>
        (Expression)OfMethod.MakeGenericMethod(type).Invoke(null, [value])!;

    private sealed class Box<T>(T value)
    {
        public readonly T Value = value;
    }
}
