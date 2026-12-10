# ADR-001: Pull-Based `IAsyncEnumerable<DataChunk>` Streaming & Single-Pass Hashing

* **Status:** Accepted
* **Date:** 2026-12-10
* **Code:** [`IDataSourceAdapter.cs`](../../src/NexusExtract.Domain/Interfaces/IDataSourceAdapter.cs), [`IFileSink.cs`](../../src/NexusExtract.Domain/Interfaces/IFileSink.cs), [`LocalDiskSink.cs`](../../src/NexusExtract.Infrastructure/Sinks/LocalDiskSink.cs), [`S3MinioCloudSink.cs`](../../src/NexusExtract.Infrastructure/Sinks/S3MinioCloudSink.cs)

## Context
Enterprise extracts (Geneva trade positions, Sybase history, partner settlement drops) can span tens of gigabytes. Buffering entire payloads in memory causes OOM crashes and Gen 2 GC stalls, while staging full intermediate files on disk doubles storage I/O and breaks stateless Cloud Run containers.

## Decision
Use pull-based reactive streaming via `IAsyncEnumerable<DataChunk>` (`ReadOnlyMemory<byte>`) piped directly from source adapters into sinks, paired with in-flight `IncrementalHash(HashAlgorithmName.SHA256)` checksum calculation.

* **`LocalDiskSink`:** Writes directly to a `.tmp` file via a `128 KB` async `FileStream`, computes SHA-256 on each span, then atomically moves `.tmp` $\rightarrow$ `.csv`.
* **`S3MinioCloudSink`:** Reuses a single `MemoryStream(10 MB)` part buffer and flushes `UploadPartAsync` every `5 MB`.

## Alternatives Considered
1. **Materialize to `byte[]` / temporary staging file first:** Rejected — causes OOM at multi-GB scale and requires a second full read pass for SHA-256.
2. **Push-based `Channel<DataChunk>` between adapter and sink:** Viable for decoupling I/O concurrency, but requires explicit bounded capacity tuning per adapter; `IAsyncEnumerable` achieves natural consumer-paced backpressure with simpler control flow.

## Consequences & Known Boundaries
* **Positive:** Memory remains flat per job regardless of total stream size; slow sinks automatically suspend upstream reads via `await foreach`.
* **Negative / Trade-off:** Adapters currently allocate a fresh `byte[]` per chunk (`64 KB` SFTP, `32 KB` REST, variable Geneva frame) rather than pooling via `ArrayPool<byte>.Shared`, causing minor Gen 0 churn at very high throughput.
* **Hard Scale Limit:** S3 multipart permits at most `10,000` parts. At a `5 MB` flush threshold, single-object max size is **50 GB** (`20–30 GB` succeeds; `100+ GB` requires increasing part size to `32–64 MB`).
