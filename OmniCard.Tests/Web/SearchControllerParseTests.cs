using OmniCard.Api.Contracts;
using OmniCard.Tests.Services.Collection;
using OmniCard.Web.Api.Controllers;

namespace OmniCard.Tests.Web;

/// <summary>The query builder reads search text back through the search's own parser.</summary>
public class SearchControllerParseTests
{
    private static SearchParseResultDto Parse(string query, string? context = null, string game = "FinalFantasy") =>
        new SearchController([new FakeFfService()], null!).Parse(new SearchParseRequest(game, context, query)).Value!;

    [Fact]
    public void Parse_Empty_ReturnsNoTree()
    {
        var result = Parse("  ");
        Assert.Null(result.Tree);
        Assert.Empty(result.Issues);
    }

    [Fact]
    public void Parse_ResolvesGameAliasesAndOperators()
    {
        var tree = Parse("e:f -r>=rare bolt").Tree!;
        Assert.Equal("and", tree.Kind);
        Assert.Collection(tree.Children!,
            n => Assert.Equal(("field", "element", ":", "f", false), (n.Kind, n.Field, n.Op, n.Value, n.Negated)),
            n => Assert.Equal(("field", "rarity", ">=", "rare", true), (n.Kind, n.Field, n.Op, n.Value, n.Negated)),
            n => Assert.Equal(("field", "name", ":", "bolt", false), (n.Kind, n.Field, n.Op, n.Value, n.Negated)));
    }

    [Fact]
    public void Parse_KeepsGroupsOrAndNot()
    {
        var tree = Parse("-(set:a or set:\"b c\") not:foil").Tree!;
        Assert.Equal("and", tree.Kind);
        var not = tree.Children![0];
        Assert.Equal("not", not.Kind);
        var or = not.Children!.Single();
        Assert.Equal("or", or.Kind);
        Assert.Equal("b c", or.Children![1].Value);
        // not:foil is a negated is:foil.
        Assert.Equal(("is", "foil", true), (tree.Children[1].Field, tree.Children[1].Value, tree.Children[1].Negated));
    }

    [Fact]
    public void Parse_RuleContext_ReturnsValidatorIssues()
    {
        Assert.Contains(Parse("loc:binder", "tagRule").Issues, i => i.Contains("location"));
        Assert.Empty(Parse("loc:binder").Issues);
        Assert.Empty(Parse("tag:x", "scanValidation").Issues);
    }

    [Fact]
    public void Parse_TooLong_IsRejected()
    {
        var result = new SearchController([new FakeFfService()], null!)
            .Parse(new SearchParseRequest("FinalFantasy", null, new string('a', SearchController.MaxQueryLength + 1)));
        Assert.IsType<Microsoft.AspNetCore.Mvc.BadRequestObjectResult>(result.Result);
    }
}
