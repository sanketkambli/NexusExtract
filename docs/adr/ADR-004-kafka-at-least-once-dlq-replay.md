# ADR-004: Kafka KRaft, Exponential Retries, Dead-Letter Queue & Replay

* **Status:** Accepted
* **Date:** 2026-12-10
* **Code:** [`KafkaMessageBus.cs`](../../src/NexusExtract.Infrastructure/Messaging/KafkaMessageBus.cs), [`ExtractionWorkerService.cs`](../../src/NexusExtract.Infrastructure/Services/ExtractionWorkerService.cs), [`ExtractionService.cs`](../../src/NexusExtract.Application/Features/Extractions/ExtractionService.cs)

## Context
Extractions over external TCP sockets, databases, and partner SFTP drops experience transient outages and SLA timeouts. Holding HTTP requests open fails for long-running transfers, while auto-committing queue offsets risks silent job loss on worker crashes.

## Decision
Decouple ingestion (`202 Accepted`) from execution via **Apache Kafka (KRaft mode)**:
* **Producer:** `Acks = Acks.All`, `EnableIdempotence = true`, partitioned/keyed by `CorrelationId`.
* **Consumer:** `EnableAutoCommit = false` — offset commits only after `handler(...)` completes, giving **At-Least-Once** delivery if a worker crashes mid-flight.
* **Retries & DLQ:** Failed jobs reschedule with exponential backoff ($2^{\text{attempt}}$ seconds: `2s, 4s, 8s`) up to `MaxRetries = 3`, then transition to `JobStatus.DeadLettered` and publish to `extraction-jobs-dlq`.
* **Self-Service Replay:** `POST /api/v1/extractions/jobs/{id}/replay` (`ResetForReplay`) resets retry state and re-enqueues the job under a new `replay-*` correlation ID.

## Alternatives Considered
1. **Synchronous API execution:** Unusable for multi-GB jobs and non-scaleable across worker pods.
2. **Kafka auto-commit + silent drop:** Faster to write, unacceptable for financial/regulated auditability.

## Consequences & Known Boundaries
* **Positive:** API stays fast and stateless; poisoned jobs never block healthy queue partitions; L1 support can diagnose (`DiagnosticService`) and replay failed jobs from the React UI.
* **Known Gaps (Next Hardening Iteration):**
  1. **No byte-offset resume yet:** Retries/replays reset `BytesExtracted = 0` and re-extract from the start (unsafe to claim mid-file checkpoint resume at 25 GB).
  2. **No Transactional Outbox / API `Idempotency-Key`:** SQL insert + Kafka publish are sequential calls, and duplicate `POST` calls create new jobs.
  3. **No Worker State Guard:** Redelivered Kafka messages do not short-circuit if `job.Status == Completed`.
