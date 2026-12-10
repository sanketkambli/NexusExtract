# ADR-003: Dapper + `CommandBehavior.SequentialAccess` for High-Volume Persistence

* **Status:** Accepted
* **Date:** 2026-12-10
* **Code:** [`JobRepository.cs`](../../src/NexusExtract.Infrastructure/Persistence/JobRepository.cs), [`GoTradeSybaseAdapter.cs`](../../src/NexusExtract.Adapters/GoTrade/GoTradeSybaseAdapter.cs)

## Context
During multi-gigabyte extractions, the worker emits status checkpoints and audit logs while `GoTradeSybaseAdapter` streams millions of database rows. Simultaneously, the platform must run on both SQLite (zero-setup standalone mode) and SQL Server 2022 (Docker/Cloud SQL).

## Decision
Use **Dapper** over raw `IDbConnection` (`SqlConnection` / `SqliteConnection`) for job metadata, diagnostic logs, and source health persistence, and configure `GoTradeSybaseAdapter` with `CommandBehavior.SequentialAccess | CommandBehavior.CloseConnection`.

## Alternatives Considered
1. **Entity Framework Core everywhere:** Rejected for streaming read/audit paths — `DbContext` change tracking, entity snapshotting, and LINQ materialization add significant memory and CPU overhead during high-frequency log writes and multi-million-row cursors.
2. **Provider-specific repositories (`SqlServerJobRepository` + `SqliteJobRepository`):** Deferrable while schema remains 3 tables; currently handled cleanly with lightweight provider branching in `InitializeSchema()` and `GetRecentJobsAsync()`.

## Consequences & Known Boundaries
* **Positive:** Minimal allocation per log write, direct streaming row-by-row database reads without rowset buffering, and automatic SQL Server database/table bootstrap with 30-attempt cold-start retry.
* **Negative / Trade-off:** No EF Core schema migrations history; DDL changes require updating raw T-SQL/SQLite scripts in `JobRepository.cs`. Currently `SchemaMappingService` stores AI mapping sessions in an in-memory `ConcurrentDictionary` rather than SQL persistence.
