namespace OmniCard.CardMatching.Search;

/// <summary>
/// Where a search field's data lives, which decides how it is filtered.
/// </summary>
public enum SearchFieldKind
{
    /// <summary>Maps to a column on <c>CollectionCard</c> and is filterable in SQL by the shared
    /// <c>CollectionQueryBuilder</c> (name/set/cn/rarity/color/type/condition/location).</summary>
    Core,

    /// <summary>Only exists in the per-game catalog DB (Element, Cost, HP, ATK…). Collection
    /// filtering must go through the game service's id-resolution path (<see cref="IGameFieldResolver"/>).</summary>
    GameSpecific,

    /// <summary>Lives outside both and is handled by a dedicated builder (tag/is/foil/price/date).</summary>
    Special,
}

/// <summary>
/// What kind of value a field takes — drives the query builder's value editor (a set picker, a date
/// picker, a fixed list…). The parser doesn't use it.
/// </summary>
public enum SearchValueKind
{
    Text,
    Number,
    Money,
    Date,
    /// <summary>One of <see cref="SearchFieldDefinition.Choices"/> (or the value aliases' targets).</summary>
    Choice,
    /// <summary>An <c>is:</c> flag.</summary>
    Flag,
    Boolean,
    Set,
    Rarity,
    Color,
    Condition,
    Language,
    Location,
    Tag,
    /// <summary>A site name (a home, a shop).</summary>
    Site,
}

/// <summary>
/// Declares one searchable field for a game: its canonical name, the aliases users may type
/// (e.g. <c>element</c>/<c>e</c>), optional value aliases (<c>f</c>→<c>Fire</c>), the operators it
/// supports, and UI hint text. The <see cref="SourceKey"/> tells the owning game service which
/// catalog property (or TCGCSV extendedData display name) backs the field; nothing outside the game
/// service interprets it.
/// </summary>
public sealed record SearchFieldDefinition
{
    /// <summary>Canonical field name the parser resolves aliases to (lower-case), e.g. "element".</summary>
    public required string Canonical { get; init; }

    /// <summary>All tokens (including <see cref="Canonical"/>) that resolve to this field, lower-case.</summary>
    public IReadOnlyList<string> Aliases { get; init; } = [];

    /// <summary>Case-insensitive value shorthands, e.g. {"f":"Fire","i":"Ice"}. Empty = no aliasing.</summary>
    public IReadOnlyDictionary<string, string> ValueAliases { get; init; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Operators this field accepts (drives UI hints; the resolver enforces semantics).</summary>
    public IReadOnlyList<ComparisonOp> SupportedOps { get; init; } =
        [ComparisonOp.Contains, ComparisonOp.Exact, ComparisonOp.NotEqual];

    public SearchFieldKind Kind { get; init; } = SearchFieldKind.GameSpecific;

    /// <summary>One-line human description for the syntax help popover.</summary>
    public string Description { get; init; } = "";

    /// <summary>A copy-pasteable example query for this field, e.g. "element:fire".</summary>
    public string Example { get; init; } = "";

    /// <summary>Catalog property name (column-backed games) or extendedData display name (TCGCSV blob).
    /// Consumed only by the owning game service. Null for <see cref="SearchFieldKind.Core"/>/<see cref="SearchFieldKind.Special"/>
    /// fields that the shared builders already know how to handle.</summary>
    public string? SourceKey { get; init; }

    /// <summary>Set when a card can hold several values in one cell (FFTCG Element "Earth;Fire"): the separator
    /// between them. The field then matches by entry — see <see cref="FieldOperatorEvaluator.MatchesList"/>.
    /// Null = a single value.</summary>
    public char? ListSeparator { get; init; }

    /// <summary>The value editor the query builder shows. Null = derived (see <see cref="EffectiveValueKind"/>).</summary>
    public SearchValueKind? ValueKind { get; init; }

    /// <summary>Known values for a <see cref="SearchValueKind.Choice"/> field (e.g. MTG formats). Empty = use the
    /// value aliases' targets, or suggestions from the catalog.</summary>
    public IReadOnlyList<string> Choices { get; init; } = [];

    /// <summary>The value kind: <see cref="ValueKind"/> when set; else a field with choices or value shorthands is a
    /// choice, one with ordering operators a number, anything else text.</summary>
    public SearchValueKind EffectiveValueKind =>
        ValueKind
        ?? (Choices.Count > 0 || ValueAliases.Count > 0 ? SearchValueKind.Choice
            : SupportedOps.Contains(ComparisonOp.LessThan) ? SearchValueKind.Number
            : SearchValueKind.Text);

    /// <summary>The choices a builder offers: <see cref="Choices"/>, else the value aliases' targets.</summary>
    public IReadOnlyList<string> EffectiveChoices =>
        Choices.Count > 0
            ? Choices
            : ValueAliases.Values.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
}
