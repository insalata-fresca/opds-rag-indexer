// ---------------------------------------------------------------------------
// PollIndexWorker - the "index" capability's worker. Runs the reindex/embed
// engine (IndexerCore) on a timer only: an initial full build at startup, then a
// periodic rescan every INDEXER_RESCAN_INTERVAL_MIN, with a decoupled background
// embed loop. Poll-only — there is no event bus and no push signal.
// ---------------------------------------------------------------------------

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace OpdsRag.Indexer;

/// <summary>
/// The poll-only "index" worker. Constructed and registered when the index
/// capability is enabled (see Program.cs). Opens no network connection other
/// than what the source scanner + Postgres need.
/// </summary>
public sealed class PollIndexWorker : BackgroundService
{
    private readonly IndexerCore _core;
    private readonly ILogger<PollIndexWorker> _log;

    public bool Ready { get; private set; }
    public bool SchemaReady => _core.SchemaReady;
    public long DocsUpserted => _core.DocsUpserted;
    public long DocsEmbedded => _core.DocsEmbedded;
    public DateTimeOffset? LastReindex => _core.LastReindex;

    public PollIndexWorker(IIndexStore store, ISourceScanner scanner, IEmbedder embedder, ILogger<PollIndexWorker> log)
    {
        _core = new IndexerCore(store, scanner, embedder, log);
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        _log.LogInformation("index capability running in POLL-only mode");

        await _core.EnsureSchemaWithRetryAsync(ct);

        // Initial full build.
        await _core.ReindexAllAsync(ct);
        Ready = true;

        // Embedding runs as its own decoupled background loop; the periodic timer
        // is the sole freshness path.
        _ = Task.Run(() => _core.EmbedLoopAsync(ct), ct);
        await _core.PeriodicRescanAsync(ct);
    }
}
