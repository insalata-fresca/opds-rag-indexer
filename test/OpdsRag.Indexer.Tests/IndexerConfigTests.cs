// ---------------------------------------------------------------------------
// IndexerConfigTests - fail-closed config: a valid value binds; an unset var
// takes the default; a non-numeric / out-of-range value throws naming the
// offending env var; a bad boolean cap throws.
// ---------------------------------------------------------------------------

using OpdsRag.Indexer;
using Xunit;

namespace OpdsRag.Indexer.Tests;

/// <summary>
/// Pins <see cref="IndexerConfig"/>. These mutate process env, so they run
/// serially in the "indexer-env" collection. The matrix proves the fail-closed
/// contract on every knob (default when unset, accept in-range, THROW naming the
/// var on garbage / floor-violation / ceiling-violation).
/// </summary>
[Collection("indexer-env")]
public sealed class IndexerConfigTests : IDisposable
{
    private static readonly string[] Vars =
    {
        "INDEXER_RESCAN_INTERVAL_MIN",
        "INDEXER_EMBED_IDLE_SEC", "INDEXER_EMBED_THROTTLE_MS",
        "INDEXER_HEALTH_PORT", "EMBED_MAX_TOKENS", "EMBED_DIM",
        "INDEXER_OPDS_DOWNLOAD_THROTTLE_MS",
        "INDEXER_CAP_INDEX", "INDEXER_CAP_SEARCH_MCP", "INDEXER_CAP_SEARCH_HTTP",
        "INDEXER_SEARCH_TOKEN",
    };

    public IndexerConfigTests() => ClearAll();
    public void Dispose() => ClearAll();
    private static void ClearAll() { foreach (var v in Vars) Environment.SetEnvironmentVariable(v, null); }

    // -- defaults (unset) -----------------------------------------------------

    [Fact]
    public void Defaults_AreTakenWhenUnset()
    {
        Assert.Equal(IndexerConfig.DefaultRescanIntervalMin, IndexerConfig.RescanIntervalMin());
        Assert.Equal(IndexerConfig.DefaultEmbedIdleSec, IndexerConfig.EmbedIdleSec());
        Assert.Equal(IndexerConfig.DefaultEmbedThrottleMs, IndexerConfig.EmbedThrottleMs());
        Assert.Equal(IndexerConfig.DefaultHealthPort, IndexerConfig.HealthPort());
        Assert.Equal(IndexerConfig.DefaultEmbedMaxTokens, IndexerConfig.EmbedMaxTokens());
        Assert.Equal(IndexerConfig.DefaultEmbedDim, IndexerConfig.EmbedDim());
        Assert.Equal(IndexerConfig.DefaultOpdsDownloadThrottleMs, IndexerConfig.OpdsDownloadThrottleMs());
    }

    // -- valid in-range value binds -------------------------------------------

    [Fact]
    public void InRangeValue_Binds()
    {
        Environment.SetEnvironmentVariable("INDEXER_RESCAN_INTERVAL_MIN", "42");
        Assert.Equal(42, IndexerConfig.RescanIntervalMin());

        Environment.SetEnvironmentVariable("INDEXER_HEALTH_PORT", "9109");
        Assert.Equal(9109, IndexerConfig.HealthPort());
    }

    // -- fail-closed: garbage / out-of-range throws naming the var ------------

    [Theory]
    [InlineData("INDEXER_HEALTH_PORT", "not-a-number")]
    [InlineData("INDEXER_HEALTH_PORT", "0")]         // below floor
    [InlineData("INDEXER_HEALTH_PORT", "70000")]     // above ceiling
    [InlineData("INDEXER_RESCAN_INTERVAL_MIN", "1")] // below floor (min 5)
    [InlineData("EMBED_DIM", "-1")]
    public void GarbageOrOutOfRange_Throws_NamingTheVar(string var, string value)
    {
        Environment.SetEnvironmentVariable(var, value);
        var ex = Assert.Throws<InvalidOperationException>(() => Read(var));
        Assert.Contains(var, ex.Message);
    }

    private static int Read(string var) => var switch
    {
        "INDEXER_HEALTH_PORT" => IndexerConfig.HealthPort(),
        "INDEXER_RESCAN_INTERVAL_MIN" => IndexerConfig.RescanIntervalMin(),
        "EMBED_DIM" => IndexerConfig.EmbedDim(),
        _ => throw new ArgumentOutOfRangeException(nameof(var)),
    };

    // -- capability flags -----------------------------------------------------

    [Fact]
    public void CapFlags_DefaultOn_WhenUnset()
    {
        Assert.True(IndexerConfig.CapIndex());
        Assert.True(IndexerConfig.CapSearchMcp());
        Assert.True(IndexerConfig.CapSearchHttp());
    }

    [Theory]
    [InlineData("0", false)]
    [InlineData("false", false)]
    [InlineData("FALSE", false)]
    [InlineData("1", true)]
    [InlineData("true", true)]
    public void CapFlag_ParsesTruthyFalsy(string raw, bool expected)
    {
        Environment.SetEnvironmentVariable("INDEXER_CAP_SEARCH_MCP", raw);
        Assert.Equal(expected, IndexerConfig.CapSearchMcp());
    }

    [Fact]
    public void CapFlag_GarbageValue_Throws_NamingTheVar()
    {
        Environment.SetEnvironmentVariable("INDEXER_CAP_INDEX", "maybe");
        var ex = Assert.Throws<InvalidOperationException>(() => IndexerConfig.CapIndex());
        Assert.Contains("INDEXER_CAP_INDEX", ex.Message);
    }

    // -- search token ---------------------------------------------------------

    [Fact]
    public void SearchToken_NullWhenUnset_ValueWhenSet()
    {
        Assert.Null(IndexerConfig.SearchToken());
        Environment.SetEnvironmentVariable("INDEXER_SEARCH_TOKEN", "s3cret");
        Assert.Equal("s3cret", IndexerConfig.SearchToken());
    }
}
