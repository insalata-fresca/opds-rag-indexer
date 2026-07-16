// ---------------------------------------------------------------------------
// IndexerCapabilitiesTests - pins the composition decision Program.cs acts on:
//   (a) defaults ON -> Poll worker + both read tools;
//   (b) search.mcp=false -> IndexTools ABSENT from the MCP tool-type list;
//   (c) index=false -> no worker shape.
// The point is that a DISABLED capability contributes NOTHING (not merely an
// unreachable tool / a dormant worker).
// ---------------------------------------------------------------------------

using OpdsRag.Indexer;
using Xunit;

namespace OpdsRag.Indexer.Tests;

public sealed class IndexerCapabilitiesTests
{
    [Fact]
    public void Defaults_SelectPollWorker_AndBothReadTools()
    {
        var caps = new IndexerCapabilities(index: true, searchMcp: true, searchHttp: true);
        Assert.Equal(IndexWorkerShape.Poll, caps.WorkerShape);
        Assert.Equal(new[] { typeof(IndexTools) }, caps.McpToolTypes());
    }

    [Fact]
    public void SearchMcpDisabled_ExcludesIndexToolsFromMcpSurface()
    {
        var caps = new IndexerCapabilities(index: true, searchMcp: false, searchHttp: true);
        Assert.Empty(caps.McpToolTypes());
        Assert.DoesNotContain(typeof(IndexTools), caps.McpToolTypes());
    }

    [Fact]
    public void IndexDisabled_SelectsNoWorkerShape()
    {
        var caps = new IndexerCapabilities(index: false, searchMcp: true, searchHttp: true);
        Assert.Equal(IndexWorkerShape.None, caps.WorkerShape);
    }

    [Fact]
    public void IndexEnabled_SelectsPollWorkerShape()
    {
        var caps = new IndexerCapabilities(index: true, searchMcp: false, searchHttp: false);
        Assert.Equal(IndexWorkerShape.Poll, caps.WorkerShape);
    }

    [Fact]
    public void AllCapabilitiesDisabled_EmptyToolListAndNoWorker()
    {
        var caps = new IndexerCapabilities(index: false, searchMcp: false, searchHttp: false);
        Assert.Empty(caps.McpToolTypes());
        Assert.Equal(IndexWorkerShape.None, caps.WorkerShape);
    }

    [Fact]
    public void FromEnvironment_Defaults_AllOn()
    {
        var prevI = Environment.GetEnvironmentVariable("INDEXER_CAP_INDEX");
        var prevM = Environment.GetEnvironmentVariable("INDEXER_CAP_SEARCH_MCP");
        var prevH = Environment.GetEnvironmentVariable("INDEXER_CAP_SEARCH_HTTP");
        try
        {
            Environment.SetEnvironmentVariable("INDEXER_CAP_INDEX", null);
            Environment.SetEnvironmentVariable("INDEXER_CAP_SEARCH_MCP", null);
            Environment.SetEnvironmentVariable("INDEXER_CAP_SEARCH_HTTP", null);

            var caps = IndexerCapabilities.FromEnvironment();
            Assert.True(caps.Index);
            Assert.True(caps.SearchMcp);
            Assert.True(caps.SearchHttp);
            Assert.Equal(IndexWorkerShape.Poll, caps.WorkerShape);
        }
        finally
        {
            Environment.SetEnvironmentVariable("INDEXER_CAP_INDEX", prevI);
            Environment.SetEnvironmentVariable("INDEXER_CAP_SEARCH_MCP", prevM);
            Environment.SetEnvironmentVariable("INDEXER_CAP_SEARCH_HTTP", prevH);
        }
    }
}
