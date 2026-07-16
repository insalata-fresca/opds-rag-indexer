// ---------------------------------------------------------------------------
// IndexerValidationTests - the fail-fast input-validation surface. Every method
// returns null when valid else a human-readable reason; none throw.
// ---------------------------------------------------------------------------

using OpdsRag.Indexer;
using Xunit;

namespace OpdsRag.Indexer.Tests;

/// <summary>
/// Pins <see cref="IndexerValidation"/>: each Validate* method is a pure guard
/// (null = ok, else a reason; never throws). NUL is written with the C# escape
/// <c>\0</c>, never a literal NUL byte, so this file stays plain text.
/// </summary>
public sealed class IndexerValidationTests
{
    // -- query (required) -----------------------------------------------------

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ValidateQuery_RejectsEmpty(string? q) =>
        Assert.Equal("query is required", IndexerValidation.ValidateQuery(q));

    [Fact]
    public void ValidateQuery_AcceptsAReasonableQuery() =>
        Assert.Null(IndexerValidation.ValidateQuery("hybrid search \"exact phrase\" OR fallback"));

    [Fact]
    public void ValidateQuery_RejectsOverLength()
    {
        var big = new string('x', IndexerValidation.MaxQueryLength + 1);
        Assert.Contains("too long", IndexerValidation.ValidateQuery(big));
    }

    [Theory]
    [InlineData("bad\0nul")]
    [InlineData("bad\nnewline")]
    [InlineData("tab\tinside")]
    public void ValidateQuery_RejectsControlChars(string q) =>
        Assert.Contains("control characters", IndexerValidation.ValidateQuery(q));

    // -- source / scope filter token ------------------------------------------

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("books")]
    public void ValidateFilterToken_AllowsAbsentOrPlain(string? v) =>
        Assert.Null(IndexerValidation.ValidateFilterToken("source", v));

    [Fact]
    public void ValidateFilterToken_RejectsOverLength_NamingTheParam()
    {
        var big = new string('a', IndexerValidation.MaxFilterLength + 1);
        var err = IndexerValidation.ValidateFilterToken("source", big);
        Assert.Contains("source", err);
        Assert.Contains("too long", err);
    }

    [Fact]
    public void ValidateFilterToken_RejectsControlChars_NamingTheParam() =>
        Assert.Contains("scope", IndexerValidation.ValidateFilterToken("scope", "a\nb"));

    // -- kind (closed set) ----------------------------------------------------

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("book_chunk")]
    public void ValidateKind_AcceptsAbsentOrKnown(string? kind) =>
        Assert.Null(IndexerValidation.ValidateKind(kind));

    [Theory]
    [InlineData("bogus")]
    [InlineData("Book_Chunk")]  // case-sensitive: kinds are lowercase
    [InlineData("chunk")]
    public void ValidateKind_RejectsUnknown(string kind) =>
        Assert.Contains("not one of", IndexerValidation.ValidateKind(kind));

    // -- limit bounds ---------------------------------------------------------

    [Theory]
    [InlineData(1)]
    [InlineData(10)]
    [InlineData(30)]
    public void ValidateLimit_AcceptsInRange(int n) =>
        Assert.Null(IndexerValidation.ValidateLimit(n));

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void ValidateLimit_RejectsNonPositive(int n) =>
        Assert.Contains("positive", IndexerValidation.ValidateLimit(n));

    [Fact]
    public void ValidateLimit_RejectsAbsurd() =>
        Assert.Contains("exceeds max", IndexerValidation.ValidateLimit(IndexerValidation.MaxLimit + 1));
}
