using Microsoft.Extensions.Logging;
using OpdsRag.Indexer;

var builder = WebApplication.CreateBuilder(args);
builder.Logging.AddSimpleConsole(o => o.SingleLine = true);

// -----------------------------------------------------------------------
// Capability composition. Every INDEXER_CAP_* knob defaults to on when
// unset (index + search.mcp + search.http). A DISABLED capability is
// constructed NOTHING — no route, no MCP tool, no worker.
// -----------------------------------------------------------------------
var caps = IndexerCapabilities.FromEnvironment();

builder.Services.AddSingleton<IIndexStore, PostgresIndexStore>();
builder.Services.AddSingleton<IEmbedder, OnnxEmbedder>();

// The OPDS source scanner. INDEXER_OPDS_URL is REQUIRED (fail-closed —
// SourcesFromEnv throws at startup if unset) so the service can never silently
// start with zero sources. One long-lived HttpClient for the scanner.
var opdsSources = OpdsSourceScanner.SourcesFromEnv();
var opdsOptions = OpdsSourceScanner.ClientOptionsFromEnv();
var opdsThrottleMs = IndexerConfig.OpdsDownloadThrottleMs();
builder.Services.AddSingleton<ISourceScanner>(sp =>
{
    var opdsLog = sp.GetRequiredService<ILoggerFactory>().CreateLogger<OpdsSourceScanner>();
    // Bridge the library's dependency-free (level, message) sink to ILogger so
    // the nav-traversal's fail-safe bound-hit warnings surface in the logs.
    var wiredOptions = opdsOptions with
    {
        Log = (level, message) =>
        {
            if (string.Equals(level, "warn", StringComparison.OrdinalIgnoreCase))
                opdsLog.LogWarning("{opdsTraversal}", message);
            else
                opdsLog.LogInformation("{opdsTraversal}", message);
        },
    };
    return new OpdsSourceScanner(
        opdsSources,
        new OpdsRag.Opds.OpdsClient(new HttpClient(), wiredOptions),
        opdsThrottleMs,
        opdsLog);
});

// --- index capability (poll-only worker) ---
if (caps.WorkerShape == IndexWorkerShape.Poll)
{
    builder.Services.AddSingleton<PollIndexWorker>();
    builder.Services.AddHostedService(sp => sp.GetRequiredService<PollIndexWorker>());
}

// --- MCP surface, served at /mcp on the same Kestrel as the health endpoint ---
// Tool types come from caps.McpToolTypes() (a runtime type LIST) so a disabled
// capability contributes NO type to the MCP server at all.
builder.Services.AddIndexerMcp(caps);

var app = builder.Build();

app.MapMcp("/mcp");

// Health endpoint (liveness probe). Reports only the capabilities that are
// actually enabled.
app.MapGet("/", async (IServiceProvider sp, IIndexStore store) =>
{
    var dbOk = false;
    try { await store.PingAsync(CancellationToken.None); dbOk = true; } catch { /* report below */ }

    bool? schemaReady = null;
    long? docsUpserted = null;
    long? docsEmbedded = null;
    DateTimeOffset? lastReindex = null;

    if (caps.WorkerShape == IndexWorkerShape.Poll)
    {
        var w = sp.GetRequiredService<PollIndexWorker>();
        schemaReady = w.SchemaReady;
        docsUpserted = w.DocsUpserted;
        docsEmbedded = w.DocsEmbedded;
        lastReindex = w.LastReindex;
    }

    var ok = dbOk && (schemaReady ?? true);
    return Results.Json(new
    {
        status = ok ? "ok" : "starting",
        service = "opds-rag-indexer",
        capabilities = new
        {
            index = caps.Index,
            search_mcp = caps.SearchMcp,
            search_http = caps.SearchHttp,
        },
        schema_ready = schemaReady,
        db_ok = dbOk,
        docs_upserted = docsUpserted,
        docs_embedded = docsEmbedded,
        last_reindex = lastReindex,
    }, statusCode: ok ? 200 : 503);
});

// HTTP search endpoint — token-gated. Mounted ONLY when the search.http
// capability is enabled; disabled ⇒ the route is never registered (404).
//
// When INDEXER_SEARCH_TOKEN is set, every request MUST present
// "Authorization: Bearer <INDEXER_SEARCH_TOKEN>" (constant-time compare via
// SearchAuth); missing/mismatched => 401 BEFORE the store is ever touched.
//
// GET /search?q=<websearch query>[&limit=<1-30>][&source=<logical source name>]
// Returns ranked FTS hits (ts_rank_cd, ts_headline snippets).
if (caps.SearchHttp)
{
    var searchToken = IndexerConfig.SearchToken();

    app.MapGet("/search", async (
        HttpContext ctx,
        IIndexStore store,
        string? q,
        string? limit,
        string? source,
        CancellationToken cancellationToken) =>
    {
        var authHeader = ctx.Request.Headers.Authorization.FirstOrDefault();
        if (!SearchAuth.IsAuthorized(authHeader, searchToken))
        {
            await SearchAuth.WriteUnauthorizedAsync(ctx);
            return;
        }

        var (req, err) = SearchRequest.TryParse(q, limit, source);
        if (err is not null)
        {
            await Results.Json(new { error = err }, statusCode: 400).ExecuteAsync(ctx);
            return;
        }

        try
        {
            var hits = await store.SearchAsync(req!.Query, req.Source, kind: null, req.Limit, cancellationToken);
            var items = hits
                .Select(h => new SearchResultItem(h.Source, h.Path, h.Kind, h.Title, h.Scope, h.Snippet, h.Score))
                .ToList();
            await Results.Json(new SearchResponse(req.Query, items.Count, items)).ExecuteAsync(ctx);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception e)
        {
            // Surface a scrubbed, capped error — never a raw connection string or token.
            await Results.Json(new { error = IndexerErrors.FromException(e) }, statusCode: 500).ExecuteAsync(ctx);
        }
    }).WithName("SearchIndex").WithTags("search");
}

var host = Environment.GetEnvironmentVariable("INDEXER_HEALTH_HOST") ?? "0.0.0.0";
// Fail-closed: a non-numeric / out-of-range INDEXER_HEALTH_PORT throws here
// (naming the var) instead of letting Kestrel reject it opaquely at bind time.
var port = IndexerConfig.HealthPort();
app.Urls.Add($"http://{host}:{port}");

app.Run();

/// <summary>Exposed so the WebApplicationFactory-based integration tests can
/// reference the entry-point assembly.</summary>
public partial class Program { }
