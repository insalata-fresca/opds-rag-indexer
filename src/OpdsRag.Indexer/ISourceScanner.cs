// ---------------------------------------------------------------------------
// ISourceScanner - the SOURCE-side seam of the indexer.
//
// IndexerCore (+ the poll worker) drives "re-scan the sources into Documents"
// through this interface, NOT a concrete scanner, so a source is decoupled from
// the core: the OPDS scanner (poll + download + extract + chunk) slots in behind
// the same seam, and any other source type could too without touching the core.
//
// Source-neutrality: the interface deliberately does NOT expose any source-type-
// specific type (an OPDS feed URL, auth, ...). A source is identified to the core
// by its LOGICAL name only (ISourceRef.Source) — the token used to key Documents.
// ---------------------------------------------------------------------------

namespace OpdsRag.Indexer;

/// <summary>
/// A source-neutral handle to ONE source the indexer tracks. The only thing the
/// core/worker ever reads off a source is its <see cref="Source"/> logical name
/// (used to key Documents); every source-type-specific detail (an OPDS feed URL,
/// auth, …) lives on the concrete implementation and never crosses this seam.
/// <c>OpdsSourceRef</c> implements this for the OPDS source.
/// </summary>
public interface ISourceRef
{
    /// <summary>The logical source name (e.g. "books"). Stable identity used to
    /// key <see cref="Document"/>s.</summary>
    string Source { get; }
}

/// <summary>
/// The SOURCE seam: (re)scan the source(s) into <see cref="Document"/>s. A rescan
/// is sync (poll/refresh) + scan (produce indexable units). Implemented by
/// <see cref="OpdsSourceScanner"/> (poll an OPDS feed → download EPUBs → extract →
/// chunk); shaped so another source type can implement the same three operations
/// without leaking its transport into the core's contract.
/// </summary>
public interface ISourceScanner
{
    /// <summary>The sources this scanner tracks, as source-neutral handles.
    /// The core iterates these to rescan-all.</summary>
    IReadOnlyList<ISourceRef> Sources { get; }

    /// <summary>Refresh ONE source to its latest state (OPDS: poll + download the
    /// new/changed entries). Returns false on failure — the caller skips scanning a
    /// source that failed to sync rather than indexing stale/empty content. Must
    /// not throw for an ordinary sync failure.</summary>
    Task<bool> SyncAsync(ISourceRef source, CancellationToken ct);

    /// <summary>Walk the synced source into one <see cref="Document"/> per indexable
    /// item (OPDS: per book chunk), applying the source's own poison-content skips.</summary>
    IReadOnlyList<Document> Scan(ISourceRef source);
}
