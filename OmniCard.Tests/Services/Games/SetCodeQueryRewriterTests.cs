using OmniCard.CardMatching.Search;

namespace OmniCard.Tests.Services.Games;

/// <summary>Stored searches follow a set's new code: a rename swaps it, a split widens the search to both
/// codes so it still matches exactly what it did.</summary>
public class SetCodeQueryRewriterTests
{
    [Theory]
    [InlineData("set:28 t:forward", "set:27 t:forward")]
    [InlineData("-set:28", "-set:27")]
    [InlineData("e=28 or s:29", "e=27 or s:29")]
    [InlineData("(set!=28)", "(set!=27)")]
    [InlineData("SET:\"28\"", "SET:27")]
    public void Rename_SwapsTheCode(string query, string expected) =>
        Assert.Equal(expected, SetCodeQueryRewriter.Rewrite(query, "28", "27", split: false));

    [Theory]
    [InlineData("set:28 cost>=5", "(set:28 or set:27) cost>=5")]
    [InlineData("-set:28 -set:29", "-set:28 -set:27 -set:29")]
    [InlineData("set!=28", "set!=28 set!=27")]
    [InlineData("-set!=28", "-(set!=28 set!=27)")]
    [InlineData("(e:28 or e:29)", "((e:28 or e:27) or e:29)")]
    public void Split_WidensToBothCodes(string query, string expected) =>
        Assert.Equal(expected, SetCodeQueryRewriter.Rewrite(query, "28", "27", split: true));

    [Theory]
    [InlineData("set:280")]
    [InlineData("name:\"set:28\"")]
    [InlineData("offset:28")]
    [InlineData("cn:28-001")]
    [InlineData("")]
    public void LeavesEverythingElse(string query) =>
        Assert.Null(SetCodeQueryRewriter.Rewrite(query, "28", "27", split: true));

    [Fact]
    public void QuotesANewCodeWithSpaces() =>
        Assert.Equal("set:\"OP 27\"", SetCodeQueryRewriter.Rewrite("set:28", "28", "OP 27", split: false));
}
