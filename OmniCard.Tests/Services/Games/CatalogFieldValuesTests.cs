using OmniCard.CardMatching.Search;

namespace OmniCard.Tests.Services.Games;

/// <summary>Query-builder value suggestions drawn from a catalog field.</summary>
public class CatalogFieldValuesTests
{
    [Fact]
    public void Distinct_SplitsMultiValueCells_DedupesIgnoringCase_Alphabetical()
    {
        var values = CatalogFieldValues.Distinct(["Straw Hat Crew/Supernovas", "supernovas", null, " ", "Navy; Straw Hat Crew"]);
        Assert.Equal(["Navy", "Straw Hat Crew", "Supernovas"], values);
    }

    [Fact]
    public void Distinct_FreeText_GivesNoSuggestions()
    {
        var sentences = Enumerable.Range(0, CatalogFieldValues.FreeTextThreshold + 1).Select(i => $"value {i}");
        Assert.Empty(CatalogFieldValues.Distinct(sentences));
    }

    [Fact]
    public void Suggestable_OnlyGameTextFieldsWithoutFixedChoices()
    {
        var text = new SearchFieldDefinition { Canonical = "stage", Kind = SearchFieldKind.GameSpecific };
        Assert.True(CatalogFieldValues.Suggestable(text));
        Assert.False(CatalogFieldValues.Suggestable(text with { Choices = ["a"] }));
        Assert.False(CatalogFieldValues.Suggestable(text with { SupportedOps = [ComparisonOp.LessThan] }));
        Assert.False(CatalogFieldValues.Suggestable(text with { Kind = SearchFieldKind.Core }));
    }
}
