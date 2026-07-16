using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using OpdsRag.Indexer;
using Xunit;

namespace OpdsRag.Indexer.Tests;

/// <summary>
/// Regression cover for a Postgres 22021 crashloop ("invalid byte sequence for
/// encoding UTF8: 0x00", thrown from PostgresIndexStore.UpsertAsync during a full
/// reindex). Two independent defences:
///   (1) a scanner can detect a NUL (0x00) byte in content and skip it BEFORE it
///       reaches the store (ContentHelpers.HasNulByte); and
///   (2) even if a poison doc slips through, the per-doc upsert is isolated so a
///       PostgresException on ONE doc is logged + skipped and the rest still index
///       (no throw out of the loop -> no crashloop), while a genuinely fatal store
///       error (NpgsqlException) still propagates.
/// </summary>
public sealed class NulByteResilienceTests
{
    // -- Defence 1: NUL detection ---------------------------------------------

    [Fact]
    public void HasNulByte_detects_a_nul_and_passes_clean_text()
    {
        Assert.True(ContentHelpers.HasNulByte("before\0after"));
        Assert.True(ContentHelpers.HasNulByte("\0"));
        Assert.False(ContentHelpers.HasNulByte("perfectly normal text"));
        Assert.False(ContentHelpers.HasNulByte(""));
    }

    // -- Defence 2: per-doc upsert isolation in the engine --------------------

    private static IndexerCore NewCore(IIndexStore store)
    {
        // A scanner is required by the ctor but IndexDocsAsync never touches it.
        var scanner = new FakeSourceScanner(Array.Empty<string>());
        return new IndexerCore(store, scanner, new FakeEmbedder(), NullLogger.Instance);
    }

    private static Document Doc(string source, string path, string body) => new()
    {
        DocId = Document.MakeDocId(source, path),
        Source = source,
        Path = path,
        Kind = "book_chunk",
        Title = path,
        Body = body,
        ContentSha = ContentHelpers.Sha256(body),
    };

    private static PostgresException Nul22021() =>
        // The exact class Postgres raises for a NUL in a text parameter.
        new("invalid byte sequence for encoding \"UTF8\": 0x00",
            severity: "ERROR", invariantSeverity: "ERROR", sqlState: "22021");

    [Fact]
    public async Task IndexDocs_skips_a_doc_whose_upsert_throws_PostgresException_and_indexes_the_rest()
    {
        var poison = Document.MakeDocId("books", "poison");
        var store = new RecordingIndexStore(poison, Nul22021);
        var core = NewCore(store);

        var docs = new[]
        {
            Doc("books", "a", "clean A"),
            Doc("books", "poison", "bad\0byte"),
            Doc("books", "b", "clean B"),
            Doc("books", "c", "clean C"),
        };

        // MUST NOT throw — one poison doc cannot abort the scan.
        var ex = await Record.ExceptionAsync(() => core.IndexDocsAsync("books", docs, CancellationToken.None));
        Assert.Null(ex);

        // The other three docs were upserted; the poison one was not.
        Assert.Equal(
            new[] { "books:a", "books:b", "books:c" },
            store.Upserted.OrderBy(x => x).ToArray());
        Assert.DoesNotContain(poison, store.Upserted);

        // The tombstone pass still ran, and the poison DocId is in the present set
        // (a transient failure must NOT cause it to be wrongly tombstoned).
        Assert.Equal("books", store.TombstoneSource);
        Assert.Contains(poison, store.TombstonePresent!);
    }

    [Fact]
    public async Task IndexDocs_lets_a_fatal_store_error_propagate()
    {
        // A NON-Postgres store failure (connection down / auth) is genuinely fatal —
        // it must NOT be swallowed, so the outer retry/backoff can handle it.
        var poison = Document.MakeDocId("books", "b");
        var store = new RecordingIndexStore(poison,
            () => new NpgsqlException("connection refused: the data tier is down"));
        var core = NewCore(store);

        var docs = new[]
        {
            Doc("books", "a", "clean A"),
            Doc("books", "b", "clean B"),
        };

        await Assert.ThrowsAsync<NpgsqlException>(
            () => core.IndexDocsAsync("books", docs, CancellationToken.None));
    }

    // -- The tools sanitize the very error this bug throws --------------------

    [Fact]
    public void The_22021_upsert_error_is_sanitized_and_carries_no_credential()
    {
        var clean = IndexerErrors.FromException(Nul22021());
        Assert.Contains("22021", clean);           // still diagnosable
        Assert.DoesNotContain("password", clean, StringComparison.OrdinalIgnoreCase);

        var leaky = IndexerErrors.FromException(
            new NpgsqlException("upsert failed: password=hunter2-supersecret host=db"));
        Assert.DoesNotContain("hunter2-supersecret", leaky);
        Assert.Contains("[redacted]", leaky);
        Assert.True(leaky.Length <= IndexerErrors.MaxErrorLength);
    }
}
