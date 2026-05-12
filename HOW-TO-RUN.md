# How to Run the Human Digital Twin Demo

Quick reference for running the live demo locally.

---

## Starting the Demo

Open Terminal and run:

```bash
cd ~/Documents/Claude/Projects/Human\ Digital\ Twin/demo
dotnet run
```

Wait a few seconds for the startup banner, then open:

```
http://localhost:5001/swagger
```

**Note:** Port 5001 (not 5000) — avoids conflict with the Ellucian ERP demo if both are running.

---

## Stopping the Demo

Press **Ctrl+C** in the Terminal window where it's running.

---

## Using the Demo

The demo auto-generates data for three users: `alice`, `bob`, `carol`.

**Step 1 — Wait ~30 seconds** for the simulator to build up enough biometric history (50+ readings per user).

**Step 2 — Check burnout assessments** via `GET /api/burnout/users` — shows all three users with scores.

**Step 3 — Drill into a user** via `GET /api/burnout/{userId}/assess` (replace `{userId}` with `alice`, `bob`, or `carol`).

**Step 4 — View correlation windows** via `GET /api/correlation/{userId}/windows?triggerEvent=MeetingStart`.

**Step 5 — Ingest a custom reading** via `POST /api/telemetry/ingest` with header `X-User-Id: alice`:
```json
{
  "metricType": "HeartRate",
  "rawValue": 95.0
}
```

Watch how the burnout score shifts after high-stress readings accumulate.

---

## Available Metric Types

- `HeartRate`
- `HRV`
- `Glucose`
- `SleepScore`
- `RespirationRate`

## Available Event Types (for correlation queries)

- `MeetingStart`
- `MeetingEnd`
- `GitCommit`
- `DeepWorkSession`
- `ScreenTimeBlock`

---

## Live Portfolio Links

| Asset | URL |
|---|---|
| Portfolio Card | https://cruzzi-myth.github.io/human-digital-twin/portfolio-card.html |
| Architecture Diagram | https://cruzzi-myth.github.io/human-digital-twin/architecture-diagram.html |
| GitHub Repo | https://github.com/cruzzi-myth/human-digital-twin |

---

## If dotnet run Fails

Check your .NET version:
```bash
dotnet --version
```

Requires .NET 9.x. Download from: https://dotnet.microsoft.com/download
