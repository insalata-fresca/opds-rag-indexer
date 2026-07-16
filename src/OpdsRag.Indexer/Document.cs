namespace OpdsRag.Indexer;

/// <summary>
/// One indexable source artifact (a book chunk from an OPDS-sourced EPUB).
/// The <see cref="DocId"/> is the stable upsert key ("&lt;source&gt;:&lt;path&gt;",
/// or the chunk key for book chunks); <see cref="ContentSha"/> drives idempotent
/// skip-if-unchanged and change detection.
/// </summary>
public sealed record Document
{
    public required string DocId { get; init; }
    public required string Source { get; init; }   // the logical source name
    public required string Path { get; init; }      // source-relative path / chunk anchor
    public required string Kind { get; init; }       // e.g. "book_chunk"
    public required string Title { get; init; }
    public required string Body { get; init; }
    public required string ContentSha { get; init; }
    /// <summary>Optional scope bucket for a document. Empty for book chunks.</summary>
    public string Scope { get; init; } = "";

    /// <summary>
    /// Optional per-document facet metadata, serialised as a JSON object string
    /// (stored in the <c>documents.metadata jsonb</c> column — see
    /// <see cref="PostgresIndexStore.EnsureSchemaAsync"/>). Populated for book
    /// chunks with facets such as isbn/authors/categories/chapter/heading/anchor
    /// (see <see cref="BookDocumentMapper"/>).
    /// </summary>
    public string? Metadata { get; init; }

    public static string MakeDocId(string source, string path) => $"{source}:{path}";
}
