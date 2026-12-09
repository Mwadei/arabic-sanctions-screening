-- 002_create_staging_tables.sql (PostgreSQL)
-- Staging tables for list import, mirroring
-- database/migrations/002_create_staging_tables.sql exactly in shape (same
-- natural-key columns, no surrogate ids — the live tables' identity columns
-- don't exist yet at staging time). SanctionScreen.Infrastructure.Postgres's
-- PostgresListImporter binary-COPYs a freshly parsed list into these tables,
-- then calls merge_staged_import() (see 003_create_functions.sql) inside a
-- single transaction to replace that source list's rows in the live tables
-- atomically — same staging-then-merge pattern as the SQL Server path, just
-- without any SqlBulkCopy/stored-procedure-specific plumbing.
--
-- Plain working storage, not part of the permanent data model, same
-- documented single-writer scope limitation as the SQL Server staging
-- tables: PostgresListImporter truncates each one at the start of every
-- import run rather than supporting concurrent imports.

CREATE TABLE staging_sanctioned_entity
(
    source_list   TEXT NOT NULL,
    source_id     TEXT NOT NULL,
    entity_type   TEXT NOT NULL,
    primary_name  TEXT NOT NULL,
    programs      TEXT NULL,
    remarks       TEXT NULL,
    listed_date   DATE NULL,
    updated_date  DATE NULL
);

CREATE TABLE staging_entity_alias
(
    source_list  TEXT NOT NULL,
    source_id    TEXT NOT NULL,
    alias_name   TEXT NOT NULL,
    alias_type   TEXT NOT NULL
);

CREATE INDEX ix_staging_entity_alias_source ON staging_entity_alias (source_list, source_id);

CREATE TABLE staging_entity_attribute
(
    source_list    TEXT NOT NULL,
    source_id      TEXT NOT NULL,
    date_of_birth  DATE NULL,
    nationality    TEXT NULL,
    place_of_birth TEXT NULL
);

CREATE INDEX ix_staging_entity_attribute_source ON staging_entity_attribute (source_list, source_id);
