-- 001_create_schema.sql (PostgreSQL)
-- The same core schema as database/migrations/001_create_schema.sql
-- (sanctioned entities, their aliases and biographical attributes, normalized
-- name tokens for candidate lookup, and the two audit tables), translated to
-- PostgreSQL's dialect for the free-hosted-demo provider (see
-- docs/DECISIONS.md "Dual-provider data access" entry for why this path
-- exists at all).
--
-- Dialect choices, consistent throughout every file in this folder:
--   * snake_case table/column names, not quoted PascalCase — idiomatic
--     PostgreSQL (unquoted identifiers fold to lower case), rather than
--     fighting that convention with quoted identifiers everywhere. Queries
--     that feed a Dapper-mapped C# type alias columns back to the exact
--     PascalCase property name where needed (see the repositories in
--     SanctionScreen.Infrastructure.Postgres) — see docs/DECISIONS.md.
--   * every text column is TEXT, not a length-bounded VARCHAR: PostgreSQL's
--     TEXT has no performance penalty over VARCHAR(n) (unlike SQL Server),
--     and every string value here is already UTF-8 end to end (PostgreSQL
--     has no NVARCHAR/VARCHAR split — there's only one, fully-Unicode text
--     type), so there is no SQL Server-style N'...' literal prefix anywhere
--     in this folder either.
--   * every identity column uses GENERATED ALWAYS AS IDENTITY (the modern,
--     SQL-standard PostgreSQL syntax — preferred over the older BIGSERIAL
--     pseudo-type, which is really just sugar over a separate owned
--     sequence).
--   * every audit timestamp is TIMESTAMPTZ DEFAULT now(): PostgreSQL stores
--     a timestamptz as a single UTC instant internally regardless of session
--     time zone, so this is the direct equivalent of SQL Server's
--     DATETIME2(3) DEFAULT SYSUTCDATETIME() columns, not an approximation.
--   * foreign keys cascade from sanctioned_entity down to its children
--     exactly like the SQL Server schema — see the name_token table below
--     for the one deliberate exception, kept for behavioral parity with the
--     SQL Server schema even though PostgreSQL does not share the specific
--     restriction that motivated it there.

CREATE TABLE sanctioned_entity
(
    id            BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    source_list   TEXT NOT NULL,
    source_id     TEXT NOT NULL,
    entity_type   TEXT NOT NULL,
    primary_name  TEXT NOT NULL,
    programs      TEXT NULL,
    remarks       TEXT NULL,
    listed_date   DATE NULL,
    updated_date  DATE NULL,
    created_at_utc TIMESTAMPTZ NOT NULL DEFAULT now(),
    CONSTRAINT uq_sanctioned_entity_source UNIQUE (source_list, source_id),
    CONSTRAINT ck_sanctioned_entity_entity_type CHECK (entity_type IN ('Person', 'Company', 'Vessel', 'Aircraft', 'Unknown'))
);

CREATE INDEX ix_sanctioned_entity_source_list ON sanctioned_entity (source_list);

CREATE TABLE entity_alias
(
    id            BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    entity_id     BIGINT NOT NULL REFERENCES sanctioned_entity (id) ON DELETE CASCADE,
    alias_name    TEXT NOT NULL,
    alias_type    TEXT NOT NULL DEFAULT 'aka',
    created_at_utc TIMESTAMPTZ NOT NULL DEFAULT now()
);

CREATE INDEX ix_entity_alias_entity_id ON entity_alias (entity_id);

CREATE TABLE entity_attribute
(
    id            BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    entity_id     BIGINT NOT NULL REFERENCES sanctioned_entity (id) ON DELETE CASCADE,
    date_of_birth DATE NULL,
    nationality   TEXT NULL,
    place_of_birth TEXT NULL,
    created_at_utc TIMESTAMPTZ NOT NULL DEFAULT now()
);

CREATE INDEX ix_entity_attribute_entity_id ON entity_attribute (entity_id);

-- name_token.source_alias_id intentionally does NOT cascade, exactly
-- matching database/migrations/001_create_schema.sql's own name_token table:
-- SQL Server refuses a second cascading path into the same root table
-- (sanctioned_entity already cascades into name_token via entity_id), which
-- is why that schema uses ON DELETE NO ACTION here. PostgreSQL has no such
-- restriction — it would happily allow both paths to cascade — but this
-- column is kept NO ACTION anyway for behavioral parity between the two
-- provider schemas rather than letting them diverge for a column this
-- project's own import path never relies on cascading through (see
-- docs/DECISIONS.md and the matching comment in the SQL Server migration).
CREATE TABLE name_token
(
    id              BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    entity_id       BIGINT NOT NULL REFERENCES sanctioned_entity (id) ON DELETE CASCADE,
    source_alias_id BIGINT NULL REFERENCES entity_alias (id) ON DELETE NO ACTION,
    token_text      TEXT NOT NULL,
    phonetic_key    TEXT NOT NULL,
    token_order     INT NOT NULL,
    is_connector    BOOLEAN NOT NULL DEFAULT FALSE,
    created_at_utc  TIMESTAMPTZ NOT NULL DEFAULT now()
);

-- The index the SQL Server schema relies on for candidate lookup, carried
-- over directly: PostgreSQL supports the same INCLUDE-column covering-index
-- syntax (11+) used here.
CREATE INDEX ix_name_token_phonetic_key ON name_token (phonetic_key) INCLUDE (entity_id);

CREATE TABLE screening_audit
(
    id               BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    requested_at_utc TIMESTAMPTZ NOT NULL DEFAULT now(),
    query_name       TEXT NULL,
    threshold_used   DOUBLE PRECISION NOT NULL,
    result_count     INT NOT NULL,
    top_score        DOUBLE PRECISION NULL,
    duration_ms      INT NOT NULL
);

CREATE INDEX ix_screening_audit_requested_at_utc ON screening_audit (requested_at_utc);

CREATE TABLE list_import_run
(
    id              BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    source_list     TEXT NOT NULL,
    status          TEXT NOT NULL,
    record_count    INT NULL,
    started_at_utc  TIMESTAMPTZ NOT NULL,
    finished_at_utc TIMESTAMPTZ NULL,
    error_message   TEXT NULL,
    CONSTRAINT ck_list_import_run_status CHECK (status IN ('Started', 'Succeeded', 'Failed'))
);

CREATE INDEX ix_list_import_run_source_list ON list_import_run (source_list, started_at_utc DESC);
