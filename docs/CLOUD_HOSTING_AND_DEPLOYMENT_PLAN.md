# Cloud Hosting & Public Deployment Decision Plan

> **Goal:** Move **NexusExtract Gateway** off your local Windows dev machine onto a shareable public `https://` URL for technical interviews and portfolio reviews—while keeping monthly cost at **$0 or < $10/mo** without losing architectural credibility.

---

## 1. Cost Traps in the Current Stack (Read Before Deploying!)

If you deploy the current [`docker-compose.yml`](../docker-compose.yml) or [`terraform/main.tf`](../terraform/main.tf) blindly to cloud providers, three components dominate cost and RAM:

| Component | Why It Gets Expensive / Heavy in Cloud | Smart Replacement for Public Showcase |
| :--- | :--- | :--- |
| **SQL Server 2022** | Cloud SQL for SQL Server (`db-custom-2-7680` + HA in `terraform/main.tf`) costs **~$400–$650+/mo**; local Docker container needs **2+ GB RAM** and **x86_64 CPU only**. | **Azure SQL Database Free Tier** ($0, 32 GB, native T-SQL — 0 code change!) or **Neon Postgres Free** ($0, 1 GB, add `Npgsql`) or **SQLite** ($0, already built-in). |
| **Apache Kafka (KRaft)** | JVM broker eats **1–1.5 GB RAM** idle; managed Confluent/MSK costs **$100+/mo** after trial credits expire. | **GCP Pub/Sub** ($0 Always Free up to 10 GB/mo) or **`InMemory` Channel Bus** ($0 inside combined API+Worker), OR **1 single 8 GB x86 VPS** (~$7–$8/mo) running real Kafka. |
| **Always-On Background Worker (`min=1`)** | `NexusExtract.Worker` polls continuously. Setting `min_instance_count = 1` on Cloud Run (`4 vCPU / 4 GB`) costs **~$150+/mo** even with zero visitors. | Run **API + In-Process Worker** (`Worker__RunInProcess=true`), OR wake worker via **GCP Pub/Sub HTTP Push** so Cloud Run scales to zero (`$0` idle), OR run on an always-on cheap VPS/Fly machine. |

---

## 2. Service-by-Service Hosting Matrix (Free vs. Cheap vs. Paid)

### A. Frontend (`client/` — React 19 + Vite Static SPA)

| Provider | Free Tier Specs & Limits | Paid Tier | Pros / Cons for NexusExtract | Recommendation |
| :--- | :--- | :--- | :--- | :--- |
| **Cloudflare Pages** | **$0/mo**: Unlimited static bandwidth & requests, 500 builds/mo, 100 custom domains, commercial use allowed. | $20/mo (Pro) | Best free static host; zero egress surprise; needs backend URL via `VITE_API_URL` (or Pages Function proxy). | **#1 Free Pick** |
| **Vercel (Hobby)** | **$0/mo**: 100 GB bandwidth/mo (hard pause if exceeded). **Non-commercial only.** | $20/user/mo | Instant GitHub PR previews; strict non-commercial rule & bandwidth cap. | Good backup |
| **Nginx container (VPS / Cloud Run)** | Included on VPS or Cloud Run quota. | Same as host | Zero CORS issues via `/api/` reverse proxy (`client/nginx.conf` already built!). | **#1 if using VPS** |

---

### B. Backend Compute (`NexusExtract.Api` + `NexusExtract.Worker` — .NET 10)

| Provider | Free Tier Specs & Limits | Paid Tier | Serverless Background Worker Caveat | Recommendation |
| :--- | :--- | :--- | :--- | :--- |
| **Hetzner Cloud VPS** *(x86_64)* | None (hourly billing). | **CX22** (2 vCPU, 4 GB RAM, 40 GB NVMe): **~€3.79–€4.51/mo** (~$4.50).<br>**CX32** (4 vCPU, 8 GB RAM): **~€7–€8/mo**. | **No cold starts, no CPU throttling.** CX32 runs **all 8 Docker containers** (including SQL Server + Kafka + MinIO + SFTP + Jaeger) with zero code changes! | **#1 Overall for Full Stack** |
| **Google Cloud Run** | **$0 Always Free**: 2M reqs, `180k` vCPU-sec, `360k` GiB-sec, 1 GB NA egress/mo. | Pay-per-use (~$0.000024/vCPU-s). | **Cold starts + CPU throttle when idle.** In request-based billing, background threads freeze after HTTP response returns! Fix: set `--no-cpu-throttling` or switch Worker to **Pub/Sub Push endpoint** (`/internal/worker/process`). | **#1 Free Cloud-Native (GCP)** |
| **Azure Container Apps** | **$0 Always Free grant**: 2M HTTP reqs, `180k` vCPU-sec, `360k` GiB-sec/mo. | Consumption pay-per-use. | Same scale-to-zero behavior; pairs naturally with **Azure SQL Free Tier**. | Strong Azure alternative |
| **Fly.io** | Free usage allowance up to **$5/mo** (credit card required). | Starts ~$2–$4/mo per small shared VM + $0.15/GB volume. | Runs persistent background threads + local SQLite volume without 15-min sleep traps; 256–512 MB RAM requires lightweight DB/no Kafka JVM. | Best cheap PaaS VM |
| **Render** | **$0 Hobby**: 750 hrs/mo. | Starts **$7/mo** always-on (`512 MB`). | **Spins down after 15 mins idle** (~30–60s cold start when interviewer clicks link!). Ephemeral disk wipes SQLite on deploy. | Avoid for live demos unless paid ($7+) |
| **Railway** | **$0 Free**: $5/mo credit, **sleeps after 5–10 mins**, max 0.5 GB RAM / 0.5 GB disk. | **$5/mo Hobby** + usage. | Good DX for Git push deploys; 0.5 GB RAM on free tier cannot run SQL Server or Kafka. | Paid Hobby ($5+) only |
| **Oracle Cloud (OCI) Always Free ARM** | **$0/mo Always Free**: Up to `2–4 ARM OCPUs`, `12–24 GB RAM`, `200 GB` block storage, `10 TB` egress. | Pay-As-You-Go (only billed above free quota). | Huge free RAM for Docker Compose, **but:** `mssql/server:2022` is **x86_64-only** (won't run natively on ARM) and free-tier capacity often requires upgrading to PAYG. | Great $0 VM if swapping SQL Server |

---

### C. Database (`ExtractionJobs`, `JobExecutionLogs`, `DataSources`)

| Service | Free Tier Limits | Paid Tier | Compatibility with Current `JobRepository.cs` | Recommendation |
| :--- | :--- | :--- | :--- | :--- |
| **Azure SQL Database (Free Offer)** | **$0/mo Lifetime Free** (up to 10 DBs/sub): `100,000` vCore-sec + `32 GB` data + `32 GB` backup/mo. | Serverless auto-pause or PAYG. | **100% Native (`Database:Provider = SqlServer`). Zero code changes!** Automatically pauses when idle (1st query after pause takes ~30–60s to wake). | **#1 Free Managed SQL Server** |
| **Neon Postgres** | **$0/mo**: `1 GB`/project, `100` CU-hrs/mo, scales to zero (~300ms wake), **never deletes or pauses for 7 days**. | From $19/mo (Launch). | Requires adding `Npgsql` branch in `JobRepository.cs` (~30 lines). Ultra-fast wake (~300ms vs Azure SQL ~30s). | **#1 Free Cloud DB (if adding Npgsql)** |
| **Supabase Postgres** | **$0/mo**: `500 MB` DB storage. | $25/mo (Pro). | Same (`Npgsql` needed). **Pauses after 7 days inactivity** (must ping weekly via GitHub Actions). | Good if already using Supabase |
| **SQLite (Persistent Volume)** | **$0/mo** (embedded file). | Volume cost only (~$0.15/GB on Fly/VPS). | **100% Native (`Database:Provider = Sqlite`).** Zero network latency; bad only for multi-container horizontal scaling. | **#1 Zero-Setup Single-Node** |
| **Render Postgres** | **$0** for 30 days only. | $7+/mo. | **Expires and deletes data after 30 days on free tier.** | **Do NOT use Free tier** |
| **GCP Cloud SQL (SQL Server)** | **No Free Tier.** | **~$400–$650+/mo** (Prod HA). | Native, but prohibitively expensive for a portfolio project. | **Avoid unless employer-funded** |

---

### D. Messaging / Event Bus

| Service | Current Status & Free Tier | Paid Tier | Notes | Recommendation |
| :--- | :--- | :--- | :--- | :--- |
| **Google Cloud Pub/Sub** | **$0 Always Free**: `10 GB`/month messages. | $40/TiB after 10 GB. | Native GCP resume alignment! Needs wiring real `Google.Cloud.PubSub.V1` client in `GcpPubSubMessageBus.cs` (currently delegates to `InMemoryMessageBus`). | **#1 Free Cloud Event Bus** |
| **In-Memory `Channel<T>` Bus** | **$0/mo** (built-in). | Free | Zero RAM overhead; works today when `Worker:RunInProcess=true`; no cross-restart durability. | **#1 for $0 Single-Container Demo** |
| **Self-Hosted Kafka KRaft** | **$0** software (Docker). | Uses ~1–1.5 GB RAM on VPS. | Real Kafka wire protocol & consumer groups; requires 4–8 GB VPS. | **#1 on Hetzner VPS** |
| **Redpanda Serverless** | **$100 trial credits (30 days)** — *no free-forever tier*. | Pay-per-throughput. | Kafka-compatible without running JVM locally, but becomes paid after 30 days. | Trial only |
| **Confluent Cloud** | **$400 trial credits (30 days)** — *no free-forever tier*. | Usage-based. | Industry-standard managed Kafka; expensive once trial credits expire. | Trial only |
| **CloudAMQP (RabbitMQ)** | **$0/mo** (*Little Lemur*): `1M` msgs/mo (deleted after 2 mos zero traffic). | $19+/mo. | AMQP queue semantics, not Kafka log semantics (requires RabbitMQ adapter). | Alternative queue |
| ~~Upstash Kafka~~ | **DISCONTINUED** (Shut down March 11, 2025). | N/A | Do not plan around Upstash Kafka. | Deprecated |

---

### E. Object Storage (S3/GCS File Sync Sink) & Observability

| Category | Service | Free Tier Limits | Paid Tier | Fit with NexusExtract |
| :--- | :--- | :--- | :--- | :--- |
| **Object Storage** | **Cloudflare R2** | **10 GB/mo free**, `1M` Class A / `10M` Class B ops, **$0 egress fees**. | $0.015/GB-mo. | **#1 Free Pick:** S3-compatible! Works with `S3MinioCloudSink.cs` (`AWSSDK.S3`) with **0 code changes** (just change `ServiceUrl` & keys). |
| **Object Storage** | **Google Cloud Storage** | **5 GB/mo Always Free** (`us-central1`/`us-east1`/`us-west1`), `1 GB` egress/mo. | ~$0.02/GB-mo. | Works via GCS S3-interop HMAC keys or native SDK. |
| **Observability** | **Grafana Cloud Free** | **10k metric series**, **50 GB logs/traces**, 14-day retention (**$0/mo**). | $19+/mo (Pro). | **#1 Free Pick:** Receives OTLP directly from `DependencyInjection.cs`! Replaces self-hosted Jaeger & lets you embed/share live dashboards. |
| **Observability** | **Google Cloud Trace** | First **2.5M spans/mo free** (if deployed on GCP). | $0.20 / million spans. | Zero-config inside Cloud Run. |
| **AI (Gemini)** | **Google AI Studio (Gemini API)** | Free rate-limited tier for `gemini-2.5-flash` + offline **Semantic RAG Fallback** ($0). | $0.075 / 1M input tokens. | Built-in fallback guarantees 100% uptime even if rate-limited. |

---

## 3. Recommended Deployment Architectures (Pick One)

### Architecture Option A: **$0/Month Cloud-Native Serverless ("Zero Cost, Resume Maximum")**
Best if you want **0 monthly bill** and want interviewers to see **Cloudflare + GCP/Azure + Grafana Cloud** in production.

```mermaid
flowchart LR
    USER["Interviewer Browser"] -->|HTTPS| CF["Cloudflare Pages ($0)\nReact 19 SPA"]
    CF -->|REST API| CR["GCP Cloud Run / Azure Container Apps ($0 Free Tier)\nNexusExtract.Api (In-Process Worker + Geneva Mock)"]
    CR -->|Dapper T-SQL| AZSQL[("Azure SQL Free Tier ($0)\nor SQLite / Neon Postgres")]
    CR -->|S3 Multipart| R2[("Cloudflare R2 ($0 / 10GB)\nZero-Egress S3 Bucket")]
    CR -->|OTLP HTTP| GRAFANA["Grafana Cloud Free ($0)\nTraces + Metrics"]
    CR -->|JSON Schema| GEM["Gemini 2.5 Flash\n(Free Tier / RAG Fallback)"]
```

* **Monthly Cost:** **$0.00/mo** (no expiring 30-day DB!).
* **Trade-offs & Prep Needed (~2–3 hours code/config work):**
  1. Enable CORS for your `https://nexusextract.pages.dev` domain in `Program.cs`.
  2. Point `S3MinioCloudSink` default config to **Cloudflare R2** endpoint + `RequestChecksumCalculation` compatibility check (`AWSSDK.S3` v3.7.415 works with R2 when `DisablePayloadSigning` / `ServiceURL` set).
  3. Add basic **Demo Guard / Auth** (API key or simple read-only guest mode + rate limiting so strangers cannot spam Gemini tokens or fill your 10 GB bucket!).
  4. **Cold-start caveat:** Azure SQL Free pauses when idle (~30–60s first wake) OR Neon Postgres wakes in ~300ms (requires small `Npgsql` addition). Also on Cloud Run, set `--cpu-boost` and run jobs fast/via `--no-cpu-throttling` (or Cloud Run Pub/Sub push) so async background tasks aren't throttled after HTTP `202` returns!

---

### Architecture Option B: **~$5–$8/Month All-In-One VPS ("Zero Compromise Full Stack")**
Best if you want **100% real SQL Server 2022 + real Apache Kafka + real MinIO + real SFTP + real Jaeger** running live on your custom domain (`https://nexus.yourdomain.com`) with **zero cold starts**.

```mermaid
flowchart TB
    USER["Interviewer Browser"] -->|Auto HTTPS / TLS| CADDY["Caddy Reverse Proxy (:443)"]
    subgraph VPS ["Hetzner CX32 (4 vCPU, 8 GB RAM — ~€7.50/mo)"]
        CADDY --> UI["nexus-ui (Nginx)"]
        CADDY --> API["nexus-api (.NET 10 + Geneva :9100)"]
        CADDY -->|Basic Auth Protected| JAEGER["Jaeger UI"]
        CADDY -->|Basic Auth Protected| MINIO_UI["MinIO Console"]
        API --> KAFKA["Kafka KRaft"] --> WORKER["nexus-worker"]
        WORKER --> SQL[("SQL Server 2022")]
        WORKER --> MINIO[("MinIO S3")]
        WORKER --> SFTP["Partner SFTP"]
    end
```

* **Monthly Cost:** **~€7.50/mo (~$8 USD/mo)** on Hetzner CX32 (`8 GB` RAM runs all 8 containers comfortably), or **~€4.50/mo** on CX22 (`4 GB` RAM if using SQLite/Postgres instead of SQL Server).
* **Trade-offs & Prep Needed (~1–2 hours):**
  1. Zero application architecture changes needed — runs your exact tested Docker Compose topology.
  2. Add **Caddy** container to `docker-compose.prod.yml` for automatic Let's Encrypt HTTPS certificates + Basic Auth protection in front of `/swagger`, Jaeger, and MinIO Console.
  3. Set up GitHub Actions CD to SSH/deploy on push to `main`.

---

### Architecture Option C: **$0/Month Hybrid ("Azure SQL Free + Fly.io / Cloud Run + Cloudflare Pages")**
* If you want **no cold-start background throttling** without paying for an 8 GB VPS:
  * **Frontend:** Cloudflare Pages (**$0**)
  * **Backend (`API + Worker`):** Fly.io 1x 512MB/1GB shared VM (within **$5/mo free allowance** if card added, or ~$3/mo) — **never throttles background threads!**
  * **Database:** Azure SQL Free (**$0**) or Neon Postgres (**$0**)
  * **Storage:** Cloudflare R2 (**$0**)
  * **Observability:** Grafana Cloud Free (**$0**)

---

## 4. Security & Hygiene Before Sharing a Public URL

Before exposing any URL on your resume, GitHub, or LinkedIn:
1. **Protect Expensive / Destructive Endpoints:**
   * Put `DemoAuth` / Read-Only vs Operator Passcode (e.g., `X-Demo-Passcode` header or login gate) on:
     * `POST /api/v1/schema-mapping/analyze` (prevents Gemini API quota abuse)
     * `POST /api/v1/extractions/jobs` and `/replay` (prevents arbitrary host scanning / SSRF against internal endpoints or filling S3 storage!)
   * Restrict `GenevaSocket` / `PartnerSftpDrop` / `GenericRestApi` `POST` inputs in public demo mode (allowlist only approved mock/container targets so attackers cannot use your API for SSRF!).
2. **Protect Infrastructure UIs:** Never expose SQL Server `:1433`, Kafka `:9092`, or SFTP `:2222` to the public internet. Put Jaeger & MinIO Console behind reverse-proxy authentication or share screenshots/read-only Grafana links.
3. **Cap Storage & Job Size in Public Demo:** Enforce max synthetic records/job retention (auto-cleanup old files after 24h) so free storage tiers (`5–10 GB`) never fill up.
4. **Revoke Old Secrets:** Ensure `GEMINI_API_KEY`, R2 keys, and DB passwords live strictly in platform Secret Managers / `.env` (never in `appsettings.json` or Git).

---

## 5. Step-by-Step Decision Checklist

Answer these 3 questions to lock in the deployment plan:
1. **Budget preference:** Strictly **$0/month** (Option A / C) OR okay with **~$5–$8/month** for zero compromises + always-warm SQL Server & Kafka (Option B)?
2. **Cloud preference for interviews:** Do you already have **GCP** ($300 trial / Always Free), **Azure** (for Azure SQL Free + Container Apps), **Cloudflare**, or a **VPS** account?
3. **Do you own a custom domain** (e.g., `sanketkambli.dev` — ~$10/yr) or prefer default provider subdomains (`*.pages.dev`, `*.run.app`)?
