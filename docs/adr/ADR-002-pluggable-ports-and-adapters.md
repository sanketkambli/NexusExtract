# ADR-002: Clean Architecture Ports & Adapters for Sources, Sinks, and Buses

* **Status:** Accepted
* **Date:** 2026-12-10
* **Code:** [`DependencyInjection.cs`](../../src/NexusExtract.Infrastructure/DependencyInjection.cs), [`DataSourceAdapterFactory.cs`](../../src/NexusExtract.Adapters/DataSourceAdapterFactory.cs), [`FileSinkFactory.cs`](../../src/NexusExtract.Infrastructure/Sinks/FileSinkFactory.cs)

## Context
The platform must ingest heterogeneous protocols (raw TCP binary framing, relational cursors, async SFTP control-file drops, authenticated REST APIs), deliver to interchangeable targets (local/SMB disk or S3/GCS), and run both locally standalone (`InMemory` + SQLite) and containerized/cloud (`Kafka`/`PubSub` + SQL Server).

## Decision
Keep `NexusExtract.Domain` and `NexusExtract.Application` dependency-free and define core ports:
* `IDataSourceAdapter` (`GenevaSocketAdapter`, `GoTradeSybaseAdapter`, `PartnerSftpAdapter`, `GenericRestAdapter`)
* `IFileSink` (`LocalDiskSink`, `S3MinioCloudSink`)
* `IMessageBus` (`InMemoryMessageBus`, `KafkaMessageBus`, `GcpPubSubMessageBus`)

Concrete implementations self-register in DI and are resolved at runtime by factories (`IDataSourceAdapterFactory`, `IFileSinkFactory`), enforcing the Open-Closed Principle.

## Alternatives Considered
1. **`switch` statements inside `ExtractionWorkerService`:** Rejected — couples worker orchestration to transport SDKs (`Confluent.Kafka`, `AWSSDK.S3`, `SSH.NET`, `SqlClient`).
2. **Separate microservice repository per adapter:** Rejected — introduces premature multi-repo deployment overhead and dual-write coordination when a modular worker host scales horizontally via Kafka consumer groups.

## Consequences & Known Boundaries
* **Positive:** Adding a 5th source (e.g., Snowflake or IBM MQ) requires adding one `IDataSourceAdapter` class and one DI registration line—zero worker or controller changes. Same codebase runs zero-dependency locally (`run-local.ps1`) or distributed in Docker/Cloud Run.
* **Known Prototype Boundaries:** `GcpPubSubMessageBus` currently delegates locally to `InMemoryMessageBus` until wired to the native Google Cloud Pub/Sub client library, and `GoTradeSybaseAdapter` uses `Microsoft.Data.SqlClient` (TDS) rather than a proprietary Sybase ASE driver (`AdoNetCore.AseClient`).
