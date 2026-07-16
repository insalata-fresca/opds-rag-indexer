// ---------------------------------------------------------------------------
// IndexerValidation - fail-fast input validation for the indexer MCP tools.
// ---------------------------------------------------------------------------

namespace OpdsRag.Indexer;

/// <summary>
/// Input validation for the indexer MCP tool surface. Every user-supplied
/// parameter that flows into a SQL query or an FTS query is checked here BEFORE
/// any side effect (DB round-trip, embedding), so malformed input is rejected
/// with a clear, structured reason instead of reaching the data tier.
///
/// <para>
/// Note on injection: all SQL is parameterised (Npgsql <c>@</c> parameters), so
/// this validation is a correctness + fail-fast guard and a defence-in-depth
/// layer, not the sole injection defence. Every method returns <c>null</c> when
/// the value is acceptable, otherwise a human-readable reason; none throw.
/// </para>
/// </summary>
internal static class IndexerValidation
{
    /// <summary>Upper bound on a free-text search / FTS query string. A websearch
    /// query is a handful of words + operators; 2 KiB is far past any legitimate
    /// query yet refuses an unbounded blob that would waste an FTS parse.</summary>
    internal const int MaxQueryLength = 2_000;

    /// <summary>Upper bound on a <c>source</c> / <c>scope</c> filter token. These
    /// map to a logical source/bucket name; 128 is generous.</summary>
    internal const int MaxFilterLength = 128;

    /// <summary>Hard ceiling on a caller-requested result <c>limit</c>. The store
    /// already clamps to this; validating here rejects an obviously-bogus value
    /// (negative / absurd) with a clear message rather than silently clamping.</summary>
    internal const int MaxLimit = 30;

    /// <summary>The closed set of document kinds the indexer emits — the only
    /// values a <c>kind</c> filter may legitimately carry.</summary>
    private static readonly HashSet<string> Kinds = new(StringComparer.Ordinal)
    {
        "book_chunk",
    };

    /// <summary>
    /// Validate a required full-text query (<c>search_index</c> / <c>semantic_search</c>).
    /// Returns <c>null</c> when valid, otherwise a human-readable reason.
    /// </summary>
    internal static string? ValidateQuery(string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
            return "query is required";
        if (query.Length > MaxQueryLength)
            return $"query too long ({query.Length} chars; max {MaxQueryLength})";
        if (ContainsControlOrNewline(query))
            return "query contains control characters";
        return null;
    }

    /// <summary>
    /// Validate an optional <c>source</c> or <c>scope</c> filter (a logical
    /// source / bucket name). Null/empty means "no filter" and is accepted.
    /// Returns <c>null</c> when valid, otherwise a human-readable reason.
    /// </summary>
    internal static string? ValidateFilterToken(string paramName, string? value)
    {
        if (string.IsNullOrEmpty(value))
            return null;
        if (value.Length > MaxFilterLength)
            return $"{paramName} too long ({value.Length} chars; max {MaxFilterLength})";
        if (ContainsControlOrNewline(value))
            return $"{paramName} contains control characters";
        return null;
    }

    /// <summary>
    /// Validate an optional <c>kind</c> filter. Null/empty means "no filter". A
    /// non-empty value must be one of the indexer's known kinds. Returns
    /// <c>null</c> when valid, otherwise a human-readable reason.
    /// </summary>
    internal static string? ValidateKind(string? kind)
    {
        if (string.IsNullOrEmpty(kind))
            return null;
        if (!Kinds.Contains(kind))
            return $"kind '{Truncate(kind, 40)}' is not one of: {string.Join('|', Kinds.OrderBy(k => k))}";
        return null;
    }

    /// <summary>
    /// Validate a caller-requested result <c>limit</c>. Must be positive; an
    /// absurd value is rejected (the store clamps to <see cref="MaxLimit"/>, but a
    /// negative or wildly-large request is a caller bug worth surfacing). Returns
    /// <c>null</c> when valid, otherwise a human-readable reason.
    /// </summary>
    internal static string? ValidateLimit(int limit)
    {
        if (limit <= 0)
            return $"limit must be positive (got {limit})";
        if (limit > MaxLimit)
            return $"limit {limit} exceeds max {MaxLimit}";
        return null;
    }

    private static bool ContainsControlOrNewline(string s)
    {
        foreach (var c in s)
            if (char.IsControl(c)) return true;
        return false;
    }

    private static string Truncate(string s, int max) =>
        s.Length <= max ? s : s[..max] + "...";
}
