using OmniCard.Web.Api.Controllers;
using OmniCard.Tests.Services.Collection;

namespace OmniCard.Tests.Web;

public class MetaControllerSearchFieldsTests
{
    private static MetaController Create() =>
        new([new FakeFfService()]);

    [Fact]
    public void SearchFields_ForGame_IncludesGameSpecificField()
    {
        var result = Create().SearchFields("FinalFantasy");
        var dto = result.Value;
        Assert.NotNull(dto);
        Assert.Equal("FinalFantasy", dto!.Game);

        var element = dto.Fields.SingleOrDefault(f => f.Canonical == "element");
        Assert.NotNull(element);
        Assert.Contains("e", element!.Aliases);
        Assert.Contains("f=Fire", element.ValueAliases);
        Assert.Equal("game", element.Kind);

        // Core fields are inherited too.
        Assert.Contains(dto.Fields, f => f.Canonical == "set");
    }

    [Fact]
    public void SearchFields_NoGame_ReturnsCoreSchema()
    {
        var dto = Create().SearchFields(null).Value;
        Assert.NotNull(dto);
        Assert.Equal("all", dto!.Game);
        Assert.Contains(dto.Fields, f => f.Canonical == "name");
        Assert.DoesNotContain(dto.Fields, f => f.Canonical == "element");
    }

    [Fact]
    public void SearchFields_DescribeOperatorsValueKindsAndChoices()
    {
        var dto = Create().SearchFields("FinalFantasy").Value!;
        var price = dto.Fields.Single(f => f.Canonical == "price");
        Assert.Equal("money", price.ValueKind);
        Assert.Contains(">=", price.Ops);
        Assert.Equal("date", dto.Fields.Single(f => f.Canonical == "date").ValueKind);
        Assert.Equal("set", dto.Fields.Single(f => f.Canonical == "set").ValueKind);
        var condition = dto.Fields.Single(f => f.Canonical == "condition");
        Assert.Equal(["NM", "LP", "MP", "HP", "DMG"], condition.Choices);
        // A field with value shorthands is a pick list of their targets.
        var element = dto.Fields.Single(f => f.Canonical == "element");
        Assert.Equal("choice", element.ValueKind);
        Assert.Contains("Fire", element.Choices);
        Assert.Equal("collection", dto.Context);
        Assert.False(dto.Strict);
        Assert.Contains("buylist", dto.Fields.Single(f => f.Canonical == "is").Choices);
    }

    [Fact]
    public void SearchFields_TagRuleContext_LeavesOutWhatRulesCantUse()
    {
        var dto = Create().SearchFields("FinalFantasy", "tagRule").Value!;
        Assert.True(dto.Strict);
        Assert.Equal("tagRule", dto.Context);
        foreach (var banned in new[] { "location", "lane", "tag", "price", "date" })
            Assert.DoesNotContain(dto.Fields, f => f.Canonical == banned);
        Assert.Equal(["foil", "nonfoil"], dto.Fields.Single(f => f.Canonical == "is").Choices);
    }

    [Fact]
    public void SearchFields_ScanValidationContext_KeepsTags()
    {
        var dto = Create().SearchFields("FinalFantasy", "scanValidation").Value!;
        Assert.Contains(dto.Fields, f => f.Canonical == "tag");
        Assert.DoesNotContain(dto.Fields, f => f.Canonical == "location");
    }

    [Fact]
    public void SearchFields_ListingsContext_AddsTopLevelChannelAndStatus()
    {
        var dto = Create().SearchFields(null, "listings").Value!;
        var channel = dto.Fields.Single(f => f.Canonical == "channel");
        Assert.True(channel.TopLevelOnly);
        Assert.Contains("ebay", channel.Choices);
        Assert.Equal([":"], channel.Ops);
        Assert.Contains("picked", dto.Fields.Single(f => f.Canonical == "status").Choices);
    }

    [Fact]
    public void SearchFields_CatalogContext_HasNoCopyFields()
    {
        var dto = Create().SearchFields("FinalFantasy", "catalog").Value!;
        foreach (var copyField in new[] { "location", "lane", "tag", "price", "date", "condition", "foil", "is" })
            Assert.DoesNotContain(dto.Fields, f => f.Canonical == copyField);
        Assert.Contains(dto.Fields, f => f.Canonical == "element");
    }
}
