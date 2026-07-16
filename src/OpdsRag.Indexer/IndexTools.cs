using System.ComponentModel;
using ModelContextProtocol.Server;

namespace OpdsRag.Indexer;

/// <summary>
/// The MCP read surface for the index. Co-hosted in the Indexer process (it owns
/// the Postgres connection) and served over HTTP at /mcp. Full-text + hybrid
/// semantic search over the indexed sources (OPDS book chunks).
/// </summary>
[McpServerToolType]
public sealed class IndexTools
{
    [McpServerTool(Name = "search_index")]
    [Description(
        "Full-text search across the unified index of all indexed sources. " +
        "Returns ranked hits with ts_headline snippets. Optional source/kind filters.")]
    public static async Task<object> SearchIndex(
        IIndexStore store,
        [Description("Full-text query (websearch syntax: words, \"phrases\", OR, -negation).")] string query,
        [Description("Optional source filter: the logical name of an indexed source.")] string? source = null,
        [Description("Optional kind filter, e.g. book_chunk.")] string? kind = null,
        [Description("Max results (default 10, max 30).")] int limit = 10,
        CancellationToken cancellationToken = default)
    {
        // Validate ALL params BEFORE any DB round-trip; return a structured error.
        if (IndexerValidation.ValidateQuery(query) is { } qErr) return new { error = qErr };
        if (IndexerValidation.ValidateFilterToken("source", source) is { } sErr) return new { error = sErr };
        if (IndexerValidation.ValidateKind(kind) is { } kErr) return new { error = kErr };
        if (IndexerValidation.ValidateLimit(limit) is { } lErr) return new { error = lErr };

        try
        {
            var hits = await store.SearchAsync(query, source, kind, limit, cancellationToken);
            return new { query, result_count = hits.Count, results = hits };
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception e)
        {
            // Any upstream (Postgres) failure is surfaced as a scrubbed, capped
            // structured error — never a raw exception that could echo a
            // connection-string password back to the caller.
            return new { error = IndexerErrors.FromException(e) };
        }
    }

    [McpServerTool(Name = "semantic_search")]
    [Description(
        "Hybrid semantic search over the index — fuses meaning (local " +
        "all-MiniLM-L6-v2 embeddings, pgvector cosine) with keyword FTS via " +
        "Reciprocal Rank Fusion. Use for conceptual/by-meaning queries where exact " +
        "words may differ; search_index is the keyword-only path.")]
    public static async Task<object> SemanticSearch(
        IIndexStore store,
        IEmbedder embedder,
        [Description("Natural-language query (matched by meaning + keywords).")] string query,
        [Description("Max results (default 10, max 30).")] int limit = 10,
        CancellationToken cancellationToken = default)
    {
        // Validate ALL params BEFORE embedding or any DB round-trip. The empty
        // query still yields the exact "query is required" message (parity).
        if (IndexerValidation.ValidateQuery(query) is { } qErr) return new { error = qErr };
        if (IndexerValidation.ValidateLimit(limit) is { } lErr) return new { error = lErr };

        try
        {
            var vec = embedder.Embed(query);
            var hits = await store.SemanticSearchAsync(vec, query, limit, cancellationToken);
            return new { query, mode = "hybrid-rrf", result_count = hits.Count, results = hits };
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception e)
        {
            return new { error = IndexerErrors.FromException(e) };
        }
    }
}
