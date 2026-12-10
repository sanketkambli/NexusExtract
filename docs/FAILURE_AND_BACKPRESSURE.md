# System Topology, Failure Modes & Backpressure Notes

## 1. Control Plane, Data Plane & Observability Diagram

```mermaid
flowchart TB
    subgraph CONTROL ["Control & Ingestion Plane"]
        UI["React 19 UI :3000 (Nginx Proxy)"] -->|REST + X-Correlation-ID| API["NexusExtract.Api :5000"]
        API -->|AddJob / UpdateStatus (Dapper)| SQL[("SQL Server 2022 :1433\n(or SQLite Standalone)")]
        API -->|Publish JobQueued + traceparent| KAFKA["Kafka KRaft :9092\n(Topics: extraction-jobs, job-events, extraction-jobs-dlq)"]
        API -->|Analyze / Approve| AI["Gemini 2.5 + RagKnowledgeBase"]
    end

    subgraph DATA ["Data Plane (Pull-Based Streaming, Bounded RAM)"]
        KAFKA -->|Consume (Manual Offset Commit)| WORKER["NexusExtract.Worker"]
        GENEVA["Geneva TCP :9100"] -->|"[4B Len][Payload]"| WORKER
        SYBASE["GoTrade DB"] -->|"SequentialAccess (5k rows/chunk)"| WORKER
        SFTP["Partner SFTP :2222"] -->|"REQ_.ctl -> Poll RESP_.csv (64KB)"| WORKER
        REST["Partner REST API"] -->|"ResponseHeadersRead (32KB)"| WORKER

        WORKER -->|"IAsyncEnumerable<DataChunk> + Incremental SHA-256"| DISK["LocalDiskSink\n(128KB Async -> .tmp -> .csv)"]
        WORKER -->|"5MB Multipart UploadPartAsync"| MINIO["MinIO / S3 / GCS :9000"]
    end

    subgraph OBS ["Observability Plane"]
        API -->|OTLP HTTP :4318| JAEGER["Jaeger UI :16686\n(6-Span Cross-Service Waterfalls)"]
        WORKER -->|OTLP HTTP :4318| JAEGER
        WORKER -.->|Throttled 2s or 5MB| SQL
    end
```

---

## 2. Pull-Based Backpressure & Memory Profile

### How Backpressure Works (`IAsyncEnumerable<DataChunk>`)
Unlike push pipelines that buffer into unbounded queues, `ExtractionWorkerService` passes the source `IAsyncEnumerable<DataChunk>` directly into `IFileSink.WriteStreamAsync(...)`. Every read is **consumer-paced**:

1. `S3MinioCloudSink` / `LocalDiskSink` executes `await foreach (var chunk in stream)`.
2. The adapter does **not** read the next TCP frame (`GenevaSocketAdapter`), database batch (`GoTradeSybaseAdapter`), or SFTP block (`PartnerSftpAdapter`) until the sink's `await fileStream.WriteAsync(...)` or `await s3Client.UploadPartAsync(...)` completes.
3. If MinIO/S3 or disk I/O stalls, `await foreach` suspends, filling the OS TCP receive window and throttling the upstream sender at the transport layer without heap buildup.

### Measured Memory & Throughput Constants (Verified in Source)

| Stage / Component | Buffer / Chunk Size | Memory & Scale Behavior |
| :--- | :--- | :--- |
| **`GenevaSocketAdapter`** | 1 frame (`[4B len][payload]`) | Allocates `byte[frameLength]` per frame; flat memory when frames are KB–few MB. |
| **`GoTradeSybaseAdapter`** | `5,000` rows/chunk | `CommandBehavior.SequentialAccess`; clears `StringBuilder` per chunk. Default `CommandTimeout = 300s`. |
| **`PartnerSftpAdapter`** | `64 KB` read buffer | Streams via SSH.NET `client.OpenRead`; safe for 20–30+ GB files. |
| **`GenericRestAdapter`** | `32 KB` read buffer | `HttpCompletionOption.ResponseHeadersRead`; avoids buffering HTTP response body. |
| **`LocalDiskSink`** | `128 KB` async `FileStream` | Single-pass `IncrementalHash(SHA256)`; `.tmp` write $\rightarrow$ atomic `File.Move`. |
| **`S3MinioCloudSink`** | `10 MB` `MemoryStream`, `5 MB` flush | Uploads via `InitiateMultipartUploadAsync` / `UploadPartAsync`. **Max object size = 50 GB** (`10,000 parts * 5 MB`). |
| **DB Progress Checkpoints** | Every `2s` or `5 MB` | Throttled updates prevent SQL Server lock escalation during high-speed transfers. |

---

## 3. Failure Matrix & Recovery Guarantees

| Failure Scenario | Current System Behavior | Remediation / Next Hardening Step |
| :--- | :--- | :--- |
| **Transient source / network drop** | Worker catches exception, increments `RetryCount`, logs `Warning` (`RetryScheduled`), and re-queues via `Task.Run` after $2^{\text{attempt}}$ seconds (`2s, 4s, 8s`). | Move retry delay from in-memory `Task.Delay` to Kafka retry topic / scheduled queue so pending retries survive worker restarts. |
| **Partner SFTP SLA timeout (`30s`)** | `PartnerSftpAdapter` throws `TimeoutException` after `MaxPollingWaitSeconds`; after 3 retries, job moves to `DeadLettered` and publishes to `extraction-jobs-dlq`. | Support views `PartnerSftpTimeout` in Diagnostics Console, drops/confirms partner file, and clicks **Replay**. |
| **S3 multipart failure mid-upload** | `S3MinioCloudSink` calls `AbortMultipartUploadAsync` in `catch` so incomplete parts don't leak billed cloud storage. | Persist `UploadId` + completed `PartETag` list to enable mid-file part resume on retry. |
| **Worker crash / SIGKILL mid-stream** | `KafkaMessageBus` sets `EnableAutoCommit = false`, committing offset only *after* handler returns. Uncommitted job is redelivered by Kafka (**At-Least-Once**). | Add worker idempotency guard (`if Status == Completed`) + deterministic disk filenames + Outbox table for exact-once job dispatch. |
| **Crash during `25 GB` extract at `22 GB`** | Retries & `/replay` call `ResetForReplay()`, resetting progress to `0` and **re-extracting from byte/row 0**. | Persist `(lastKeysetCursor / byteOffset / S3 UploadId)` checkpoints so adapters resume via `WHERE Id > @Cursor` or HTTP/SFTP offset. |
| **Duplicate `POST /jobs` HTTP call** | Creates a new `ExtractionJob` row and publishes a new Kafka event. | Enforce `Idempotency-Key` header uniqueness on `ExtractionJobs`. |
| **Dead-lettered job root-cause triage** | `DiagnosticService` classifies `Failed` and `DeadLettered` jobs across `DatabaseConcurrency` (Sybase 1205), `Authentication`, `SourceProtocolError`, `PartnerSftpTimeout`, `StorageSinkError`, and `DataIntegrityError`. | Supports third-party M2M self-triage via `GET /api/v1/extractions/jobs/{id}/diagnostics`. |
