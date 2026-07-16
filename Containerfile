# opds-rag-indexer — OCI image. Two-stage: dotnet SDK 8.0 (build/publish) ->
# aspnet 8.0 (runtime). Build context is the REPO ROOT so the ProjectReference
# to src/OpdsRag.Opds resolves; restore is nuget.org-only (no private feed).
# Build from the repo root:
#   docker build -f Containerfile -t opds-rag-indexer .
#
# Runtime deps: aspnet + ca-certificates (outbound HTTPS to the OPDS server) +
# libgomp1 (ONNX Runtime's OpenMP native dep). The all-MiniLM-L6-v2 embedding
# model + vocab are BAKED at build time (fetched from HuggingFace) so nothing
# leaves the host at runtime and no model download is needed on start. Runs
# non-root (uid 10009).

FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY . .
RUN dotnet publish src/OpdsRag.Indexer/OpdsRag.Indexer.csproj \
        -c Release -o /app /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:8.0
WORKDIR /app
# libgomp1: ONNX Runtime OpenMP native dep. curl: fetch the embedding model at
# build. ca-certificates: outbound HTTPS to the OPDS server.
RUN apt-get update \
    && apt-get install -y --no-install-recommends ca-certificates curl libgomp1 \
    && rm -rf /var/lib/apt/lists/*
# Bake the all-MiniLM-L6-v2 ONNX model + vocab (HuggingFace) into the image.
# ~90 MB; offline at runtime (no SaaS, no data leaves the host). OnnxEmbedder
# defaults EMBED_MODEL_PATH/EMBED_VOCAB_PATH to exactly these paths.
ARG HF=https://huggingface.co/sentence-transformers/all-MiniLM-L6-v2/resolve/main
RUN mkdir -p /opt/models/all-MiniLM-L6-v2 \
    && curl -fsSL "$HF/onnx/model.onnx" -o /opt/models/all-MiniLM-L6-v2/model.onnx \
    && curl -fsSL "$HF/vocab.txt"       -o /opt/models/all-MiniLM-L6-v2/vocab.txt
COPY --from=build /app .
RUN useradd --system --no-create-home --uid 10009 indexer
USER indexer
ENV INDEXER_HEALTH_HOST=0.0.0.0 \
    INDEXER_HEALTH_PORT=8009 \
    DOTNET_EnableDiagnostics=0
# Documentation only; the listen address is env-driven (INDEXER_HEALTH_HOST/PORT).
EXPOSE 8009
ENTRYPOINT ["dotnet", "OpdsRag.Indexer.dll"]
