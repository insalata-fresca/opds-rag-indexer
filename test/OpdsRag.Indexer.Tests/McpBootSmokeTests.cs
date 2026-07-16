// ---------------------------------------------------------------------------
// McpBootSmokeTests - the RUNTIME boot smoke.
//
// Reflecting over the tool CLASSES (ToolSurfaceTests) proves the tools EXIST; it
// does NOT prove the MCP HOST actually SERVES them. The production WithTools call
// is a known overload-resolution footgun that can bind the wrong overload and
// register ZERO tools at runtime (invisible to a compile and to a reflection-only
// test). This suite BOOTS the real MCP composition (McpComposition.AddIndexerMcp
// + MapMcp — the exact registration Program.cs uses) over an in-process
// TestServer, backed by fake store/embedder (no Postgres, no ONNX), and asserts
// tools/list over HTTP returns the capability-selected tool set.
//
// Scenarios:
//   * defaults ON -> search_index + semantic_search
//   * search.mcp OFF -> no tools served
// ---------------------------------------------------------------------------

using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using OpdsRag.Indexer;
using Xunit;

namespace OpdsRag.Indexer.Tests;

public sealed class McpBootSmokeTests
{
    // Build a TestServer hosting the REAL MCP composition for the given caps,
    // backed by fakes so no Postgres/ONNX is touched. Mirrors Program.cs:
    // AddIndexerMcp(caps) + MapMcp("/mcp").
    private static TestServer BuildMcpHost(IndexerCapabilities caps)
    {
        var builder = new WebHostBuilder()
            .ConfigureServices(services =>
            {
                services.AddRouting();
                services.AddSingleton<IIndexStore>(new ControllableIndexStore(
                    (q, src, kind, lim, ct) =>
                        Task.FromResult<IReadOnlyList<SearchHit>>(Array.Empty<SearchHit>())));
                services.AddSingleton<IEmbedder>(new FakeEmbedder());
                services.AddIndexerMcp(caps);
            })
            .Configure(app =>
            {
                app.UseRouting();
                app.UseEndpoints(endpoints => endpoints.MapMcp("/mcp"));
            });

        return new TestServer(builder);
    }

    private static async Task<IReadOnlyList<string>> ListToolNamesAsync(TestServer server)
    {
        using var client = server.CreateClient();
        using var req = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = new StringContent(
                "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/list\",\"params\":{}}",
                Encoding.UTF8, "application/json"),
        };
        req.Headers.Accept.ParseAdd("application/json");
        req.Headers.Accept.ParseAdd("text/event-stream");

        using var resp = await client.SendAsync(req);
        var raw = await resp.Content.ReadAsStringAsync();
        resp.EnsureSuccessStatusCode();

        var json = ExtractJson(raw);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        // A registered-tools host returns result.tools[]; a zero-tool host returns
        // an error object (-32601 "Method 'tools/list' is not available"). Surface
        // the error so a regression fails LOUD rather than as an empty list.
        if (root.TryGetProperty("error", out var err))
            throw new Xunit.Sdk.XunitException(
                "tools/list returned an error (MCP host registered NO tools): "
                + err.GetRawText());

        Assert.True(root.TryGetProperty("result", out var result), "response has no result: " + json);
        Assert.True(result.TryGetProperty("tools", out var tools), "result has no tools: " + json);

        var names = new List<string>();
        foreach (var t in tools.EnumerateArray())
            names.Add(t.GetProperty("name").GetString()!);
        names.Sort(StringComparer.Ordinal);
        return names;
    }

    // The stateless transport replies as SSE (text/event-stream): one or more
    // "data: {json}" lines. Pull the JSON payload out (fall back to the raw body
    // if a plain application/json body is returned instead).
    private static string ExtractJson(string body)
    {
        foreach (var line in body.Split('\n'))
        {
            var trimmed = line.TrimEnd('\r');
            if (trimmed.StartsWith("data:", StringComparison.Ordinal))
                return trimmed["data:".Length..].Trim();
        }
        return body.Trim();
    }

    [Fact]
    public async Task ExposesBothReadTools_WithDefaults()
    {
        // Defaults = index + search.mcp + search.http on.
        var caps = new IndexerCapabilities(index: true, searchMcp: true, searchHttp: true);
        using var server = BuildMcpHost(caps);

        var names = await ListToolNamesAsync(server);

        Assert.Equal(new[] { "search_index", "semantic_search" }, names);
    }

    [Fact]
    public async Task NoToolsServed_WhenSearchMcpOff()
    {
        // search.mcp=false -> the MCP host registers no tools; tools/list errors.
        var caps = new IndexerCapabilities(index: true, searchMcp: false, searchHttp: true);
        using var server = BuildMcpHost(caps);

        await Assert.ThrowsAsync<Xunit.Sdk.XunitException>(() => ListToolNamesAsync(server));
    }

    [Fact]
    public void OpdsScanner_ConstructsCleanly_FromEnv()
    {
        // The OPDS scanner composes cleanly from env — the composition-root path
        // Program.cs takes. INDEXER_OPDS_URL is required (fail-closed).
        var prevUrl = Environment.GetEnvironmentVariable("INDEXER_OPDS_URL");
        try
        {
            Environment.SetEnvironmentVariable("INDEXER_OPDS_URL", "http://opds.test/opds/books");

            var scanner = new OpdsSourceScanner(
                OpdsSourceScanner.SourcesFromEnv(),
                new OpdsRag.Opds.OpdsClient(new HttpClient(), OpdsSourceScanner.ClientOptionsFromEnv()),
                IndexerConfig.OpdsDownloadThrottleMs(),
                Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance);
            Assert.Single(((ISourceScanner)scanner).Sources);
        }
        finally
        {
            Environment.SetEnvironmentVariable("INDEXER_OPDS_URL", prevUrl);
        }
    }
}
