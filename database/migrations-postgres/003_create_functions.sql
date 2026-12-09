-- 003_create_functions.sql (PostgreSQL)
-- PostgreSQL has no equivalent of a SQL Server table-valued parameter, so
-- there is no dbo.PhoneticKeyList/dbo.EntityIdList type to create here (see
-- docs/DECISIONS.md "No TVPs" entry) — a phonetic-key lookup instead takes a
-- plain text[] array parameter and unnests it, which is what
-- get_candidates_by_phonetic_keys below does.
--
-- Only two pieces of SQL Server's stored-procedure set are reimplemented
-- here as PostgreSQL functions: the two that need real procedural/set logic
-- beyond a single straight-line query:
--   * get_candidates_by_phonetic_keys — the per-phonetic-key-capped candidate
--     lookup (the PARTITION BY/ROW_NUMBER() per-key-cap fix from SQL Server
--     migration 005 — see that file's own comment for the full story of the
--     bug it fixes — is simply how this function is written from the start:
--     this is a brand-new schema with no previously-deployed Postgres
--     database carrying the old, buggy global-cap behavior that would need
--     a follow-up migration to correct, unlike the SQL Server path).
--   * merge_staged_import — the atomic staging-to-live merge.
-- The remaining SQL Server stored procedures (usp_GetCandidateDetails,
-- usp_GetEntityDetail, usp_GetListStatus, usp_WriteScreeningAudit) are each a
-- single straight-line query with no branching or multi-step state, so their
-- PostgreSQL repository equivalents
-- (SanctionScreen.Infrastructure.Postgres.Repositories) issue that query
-- directly through Dapper instead of wrapping it in a function purely for
-- symmetry with the SQL Server side — see docs/DECISIONS.md for why this
-- project treats "every query lives in a stored procedure" as a SQL-Server-
-- idiom choice, not a hard rule the Postgres path must also follow.

-- Returns, for each requested phonetic key, up to @max_results_per_key
-- distinct candidate entities that carry a name_token with that key — the
-- cap applies PER KEY, not globally across every key requested combined, so
-- a popular key (e.g. shared by hundreds of OFAC entries) can never crowd a
-- candidate reachable only through a different, rarer key out of the pool.
-- Direct PostgreSQL translation of
-- database/migrations/005_fix_candidate_lookup_per_key_cap.sql's
-- usp_GetCandidatesByPhoneticKeys: same DISTINCT-pair CTE, same
-- ROW_NUMBER() OVER (PARTITION BY phonetic_key ORDER BY entity_id) window
-- function — ANSI window functions behave identically on both engines.
CREATE FUNCTION get_candidates_by_phonetic_keys(phonetic_keys TEXT[], max_results_per_key INT DEFAULT 200)
RETURNS TABLE (
    "Id" BIGINT,
    "SourceList" TEXT,
    "SourceId" TEXT,
    "EntityType" TEXT,
    "PrimaryName" TEXT,
    "Programs" TEXT,
    "Remarks" TEXT,
    "ListedDate" DATE,
    "UpdatedDate" DATE
)
LANGUAGE sql STABLE
AS $$
    WITH distinct_key_entity AS (
        -- One row per (requested phonetic key, matching entity id) pair —
        -- DISTINCT matters here for the same reason the SQL Server version's
        -- comment explains: an entity can carry more than one name_token
        -- with the same phonetic key, and that must not let it consume more
        -- than one slot of its own key's budget.
        SELECT DISTINCT nt.phonetic_key, nt.entity_id
        FROM name_token AS nt
        WHERE nt.phonetic_key = ANY (phonetic_keys)
    ),
    ranked_matches AS (
        SELECT
            phonetic_key,
            entity_id,
            ROW_NUMBER() OVER (PARTITION BY phonetic_key ORDER BY entity_id) AS row_num
        FROM distinct_key_entity
    )
    SELECT DISTINCT
        e.id,
        e.source_list,
        e.source_id,
        e.entity_type,
        e.primary_name,
        e.programs,
        e.remarks,
        e.listed_date,
        e.updated_date
    FROM ranked_matches AS rm
    INNER JOIN sanctioned_entity AS e ON e.id = rm.entity_id
    WHERE rm.row_num <= max_results_per_key
    ORDER BY e.id;
$$;

-- Replaces every live sanctioned_entity/entity_alias/entity_attribute row for
-- p_source_list with whatever is currently sitting in the staging_* tables
-- for that same source list, atomically — direct translation of
-- usp_MergeStagedImport's full-replace semantics (see that procedure's
-- comment in database/migrations/003_create_types_and_procedures.sql for why
-- a full replace, rather than a row-by-row upsert, is correct here).
--
-- name_token rows are NOT written here, for the same reason as the SQL
-- Server version: tokenizing a name needs SanctionScreen.Matching's
-- normalizer and phonetic-key generator, which is .NET code, not SQL.
-- Instead this function's result set lists every (entity_id, name_text) pair
-- that still needs tokenizing; PostgresListImporter reads that result set,
-- builds the name_token rows in memory, and COPY-imports them using the
-- SAME NpgsqlTransaction this function ran under.
--
-- Written as a PL/pgSQL function (not a single declarative SQL statement)
-- specifically so the DELETE is guaranteed to run to completion before the
-- INSERTs that follow it: PostgreSQL does not guarantee an execution order
-- between independent (non-dependent) writable CTEs inside one WITH clause,
-- so chaining "DELETE ...; INSERT ... RETURNING ...; INSERT ...;" as a
-- single statement's sibling CTEs could in principle race a re-import's
-- INSERT against its own DELETE of the same (source_list, source_id) rows —
-- a PL/pgSQL function body's statements, by contrast, always execute
-- strictly in the order written. A short-lived local temporary table
-- (dropped at the end of the same invocation) carries the staging-id ->
-- live-id map between steps, playing the same role SQL Server's @IdMap table
-- variable plays in usp_MergeStagedImport — see docs/DECISIONS.md for the
-- full reasoning, including why this was chosen over a plpgsql array
-- variable.
CREATE FUNCTION merge_staged_import(p_source_list TEXT)
RETURNS TABLE (
    "EntityId" BIGINT,
    "SourceAliasId" BIGINT,
    "NameText" TEXT
)
LANGUAGE plpgsql
AS $$
BEGIN
    DELETE FROM sanctioned_entity WHERE source_list = p_source_list;

    CREATE TEMPORARY TABLE merge_id_map
    (
        source_id   TEXT NOT NULL PRIMARY KEY,
        entity_id   BIGINT NOT NULL,
        primary_name TEXT NOT NULL
    ) ON COMMIT DROP;

    WITH inserted AS (
        INSERT INTO sanctioned_entity (source_list, source_id, entity_type, primary_name, programs, remarks, listed_date, updated_date)
        SELECT source_list, source_id, entity_type, primary_name, programs, remarks, listed_date, updated_date
        FROM staging_sanctioned_entity
        WHERE source_list = p_source_list
        RETURNING id, source_id, primary_name
    )
    INSERT INTO merge_id_map (source_id, entity_id, primary_name)
    SELECT source_id, id, primary_name FROM inserted;

    INSERT INTO entity_alias (entity_id, alias_name, alias_type)
    SELECT m.entity_id, s.alias_name, s.alias_type
    FROM staging_entity_alias AS s
    INNER JOIN merge_id_map AS m ON m.source_id = s.source_id
    WHERE s.source_list = p_source_list;

    INSERT INTO entity_attribute (entity_id, date_of_birth, nationality, place_of_birth)
    SELECT m.entity_id, s.date_of_birth, s.nationality, s.place_of_birth
    FROM staging_entity_attribute AS s
    INNER JOIN merge_id_map AS m ON m.source_id = s.source_id
    WHERE s.source_list = p_source_list;

    RETURN QUERY
    SELECT m.entity_id, NULL::BIGINT, m.primary_name
    FROM merge_id_map AS m
    UNION ALL
    SELECT a.entity_id, a.id, a.alias_name
    FROM entity_alias AS a
    INNER JOIN merge_id_map AS m ON m.entity_id = a.entity_id;

    DROP TABLE merge_id_map;
END;
$$;
