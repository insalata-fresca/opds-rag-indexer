// ---------------------------------------------------------------------------
// ContentHelpers - small, dependency-free helpers shared across the indexer:
// a stable content hash (drives idempotent skip-if-unchanged), a NUL-byte probe
// (Postgres text columns reject 0x00 -> SqlState 22021), and the secret-shaped
// path denylist used as defence-in-depth on the search read path.
// ---------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Text;

namespace OpdsRag.Indexer;

/// <summary>Stateless content helpers (hashing, NUL-byte detection, secret-path
/// denylist). All members static + side-effect-free.</summary>
public static class ContentHelpers
{
    /// <summary>Deterministic lowercase-hex SHA-256 of a UTF-8 string. Same input
    /// in -> same digest out; drives the idempotent skip-if-unchanged upsert.</summary>
    public static string Sha256(string s)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(s));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    /// <summary>True when the content contains a NUL (0x00) byte. Such content is
    /// binary-ish and Postgres <c>text</c> columns reject it (SqlState 22021), so
    /// a scanner should skip it rather than let it poison the upsert.</summary>
    public static bool HasNulByte(string content) => content.Contains('\0');

    /// <summary>Secret-shaped path fragments. A document whose <c>Path</c> contains
    /// any of these is never surfaced by the search read path (defence-in-depth in
    /// <see cref="PostgresIndexStore"/>), even if one somehow reached the store.
    /// Paths are stored WITHOUT a leading slash, so the directory fragments here
    /// carry no leading slash and match both a top-level ("secrets/x") and a nested
    /// ("config/secrets/x") case.</summary>
    public static readonly string[] SecretPathFragments =
        { "secrets/", "secret/", "vault.yml", "vault.yaml", ".git/", "private/" };
}
