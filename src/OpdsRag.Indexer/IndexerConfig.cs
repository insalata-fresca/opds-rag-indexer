// ---------------------------------------------------------------------------
// IndexerConfig - fail-closed parsing of the indexer's env knobs.
// ---------------------------------------------------------------------------

using System.Globalization;

namespace OpdsRag.Indexer;

/// <summary>
/// Fail-closed reader for the indexer's configuration knobs. Every numeric knob
/// has a sane default, a hard floor, and a hard ceiling; a value that is
/// non-numeric, below the floor, or above the ceiling THROWS an
/// <see cref="InvalidOperationException"/> naming the offending env var, so the
/// service fails to start on bad config rather than silently honouring a footgun
/// (e.g. a health port outside 1..65535 that Kestrel would reject opaquely at
/// bind time).
/// </summary>
internal static class IndexerConfig
{
    // --- rescan interval (IndexerCore) ---
    internal const int DefaultRescanIntervalMin = 60;
    internal const int MinRescanIntervalMin = 5;
    internal const int MaxRescanIntervalMin = 1_440;   // 24h ceiling.

    // --- embed loop throttles (IndexerCore) ---
    internal const int DefaultEmbedIdleSec = 30;
    internal const int MinEmbedIdleSec = 5;
    internal const int MaxEmbedIdleSec = 3_600;

    internal const int DefaultEmbedThrottleMs = 50;
    internal const int MinEmbedThrottleMs = 0;
    internal const int MaxEmbedThrottleMs = 60_000;

    // --- health listen port (Program.cs) ---
    internal const int DefaultHealthPort = 8009;
    internal const int MinHealthPort = 1;
    internal const int MaxHealthPort = 65_535;

    // --- embedder (OnnxEmbedder) ---
    internal const int DefaultEmbedMaxTokens = 256;
    internal const int MinEmbedMaxTokens = 1;
    internal const int MaxEmbedMaxTokens = 8_192;

    internal const int DefaultEmbedDim = 384;
    internal const int MinEmbedDim = 1;
    internal const int MaxEmbedDim = 65_536;

    // --- OPDS download pacing (OpdsSourceScanner) ---
    internal const int DefaultOpdsDownloadThrottleMs = 250;
    internal const int MinOpdsDownloadThrottleMs = 0;
    internal const int MaxOpdsDownloadThrottleMs = 60_000;

    /// <summary>
    /// Read an integer env var, applying <paramref name="dflt"/> when it is unset
    /// and rejecting (throwing, naming the var) a value that is non-numeric or
    /// outside <c>[min, max]</c>. The single fail-closed primitive every knob
    /// below routes through.
    /// </summary>
    internal static int ReadInt(string envVar, int dflt, int min, int max)
    {
        var raw = Environment.GetEnvironmentVariable(envVar);
        if (string.IsNullOrEmpty(raw))
            return dflt;
        if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v)
            || v < min || v > max)
            throw new InvalidOperationException(
                $"{envVar}='{raw}' is invalid: expected an integer in {min}..{max} (default {dflt}).");
        return v;
    }

    internal static int RescanIntervalMin() =>
        ReadInt("INDEXER_RESCAN_INTERVAL_MIN", DefaultRescanIntervalMin, MinRescanIntervalMin, MaxRescanIntervalMin);

    internal static int EmbedIdleSec() =>
        ReadInt("INDEXER_EMBED_IDLE_SEC", DefaultEmbedIdleSec, MinEmbedIdleSec, MaxEmbedIdleSec);

    internal static int EmbedThrottleMs() =>
        ReadInt("INDEXER_EMBED_THROTTLE_MS", DefaultEmbedThrottleMs, MinEmbedThrottleMs, MaxEmbedThrottleMs);

    internal static int HealthPort() =>
        ReadInt("INDEXER_HEALTH_PORT", DefaultHealthPort, MinHealthPort, MaxHealthPort);

    internal static int EmbedMaxTokens() =>
        ReadInt("EMBED_MAX_TOKENS", DefaultEmbedMaxTokens, MinEmbedMaxTokens, MaxEmbedMaxTokens);

    internal static int EmbedDim() =>
        ReadInt("EMBED_DIM", DefaultEmbedDim, MinEmbedDim, MaxEmbedDim);

    /// <summary>Milliseconds to pause between OPDS EPUB downloads so a large
    /// library doesn't spike disk/CPU on the host. Fail-closed 0..60000,
    /// default 250.</summary>
    internal static int OpdsDownloadThrottleMs() =>
        ReadInt("INDEXER_OPDS_DOWNLOAD_THROTTLE_MS",
            DefaultOpdsDownloadThrottleMs, MinOpdsDownloadThrottleMs, MaxOpdsDownloadThrottleMs);

    // -------------------------------------------------------------------
    // Capability flags. Every INDEXER_CAP_* knob defaults to on when unset,
    // so a default deployment indexes + serves both the MCP and HTTP search
    // surfaces. A disabled capability wires NOTHING (see Program.cs).
    // -------------------------------------------------------------------

    internal const bool DefaultCapIndex = true;
    internal const bool DefaultCapSearchMcp = true;
    internal const bool DefaultCapSearchHttp = true;

    /// <summary>Read a boolean capability flag. Unset ⇒ <paramref name="dflt"/>.
    /// Truthy: "1"/"true" (case-insensitive). Falsy: "0"/"false". Any other
    /// non-empty value is rejected (fail-closed, names the var) rather than
    /// silently defaulting — a typo must not silently flip a capability.</summary>
    internal static bool ReadCap(string envVar, bool dflt)
    {
        var raw = Environment.GetEnvironmentVariable(envVar);
        if (string.IsNullOrEmpty(raw)) return dflt;
        if (raw is "1" || string.Equals(raw, "true", StringComparison.OrdinalIgnoreCase)) return true;
        if (raw is "0" || string.Equals(raw, "false", StringComparison.OrdinalIgnoreCase)) return false;
        throw new InvalidOperationException(
            $"{envVar}='{raw}' is invalid: expected true|false|1|0 (default {(dflt ? "true" : "false")}).");
    }

    internal static bool CapIndex() => ReadCap("INDEXER_CAP_INDEX", DefaultCapIndex);
    internal static bool CapSearchMcp() => ReadCap("INDEXER_CAP_SEARCH_MCP", DefaultCapSearchMcp);
    internal static bool CapSearchHttp() => ReadCap("INDEXER_CAP_SEARCH_HTTP", DefaultCapSearchHttp);

    /// <summary>
    /// The <c>GET /search</c> bearer token. Returns <c>null</c> when
    /// <c>INDEXER_SEARCH_TOKEN</c> is unset/empty. When the token IS set, every
    /// request to the route MUST present a matching
    /// <c>Authorization: Bearer &lt;token&gt;</c> header.
    /// </summary>
    internal static string? SearchToken()
    {
        var raw = Environment.GetEnvironmentVariable("INDEXER_SEARCH_TOKEN");
        return string.IsNullOrEmpty(raw) ? null : raw;
    }
}
