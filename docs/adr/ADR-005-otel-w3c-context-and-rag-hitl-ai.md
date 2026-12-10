# ADR-005: OpenTelemetry W3C Propagation & Grounded Gemini RAG with HITL Governance

* **Status:** Accepted
* **Date:** 2026-12-10
* **Code:** [`DependencyInjection.cs`](../../src/NexusExtract.Infrastructure/DependencyInjection.cs), [`CorrelationIdMiddleware.cs`](../../src/NexusExtract.Api/Middleware/CorrelationIdMiddleware.cs), [`GeminiAiService.cs`](../../src/NexusExtract.Infrastructure/Ai/GeminiAiService.cs), [`RagKnowledgeBase.cs`](../../src/NexusExtract.Infrastructure/Ai/RagKnowledgeBase.cs)

## Context
1. Asynchronous Kafka decoupling breaks standard HTTP tracing unless trace context crosses broker boundaries. Furthermore, Kestrel creates an ambient unrecorded `Activity` when AspNetCore instrumentation isn't active, causing OpenTelemetry's default `ParentBasedSampler` to silently drop custom `ActivitySource` spans.
2. Partner onboarding requires mapping arbitrary vendor columns (`VND_PART_NO`, `NET_COST_USD`) to canonical enterprise schemas without LLM hallucinations or unapproved schema mutations.

## Decision
1. **End-to-End W3C Trace Propagation:** Configure `.SetSampler(new AlwaysOnSampler())` on `NexusObservability.ActivitySource`, initialize clean root spans in `CorrelationIdMiddleware` (respecting incoming `traceparent` if supplied), inject W3C `traceparent`/`tracestate` into Kafka message headers, extract them via `ActivityContext.TryParse` in the worker, and export via OTLP HTTP/Protobuf (`http://jaeger:4318`) with distinct `OTEL_SERVICE_NAME` values (`NexusExtractGateway.Api` and `NexusExtractGateway.Worker`).
2. **Grounded AI + Human-in-the-Loop (HITL):** Prompt **Gemini 2.5 Flash** using `response_mime_type: "application/json"` with strict `response_schema`, grounded in `RagKnowledgeBase` canonical definitions (`v4.2`), with deterministic semantic fallback when offline and mandatory operator approval (`/approve`) before saving.

## Consequences & Known Boundaries
* **Positive:** Jaeger displays a single linked 6-span trace across API $\rightarrow$ Kafka $\rightarrow$ Worker (`System Architecture` dependency graph populated automatically), and AI suggestions are type-safe, cost-tracked (tokens + USD), and always demoable offline.
* **Negative / Trade-off:** `AlwaysOnSampler` records 100% of `/api` spans (in high-volume production, move to head/tail ratio sampling). Currently OTLP exports traces to Jaeger while custom `Meter` metrics export to stdout ConsoleExporter (adding Prometheus/OTel Collector enables unified metrics scraping).
