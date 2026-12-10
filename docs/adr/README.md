# Architecture Decision Records (ADRs)

Concise records capturing the key architectural trade-offs, alternatives evaluated, and known production boundaries in **NexusExtract Gateway**.

| ID | Decision | Status | Primary Trade-Off |
| :--- | :--- | :--- | :--- |
| [ADR-001](ADR-001-pull-based-async-streaming.md) | Pull-based `IAsyncEnumerable<DataChunk>` streaming + single-pass SHA-256 | Accepted | Bounded RAM & natural backpressure vs. 50 GB S3 ceiling at 5 MB parts |
| [ADR-002](ADR-002-pluggable-ports-and-adapters.md) | Clean Architecture Ports & Adapters (`IDataSourceAdapter` / `IFileSink` / `IMessageBus`) | Accepted | Protocol isolation & OCP extensibility vs. mapping boilerplate |
| [ADR-003](ADR-003-dapper-over-efcore-for-ingestion.md) | Dapper + `SequentialAccess` over EF Core for job/audit persistence | Accepted | Zero change-tracker overhead & raw throughput vs. manual SQL maintenance |
| [ADR-004](ADR-004-kafka-at-least-once-dlq-replay.md) | Kafka KRaft + manual commits, exponential retries, DLQ & Replay | Accepted | Resilient async decoupling vs. replay restarts from byte 0 (no Outbox/offset resume yet) |
| [ADR-005](ADR-005-otel-w3c-context-and-rag-hitl-ai.md) | OpenTelemetry OTLP W3C propagation & Grounded Gemini RAG with HITL approval | Accepted | Cross-service Jaeger waterfalls & safe AI mapping vs. `AlwaysOnSampler` trace volume |
