# NexusExtract Gateway — 5-Minute Interview Demo Guide

A fast, repeatable walkthrough showing multi-source streaming, Kafka/S3 integration, DLQ self-service replay, distributed OpenTelemetry tracing in Jaeger, and grounded Gemini AI schema mapping.

---

## 1. One-Command Startup

Ensure **Docker Desktop** is running, then launch all 8 containers (`sqlserver`, `kafka`, `minio`, `sftp`, `jaeger`, `nexus-api`, `nexus-worker`, `nexus-ui`):

```powershell
docker compose up -d --build
```

*(Zero-Docker fallback: run `.\run-local.ps1` or `run-local.bat` to boot API + embedded Geneva mock + SQLite + In-Memory Bus on `http://localhost:5000` and Vite UI on `http://localhost:5173`.)*

### Service URLs

| Service | URL | Notes / Credentials |
| :--- | :--- | :--- |
| **React 19 Dashboard** | http://localhost:3000 | Nginx SPA + `/api/` reverse proxy |
| **Swagger / OpenAPI** | http://localhost:5000/swagger | Health endpoint: http://localhost:5000/health |
| **Jaeger Distributed Tracing** | http://localhost:16686 | Services: `NexusExtractGateway.Api`, `NexusExtractGateway.Worker` |
| **MinIO S3 Console** | http://localhost:9001 | Login: `minioadmin` / `minioadmin` |

---

## 2. Four Live Demo Scenarios (5 Minutes)

### Demo 1: Streaming Binary TCP Extraction $\rightarrow$ Kafka $\rightarrow$ MinIO S3 (60s)
1. Open **http://localhost:3000** $\rightarrow$ **Trigger Extract**.
2. Keep source **`GenevaSocket`** (`127.0.0.1:9100`, automatically routed to `nexus-api:9100` inside Docker) and select sink **`CloudStorageS3Minio`**.
3. Click **Launch Streaming Extraction Job**.
4. In **Live Monitor**, watch it move `Queued` $\rightarrow$ `Extracting` $\rightarrow$ `Completed` (`5,001` rows, `341.76 KB`, SHA-256 verified).
5. Open **MinIO Console** (`http://localhost:9001`), open bucket `nexus-enterprise-extracts`, and preview the uploaded `.csv`.

### Demo 2: Real SFTP Timeout $\rightarrow$ Retry $\rightarrow$ DLQ $\rightarrow$ Diagnose $\rightarrow$ Replay (90s)
1. In **Trigger Extract**, pick **`PartnerSftpDrop`** and set:
   ```json
   {
     "host": "sftp",
     "port": 22,
     "username": "partner_svc",
     "password": "SecuredPassword!",
     "inboundRemotePath": "/inbound",
     "outboundRemotePath": "/outbound",
     "pollingIntervalSeconds": 2,
     "maxPollingWaitSeconds": 10,
     "useLocalFileSystemEmulation": false
   }
   ```
2. Submit the job. The worker drops `REQ_<jobId>.ctl` into `/inbound` on `nexus-sftp`, times out waiting for `RESP_<jobId>.csv`, retries 3 times ($2\text{s} / 4\text{s} / 8\text{s}$), and lands in **`DeadLettered (DLQ)`**.
3. Click **Diagnose**: `DiagnosticService` classifies the root cause as `PartnerSftpTimeout` with actionable L1 support remediation.
4. *(Optional live recovery)* Drop the partner file into `nexus-sftp` and click **Replay** in the UI to watch it finish cleanly:
   ```powershell
   docker exec nexus-sftp sh -c "printf 'PartnerReference,Amount,Status\nPRT-01,12500.00,SETTLED\n' > /home/partner_svc/outbound/RESP_<JOB_ID_NO_HYPHENS>.csv"
   ```

### Demo 3: Cross-Service Waterfall Traces in Jaeger (60s)
1. Open **http://localhost:16686/search**.
2. Select **`NexusExtractGateway.Api`** and click **Find Traces**.
3. Open the latest `TriggerExtraction` trace to show all **6 linked spans** stitched via W3C `traceparent` across Kafka:
   `HTTP POST /api/v1/extractions/jobs` $\rightarrow$ `TriggerExtraction` $\rightarrow$ `Kafka.Publish extraction-jobs` $\rightarrow$ `Kafka.Consume extraction-jobs` $\rightarrow$ `ProcessExtractionJob` $\rightarrow$ `Kafka.Publish job-events`
4. Click **System Architecture** at the top to show the live `NexusExtractGateway.Api` $\rightarrow$ `NexusExtractGateway.Worker` service graph.

### Demo 4: Gemini 2.5 + RAG AI Schema Mapping with Human Approval (60s)
1. Open **AI Schema Assistant** in the React header.
2. Select **Ingram / Cisco Vendor Feed** (or **Medpace Clinical Trials Inventory**) and click **Analyze with Gemini AI**.
3. Show the confidence badges, RAG canonical field rationale, token/cost telemetry bar, override one mapping rule, and click **Approve & Save Canonical Mapping**.

---

## 3. Run Automated Unit Tests
```powershell
dotnet test tests/NexusExtract.UnitTests/NexusExtract.UnitTests.csproj
```

---

## 4. Further Architect Reading
* **ADRs:** [`docs/adr/README.md`](docs/adr/README.md) — 5 concise Architecture Decision Records
* **Failure & Backpressure Notes:** [`docs/FAILURE_AND_BACKPRESSURE.md`](docs/FAILURE_AND_BACKPRESSURE.md)
* **Full Architecture & Interview Encyclopedia:** [`docs/ENTERPRISE_ARCHITECT_AND_LEAD_INTERVIEW_ENCYCLOPEDIA.md`](docs/ENTERPRISE_ARCHITECT_AND_LEAD_INTERVIEW_ENCYCLOPEDIA.md)
