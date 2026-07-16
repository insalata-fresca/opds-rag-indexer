# opds-rag-indexer

A generic **OPDS 1.2 → RAG indexer + semantic search**. Point it at any OPDS 1.2
catalog (BookLore, Calibre-Web, Kavita, Komga, …); it polls the feed, downloads +
extracts the EPUBs, chunks them, embeds each chunk locally (ONNX
`all-MiniLM-L6-v2`, 384-d), upserts into Postgres + pgvector, and serves
**hybrid semantic search** (FTS + vector, fused with Reciprocal Rank Fusion) over
an HTTP endpoint and an [MCP](https://modelcontextprotocol.io) tool surface.

- **Poll-only.** No event bus, no message queue — a periodic rescan is the sole
  freshness path.
- **Self-contained.** .NET 8, only public NuGet packages. Embeddings run entirely
  in-process (ONNX Runtime) so **no content ever leaves the host** and there is
  no SaaS dependency.
- **Fail-closed config.** Every numeric knob has a floor/ceiling and throws at
  startup (naming the var) on bad input; `OPDS_URL` is required.

## Architecture

```
  OPDS 1.2 feed ──poll──▶ OpdsClient ──download EPUB──▶ EpubExtractor
   (nav + acquisition)     (traverses nav, pages          (zip → OPF → spine →
                            rel="next", HTTP Basic/anon)     clean structured text)
                                                                    │
                                                                    ▼
                                                              BookChunker
                                                        (~300–500 words, ~15% overlap,
                                                         keeps book→chapter→section)
                                                                    │
                                                                    ▼
   semantic_search  ◀──  Postgres + pgvector  ◀──  OnnxEmbedder  ◀── BookDocumentMapper
   (FTS + vector, RRF)     documents table            (all-MiniLM-L6-v2,      (chunk → Document
   MCP tool + GET /search  (tsvector + vector(384))     384-d, mean-pool)       + facet metadata)
```

Two projects:

- **`src/OpdsRag.Opds`** — the reusable library: `OpdsClient` (nav-traversal OPDS
  1.2 client), `EpubExtractor`, `BookChunker`. No server dependencies. See its
  [README](src/OpdsRag.Opds/README.md).
- **`src/OpdsRag.Indexer`** — the service: the poll worker, the Postgres +
  pgvector store, the ONNX embedder, and the search surface (HTTP + MCP).

## Quickstart (docker-compose)

```bash
cp config.env.example config.env
# edit config.env: set OPDS_URL (+ OPDS_USER / OPDS_PASSWORD if the catalog needs auth)

docker compose up --build
```

The ONNX embedding model is fetched from HuggingFace **at image build time** and
baked into the image (see `Containerfile`) — nothing is downloaded at runtime.

Once it has polled + indexed:

```bash
# Full-text search over the indexed book chunks (bearer-gated when a token is set):
curl "http://localhost:8009/search?q=distributed+consensus&limit=5"

# Health:
curl "http://localhost:8009/"
```

Or drive the MCP tools at `http://localhost:8009/mcp`:

- **`search_index`** — keyword FTS (`ts_rank_cd`, `ts_headline` snippets).
- **`semantic_search`** — hybrid: local embedding + pgvector cosine fused with FTS
  via Reciprocal Rank Fusion. Use for conceptual/by-meaning queries.

## Configuration

All via environment variables (see `config.env.example`). Highlights:

| Variable | Default | Meaning |
|---|---|---|
| `OPDS_URL` | *(required)* | OPDS 1.2 feed URL to poll |
| `OPDS_SOURCE` | `books` | logical source name (keys documents) |
| `OPDS_USER` / `OPDS_PASSWORD` | *(unset)* | HTTP Basic auth; unset ⇒ anonymous |
| `INDEXER_OPDS_DOWNLOAD_THROTTLE_MS` | `250` | pause between EPUB downloads (0..60000) |
| `INDEXER_RESCAN_INTERVAL_MIN` | `60` | rescan cadence (5..1440) |
| `INDEXER_EMBED_IDLE_SEC` / `INDEXER_EMBED_THROTTLE_MS` | `30` / `50` | background embed loop pacing |
| `INDEXER_DB_HOST` / `_PORT` / `_NAME` / `_USER` / `_PASSWORD` | `postgres` / `5432` / `opds_rag` / `indexer` / *(unset)* | Postgres connection |
| `EMBED_MODEL_PATH` / `EMBED_VOCAB_PATH` | `/opt/models/all-MiniLM-L6-v2/{model.onnx,vocab.txt}` | ONNX model + vocab |
| `EMBED_MAX_TOKENS` / `EMBED_DIM` | `256` / `384` | tokenizer cap / embedding dim (must match the DDL `vector(384)`) |
| `INDEXER_HEALTH_HOST` / `INDEXER_HEALTH_PORT` | `0.0.0.0` / `8009` | HTTP listener (health + `/mcp` + `/search`) |
| `INDEXER_SEARCH_TOKEN` | *(unset)* | bearer token required on `GET /search` when set |
| `INDEXER_CAP_INDEX` / `INDEXER_CAP_SEARCH_MCP` / `INDEXER_CAP_SEARCH_HTTP` | `true` | enable/disable each capability (a disabled one wires nothing) |

## Database

The `documents` table (`doc_id`, `source`, `kind`, `title`, `body`, `content_sha`,
`is_deleted`, `metadata jsonb`, `embedding vector(384)`, plus a generated `tsv`
FTS column) and its indexes (GIN on `tsv`, HNSW cosine on `embedding`, GIN on
`metadata`) — see [`db/schema.sql`](db/schema.sql). The service also creates the
schema itself at startup (idempotent), and requires the **pgvector** extension.

## Build & test

```bash
dotnet build -c Release
dotnet test  -c Release      # DB-gated integration tests skip unless INDEXER_DB_HOST is set
```

## License

[Apache-2.0](LICENSE).
