-- opds-rag-indexer — Postgres schema (documents + FTS + pgvector).
--
-- The service creates this schema itself at startup (PostgresIndexStore.
-- EnsureSchemaAsync, idempotent). This file is the same DDL, provided for
-- reference / to pre-provision a database, and is applied by the postgres
-- container's init hook in docker-compose.yml.
--
-- Requires the pgvector extension (image: pgvector/pgvector:pg16).

CREATE EXTENSION IF NOT EXISTS vector;

CREATE TABLE IF NOT EXISTS documents (
    doc_id      TEXT PRIMARY KEY,
    source      TEXT NOT NULL,
    path        TEXT NOT NULL,
    kind        TEXT NOT NULL,
    title       TEXT NOT NULL DEFAULT '',
    body        TEXT NOT NULL DEFAULT '',
    scope       TEXT NOT NULL DEFAULT '',
    content_sha TEXT NOT NULL,
    is_deleted  BOOLEAN NOT NULL DEFAULT FALSE,
    updated_at  TIMESTAMPTZ NOT NULL DEFAULT now(),
    -- Full-text vector: a STORED generated column (title weighted A, body B) with
    -- a GIN index, so writers never manage it and the read side just SELECTs it.
    tsv tsvector GENERATED ALWAYS AS (
        setweight(to_tsvector('english'::regconfig, coalesce(title, '')), 'A') ||
        setweight(to_tsvector('english'::regconfig, coalesce(body, '')),  'B')
    ) STORED,
    -- Hybrid: pgvector embedding (all-MiniLM-L6-v2, 384-dim).
    embedding vector(384),
    -- Per-document facet metadata (book chunks: isbn/authors/categories/chapter/
    -- heading/source_anchor). NULL for documents without facets.
    metadata jsonb
);

CREATE INDEX IF NOT EXISTS idx_documents_tsv     ON documents USING GIN (tsv);
CREATE INDEX IF NOT EXISTS idx_documents_source  ON documents (source) WHERE NOT is_deleted;
CREATE INDEX IF NOT EXISTS idx_documents_kind    ON documents (kind)   WHERE NOT is_deleted;
CREATE INDEX IF NOT EXISTS idx_documents_scope   ON documents (scope)  WHERE NOT is_deleted;
CREATE INDEX IF NOT EXISTS idx_documents_embedding
    ON documents USING hnsw (embedding vector_cosine_ops);
CREATE INDEX IF NOT EXISTS idx_documents_metadata
    ON documents USING GIN (metadata);
