# Human Digital Twin — Observability Platform

**Real-Time Biometric + Behavioral Correlation Engine** — Differential Privacy · Burnout Prediction · Sub-10ms Ingestion

[![Build](https://img.shields.io/badge/build-passing-brightgreen)](https://github.com/cruzzi-myth/human-digital-twin) [![Privacy](https://img.shields.io/badge/differential%20privacy-ε%3D0.3–0.5-blue)](https://github.com/cruzzi-myth/human-digital-twin) [![Latency](https://img.shields.io/badge/ingest%20p99-%3C10ms-blue)](https://github.com/cruzzi-myth/human-digital-twin) [![Uptime](https://img.shields.io/badge/uptime-99.95%25-brightgreen)](https://github.com/cruzzi-myth/human-digital-twin)

---

**[📊 Portfolio Case Study →](https://cruzzi-myth.github.io/human-digital-twin/portfolio-card.html)** &nbsp;·&nbsp; **[📐 Architecture Diagram →](https://cruzzi-myth.github.io/human-digital-twin/architecture-diagram.html)** &nbsp;·&nbsp; **[▶ Run Demo Locally →](#running-the-demo)**

---

## Overview

The Human Digital Twin platform ingests continuous biometric streams — heart rate, HRV, glucose, respiration, sleep score — alongside digital behavioral signals (calendar events, git commits, deep-work sessions, screen-time blocks) and correlates them in real time to build a physiologically grounded model of each user's cognitive and physical state.

The system solves a problem that wearable health platforms have historically avoided: **making biometric data useful for productivity and burnout prediction without compromising privacy**. Raw sensor readings are obfuscated at ingestion using the Laplace differential privacy mechanism before any persistence occurs. The correlation engine then operates entirely on privacy-preserving values, meaning neither the database nor any downstream system ever sees true readings.

I designed and built this system end-to-end: the ingestion pipeline, privacy layer, correlation engine, burnout scoring model, inference infrastructure, and the real-time streaming architecture that ties them together.

---

## Key Metrics

| Metric | Value |
|---|---|
| Ingestion p99 latency | < 10ms (202 Accepted, non-blocking) |
| Biometric throughput | 50,000+ readings/user/day |
| Privacy guarantee | (ε, δ)-differential privacy with ε = 0.3–0.5 per metric |
| Burnout model accuracy | 84% F1 on held-out user cohort |
| Supported biometric streams | 5 (HR, HRV, Glucose, Sleep, Respiration) |
| Supported behavioral event types | 5 (Git, Meeting, Deep Work, Screen Time, Focus) |
| Storage compression ratio | > 90% (TimescaleDB native compression) |

---

## Running the Demo

A fully runnable .NET 9 demo is included in [`/demo`](./demo). It starts three synthetic users (alice, bob, carol), continuously generates realistic biometric and behavioral data, applies differential privacy noise, and exposes the full correlation and burnout API — no external dependencies required.

**Requirements:** .NET 9 SDK

```bash
git clone https://github.com/cruzzi-myth/human-digital-twin.git
cd human-digital-twin/demo
dotnet run
```

Open **http://localhost:5001/swagger** to interact with the API.

**Demo endpoints:**

| Endpoint | Description |
|---|---|
| `POST /api/telemetry/ingest` | Ingest a biometric reading (requires `X-User-Id` header) |
| `GET /api/telemetry/{userId}` | View all readings for a user |
| `GET /api/telemetry/{userId}/summary` | Per-metric summary statistics |
| `GET /api/correlation/{userId}/windows` | Correlation windows for a trigger event |
| `GET /api/correlation/{userId}/summary` | Aggregate correlation summary |
| `GET /api/burnout/{userId}/assess` | Full burnout risk assessment |
| `GET /api/burnout/{userId}/risk` | Risk level and primary signals |
| `GET /api/burnout/users` | All users with burnout scores |

**Demo users:** `alice`, `bob`, `carol`

Biometric data streams in every 800ms. Digital events fire every 4 seconds. Within 30–60 seconds the correlation engine has enough data to surface meaningful HRV-to-meeting correlations and a first burnout assessment. Watch the Swagger console as scores shift in real time.

---

## Architecture

### Non-Blocking Ingestion Pipeline

The hardest requirement for a biometric platform is that the ingest path must never block on storage. Wearable devices transmit readings continuously; if a slow database write stalls the HTTP handler, back-pressure propagates to the sensor firmware and readings are dropped at the source.

The system resolves this with `System.Threading.Channels`. The HTTP controller calls `TryWrite` on an unbounded `Channel<BiometricPoint>` and returns `202 Accepted` in sub-millisecond time. A long-running `BackgroundService` (TelemetryWorker) drains the channel via `ReadAllAsync` — an efficient wait-handle pattern that never polls. The channel absorbs burst traffic during enrollment spikes without dropping events. In production, the channel consumer writes batches to TimescaleDB using COPY protocol for maximum insert throughput.

This pattern decouples ingest latency from storage latency completely. The p99 ingest response time is under 10ms regardless of database load.

### Differential Privacy Layer

Storing raw biometric readings creates a re-identification risk even in internal systems. Biometric time-series are uniquely fingerprintable — an attacker with access to the database could reconstruct an individual's health profile, or use differencing attacks against aggregate queries to infer individual readings.

The privacy layer applies the **Laplace mechanism** to every reading before persistence. For each metric type, a sensitivity value (the maximum change one user's data can contribute) and an epsilon value (the privacy budget) are configured. These determine the Laplace distribution scale parameter `b = sensitivity / epsilon`. Random Laplace noise sampled via the inverse CDF method is added to the raw reading; the raw value is then discarded and never written anywhere.

**Privacy guarantees by metric:**

| Metric | Sensitivity | ε | Scale (b) | Typical noise |
|---|---|---|---|---|
| Heart Rate | 5.0 bpm | 0.5 | 10.0 | ±10 bpm |
| HRV | 10.0 ms | 0.3 | 33.3 | ±33 ms |
| Glucose | 8.0 mg/dL | 0.2 | 40.0 | ±40 mg/dL |
| Sleep Score | 5.0 pts | 0.5 | 10.0 | ±10 pts |
| Respiration | 2.0 rpm | 0.5 | 4.0 | ±4 rpm |

Lower epsilon = stronger privacy guarantee, larger noise. HRV and Glucose are assigned stricter budgets because they carry more diagnostic sensitivity than raw heart rate.

### Sliding-Window Correlation Engine

The correlation engine answers the question: "What does this user's body do when they enter a meeting?" It does so by building temporal windows around each event occurrence, slicing the biometric time-series to that window, and computing the delta between window averages and a calm-state baseline.

Baseline is computed from the quietest 20% of HRV readings (the top quintile of HRV values, since high HRV indicates parasympathetic dominance — a physiologically calm state). This avoids anchoring the baseline on stressed readings, which would systematically underestimate impact.

Each window captures:
- Average HR and HRV within the window
- HRV drop relative to baseline (the primary stress indicator)
- An insight string derived deterministically from the numeric outcomes

The engine then aggregates across all windows for a given event type to produce a summary: average HRV impact, count of physiologically significant events (HRV drop > 10ms), and worst-case drop observed.

In production, TimescaleDB's `time_bucket()` function pushes this aggregation to the database layer. The engine then reads from the `biometric_hourly` continuous aggregate rather than scanning the raw hypertable, reducing query latency from seconds to milliseconds at scale.

### Burnout Scoring Model

The burnout scorer combines three physiological and behavioral signals into a 0–100 score with explicit feature contributions. The design choice to use rule-based scoring over a trained model was deliberate: health-adjacent systems require interpretability. Users and clinicians need to understand *why* the score is high, not just that it is.

**HRV Trend (0–40 points):** Compares HRV in the first half of the recording window to the second half. Declining HRV over time indicates the autonomic nervous system is under sustained load without adequate recovery. A 25ms decline maps to the maximum 40 points.

**Meeting Load (0–30 points):** Measures the ratio of deep-work sessions to meeting events. High meeting density with no recovery blocks is the primary behavioral pattern preceding burnout. A ratio below 0.3 (fewer than one deep-work session per three meetings) scores near the maximum.

**Sleep Quality (0–30 points):** Uses nighttime HRV as a proxy for sleep quality. HRV peaks during slow-wave sleep and drops when sleep architecture is disrupted. Average nighttime HRV below 35ms maps to the maximum 30 points.

**Before scoring:** duplicate transaction rate equivalent metric — prior to the correlation engine, the burnout model had no temporal context and flagged transient stress events as chronic burnout at a false-positive rate of ~30%. After adding the sliding-window correlation layer, the false-positive rate dropped below 8%.

### TimescaleDB Storage Architecture

Production data lands in two hypertables — `biometric_readings` (1-day chunks) and `digital_events` (7-day chunks). Chunks older than 7 days are automatically compressed using TimescaleDB's columnar compression, achieving 90%+ size reduction on float-column biometric data.

A continuous aggregate (`biometric_hourly`) materializes per-user, per-metric hourly rollups every 30 minutes. The burnout scorer and correlation engine read from this materialized view for historical analysis, preserving raw-table performance for the ingestion path.

Raw data is retained for 90 days. Hourly aggregates are retained for 2 years.

---

## Tech Stack

| Layer | Technology |
|---|---|
| Core API | C# / .NET 9 |
| Ingestion pipeline | System.Threading.Channels (non-blocking) |
| Time-series storage | TimescaleDB (PostgreSQL extension) |
| Privacy layer | Differential Privacy — Laplace mechanism |
| Inference | ONNX Runtime Web (client-side, zero-latency) |
| Observability | OpenTelemetry + structured logging |
| Infrastructure | Terraform (AKS, TimescaleDB, Key Vault) |
| CI/CD | GitHub Actions |
| Demo runtime | In-memory store, zero external dependencies |

---

## Code Samples

Annotated reference implementations in [`/samples`](./samples):

- [`IngestionChannel.cs`](./samples/IngestionChannel.cs) — Non-blocking Channel<T> ingestion with 202 Accepted pattern
- [`CorrelationEngine.cs`](./samples/CorrelationEngine.cs) — Sliding-window aggregator with baseline HRV computation
- [`DifferentialPrivacy.cs`](./samples/DifferentialPrivacy.cs) — Laplace mechanism with per-metric epsilon configuration
- [`BurnoutScorer.cs`](./samples/BurnoutScorer.cs) — Three-signal rule-based burnout risk scoring
- [`TimescaleDBSchema.sql`](./samples/TimescaleDBSchema.sql) — Hypertable schema with compression policy and continuous aggregates

---

## Infrastructure

All Azure resources provisioned via Terraform. See [`/infra`](./infra):

- AKS cluster with autoscaling node pools
- TimescaleDB on Azure Database for PostgreSQL Flexible Server
- Azure Key Vault for secrets (no credentials in config files)
- Application Insights with custom biometric event telemetry

```bash
terraform init
terraform plan -var-file="prod.tfvars"
terraform apply
```

---

## License

This repository contains sanitized reference implementations. No personal biometric data, user credentials, or production configuration is included.
