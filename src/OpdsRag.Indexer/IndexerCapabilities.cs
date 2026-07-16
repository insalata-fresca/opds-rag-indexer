// ---------------------------------------------------------------------------
// IndexerCapabilities - pure composition-decision helper for Program.cs.
// Turns the three INDEXER_CAP_* flags into the concrete "what gets constructed"
// decisions (whether the poll worker runs, whether the /search route or the MCP
// tools get registered), so the composition logic is unit-testable without
// spinning up ASP.NET Core, Postgres, or ONNX.
//
// This type makes NO DI calls itself — Program.cs reads its properties and
// performs the actual builder.Services.Add* / route registration.
// ---------------------------------------------------------------------------

namespace OpdsRag.Indexer;

/// <summary>Which "index" worker shape (if any) Program.cs should register.</summary>
public enum IndexWorkerShape
{
    /// <summary>The index capability is disabled — no worker, no scan loop.</summary>
    None,
    /// <summary>index=true: the poll-only <see cref="PollIndexWorker"/>.</summary>
    Poll,
}

/// <summary>
/// Resolves the three <c>INDEXER_CAP_*</c> flags (via <see cref="IndexerConfig"/>)
/// into the concrete composition the process must build. Constructed once at
/// startup; every property is a plain bool/enum so a test can assert the
/// composition WITHOUT touching DI, ASP.NET Core, Postgres, or ONNX.
/// </summary>
public sealed class IndexerCapabilities
{
    public bool Index { get; }
    public bool SearchMcp { get; }
    public bool SearchHttp { get; }

    public IndexerCapabilities(bool index, bool searchMcp, bool searchHttp)
    {
        Index = index;
        SearchMcp = searchMcp;
        SearchHttp = searchHttp;
    }

    /// <summary>Read the composition from the process environment (via
    /// <see cref="IndexerConfig"/>'s fail-closed readers).</summary>
    public static IndexerCapabilities FromEnvironment() => new(
        index: IndexerConfig.CapIndex(),
        searchMcp: IndexerConfig.CapSearchMcp(),
        searchHttp: IndexerConfig.CapSearchHttp());

    /// <summary>Which index-worker shape (if any) to register.</summary>
    public IndexWorkerShape WorkerShape => Index ? IndexWorkerShape.Poll : IndexWorkerShape.None;

    /// <summary>The exact set of MCP tool TYPES to register. Building this list
    /// (rather than calling the compile-time generic <c>.WithTools&lt;T&gt;()</c>
    /// per type) is what lets a disabled capability contribute NOTHING to the
    /// MCP server — not merely an unreachable tool.</summary>
    public IReadOnlyList<Type> McpToolTypes()
    {
        var types = new List<Type>();
        if (SearchMcp) types.Add(typeof(IndexTools));
        return types;
    }
}
