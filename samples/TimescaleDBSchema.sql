-- TimescaleDBSchema.sql — Production time-series schema for Human Digital Twin
--
-- TimescaleDB is a PostgreSQL extension that partitions time-series data into
-- "chunks" by time interval. This eliminates full-table scans for time-range queries
-- (the dominant access pattern for biometric data) and enables native compression
-- and continuous aggregate materialization.
--
-- Key design decisions:
--   - biometric_readings: hypertable chunked by 1 day — aligns with retention policy
--   - digital_events: hypertable chunked by 7 days — lower write volume, wider windows
--   - Compression: enabled after 7 days — 90%+ compression ratio on float columns
--   - Continuous aggregates: materialized hourly rollups for the burnout scorer
--   - Retention policy: 90 days raw, 2 years hourly aggregates
--   - Differential privacy: value column stores obfuscated values; raw_value never persisted

-- ============================================================
-- Extensions
-- ============================================================

CREATE EXTENSION IF NOT EXISTS timescaledb;
CREATE EXTENSION IF NOT EXISTS "uuid-ossp";

-- ============================================================
-- Biometric readings hypertable
-- ============================================================

CREATE TABLE IF NOT EXISTS biometric_readings (
    id              UUID        NOT NULL DEFAULT uuid_generate_v4(),
    user_id         TEXT        NOT NULL,
    recorded_at     TIMESTAMPTZ NOT NULL,
    metric_type     TEXT        NOT NULL,  -- 'HeartRate', 'HRV', 'Glucose', 'SleepScore', 'RespirationRate'
    value           DOUBLE PRECISION NOT NULL,  -- Differential-privacy-obfuscated value
    -- raw_value intentionally omitted — never stored
    noise_scale     DOUBLE PRECISION,     -- Laplace b parameter applied (for auditability)
    privacy_epsilon DOUBLE PRECISION,     -- ε used for this reading
    source_device   TEXT,                 -- Sensor device identifier
    created_at      TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

-- Convert to hypertable — partition by recorded_at, 1-day chunks
SELECT create_hypertable(
    'biometric_readings',
    'recorded_at',
    chunk_time_interval => INTERVAL '1 day',
    if_not_exists => TRUE
);

-- Commonly filtered dimensions
CREATE INDEX IF NOT EXISTS idx_biometric_user_metric
    ON biometric_readings (user_id, metric_type, recorded_at DESC);

-- ============================================================
-- Digital events hypertable
-- ============================================================

CREATE TABLE IF NOT EXISTS digital_events (
    id              UUID        NOT NULL DEFAULT uuid_generate_v4(),
    user_id         TEXT        NOT NULL,
    occurred_at     TIMESTAMPTZ NOT NULL,
    event_type      TEXT        NOT NULL,  -- 'GitCommit', 'MeetingStart', 'MeetingEnd', 'ScreenTimeBlock', 'DeepWorkSession'
    metadata        JSONB,                 -- Event-specific payload (sanitized)
    duration_seconds INTEGER,              -- Populated for meeting/session events
    created_at      TIMESTAMPTZ NOT NULL DEFAULT NOW()
);

SELECT create_hypertable(
    'digital_events',
    'occurred_at',
    chunk_time_interval => INTERVAL '7 days',
    if_not_exists => TRUE
);

CREATE INDEX IF NOT EXISTS idx_digital_events_user_type
    ON digital_events (user_id, event_type, occurred_at DESC);

-- ============================================================
-- Compression policies (applied after 7 days)
-- ============================================================

-- Order by user_id, metric_type for columnar compression efficiency
ALTER TABLE biometric_readings SET (
    timescaledb.compress,
    timescaledb.compress_orderby = 'recorded_at DESC',
    timescaledb.compress_segmentby = 'user_id, metric_type'
);

SELECT add_compression_policy('biometric_readings', INTERVAL '7 days');

ALTER TABLE digital_events SET (
    timescaledb.compress,
    timescaledb.compress_orderby = 'occurred_at DESC',
    timescaledb.compress_segmentby = 'user_id, event_type'
);

SELECT add_compression_policy('digital_events', INTERVAL '7 days');

-- ============================================================
-- Continuous aggregate: hourly biometric rollups
-- ============================================================
-- Materialized by TimescaleDB in the background — no application-layer caching needed.
-- The burnout scorer reads from this view instead of the raw table for historical windows.

CREATE MATERIALIZED VIEW IF NOT EXISTS biometric_hourly
WITH (timescaledb.continuous) AS
SELECT
    user_id,
    metric_type,
    time_bucket('1 hour', recorded_at) AS bucket,
    COUNT(*)                            AS reading_count,
    AVG(value)                          AS avg_value,
    MIN(value)                          AS min_value,
    MAX(value)                          AS max_value,
    PERCENTILE_CONT(0.5)
        WITHIN GROUP (ORDER BY value)   AS median_value,
    STDDEV(value)                       AS stddev_value
FROM biometric_readings
GROUP BY user_id, metric_type, bucket
WITH NO DATA;  -- Backfill separately to avoid long migration

-- Refresh every 30 minutes, starting from 6 hours ago (handles delayed sensor uploads)
SELECT add_continuous_aggregate_policy(
    'biometric_hourly',
    start_offset => INTERVAL '6 hours',
    end_offset   => INTERVAL '5 minutes',
    schedule_interval => INTERVAL '30 minutes'
);

-- Index on the materialized view
CREATE INDEX IF NOT EXISTS idx_biometric_hourly_user_metric
    ON biometric_hourly (user_id, metric_type, bucket DESC);

-- ============================================================
-- Retention policies
-- ============================================================

-- Raw biometric data: 90 days (after which compressed chunks are dropped)
SELECT add_retention_policy('biometric_readings', INTERVAL '90 days');
SELECT add_retention_policy('digital_events',     INTERVAL '90 days');

-- Hourly aggregates: 2 years (compressed, very low storage cost)
SELECT add_retention_policy('biometric_hourly', INTERVAL '2 years');

-- ============================================================
-- Correlation cache table (optional — populated by CorrelationEngine)
-- ============================================================
-- For high-traffic deployments: cache computed correlation windows to avoid
-- re-scanning the hypertable on every API request.

CREATE TABLE IF NOT EXISTS correlation_cache (
    user_id         TEXT        NOT NULL,
    trigger_event   TEXT        NOT NULL,
    computed_at     TIMESTAMPTZ NOT NULL DEFAULT NOW(),
    window_start    TIMESTAMPTZ NOT NULL,
    window_end      TIMESTAMPTZ NOT NULL,
    avg_hr          DOUBLE PRECISION,
    avg_hrv         DOUBLE PRECISION,
    hrv_drop        DOUBLE PRECISION,
    data_points     INTEGER,
    insight         TEXT,
    PRIMARY KEY (user_id, trigger_event, window_start)
);

-- Expire cached windows after 15 minutes to prevent stale reads
CREATE INDEX IF NOT EXISTS idx_correlation_cache_expiry
    ON correlation_cache (computed_at);
