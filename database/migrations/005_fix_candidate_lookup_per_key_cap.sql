-- 005_fix_candidate_lookup_per_key_cap.sql
-- Phase 5 fix: usp_GetCandidatesByPhoneticKeys previously applied one GLOBAL
-- TOP(@MaxResults) ORDER BY e.Id cap across every entity that matched ANY of
-- the requested phonetic keys combined. That let an unusually common
-- phonetic key crowd every other requested key's matches out of the pool
-- entirely, even when the starved entity matched a second, much rarer key in
-- its own right. Found during Phase 4's live manual verification (see
-- docs/DECISIONS.md's "known limitation" entry): once the real ~19,568-row
-- OFAC SDN list shared the database with the smaller, repeatedly-reimported
-- synthetic list, a screening call for "Mohamad Alrashidi" generated two
-- phonetic keys ("mohamed"-pattern and "alrashidi"-pattern); the first alone
-- matched 200+ low-Id OFAC entries, which filled the entire global TOP(200)
-- before any entity reachable only via the second, much smaller key could be
-- considered — including the freshly re-imported SYN-001 itself, even though
-- SYN-001 also carries that rarer "alrashidi" key.
--
-- Fix: cap candidates PER REQUESTED PHONETIC KEY instead of globally, via
-- ROW_NUMBER() PARTITION BY PhoneticKey. Every phonetic key the caller asks
-- about now contributes up to @MaxResultsPerKey distinct entities to the
-- pool independently of how many entities any other requested key matches —
-- a candidate reachable only through a rare key is no longer crowded out by
-- an unrelated popular one. The renamed parameter (@MaxResults ->
-- @MaxResultsPerKey) makes the new per-key semantics explicit at the call
-- site rather than silently changing what the same parameter name means; a
-- single-key request still caps at @MaxResultsPerKey total entities for that
-- key, same as before — a key with more genuine matches than the cap allows
-- is an accepted, documented limit (see SanctionScreen.Infrastructure.Tests),
-- not something a candidate-pool cap of any shape can fully solve.
--
-- A new numbered file rather than an edit to 003_create_types_and_procedures.sql:
-- MigrationRunner tracks applied migrations by filename in
-- dbo.SchemaMigrations, and 003 has already been applied to every database
-- this project has touched (including the long-lived docker-compose
-- container holding the full OFAC-SDN import) — editing it in place would
-- not re-run against any of them.

SET NOCOUNT ON;
GO

ALTER PROCEDURE dbo.usp_GetCandidatesByPhoneticKeys
    @PhoneticKeys dbo.PhoneticKeyList READONLY,
    @MaxResultsPerKey INT = 200
AS
BEGIN
    SET NOCOUNT ON;

    ;WITH DistinctKeyEntity AS (
        -- One row per (requested PhoneticKey, matching EntityId) pair. DISTINCT
        -- matters here: an entity can carry more than one NameToken with the
        -- same PhoneticKey (e.g. its primary name and an alias both producing
        -- "MHM"), and that must not let it consume more than one slot of its
        -- own key's budget.
        SELECT DISTINCT nt.PhoneticKey, nt.EntityId
        FROM dbo.NameToken AS nt
        WHERE EXISTS (SELECT 1 FROM @PhoneticKeys AS k WHERE k.PhoneticKey = nt.PhoneticKey)
    ),
    RankedMatches AS (
        SELECT
            PhoneticKey,
            EntityId,
            ROW_NUMBER() OVER (PARTITION BY PhoneticKey ORDER BY EntityId) AS RowNum
        FROM DistinctKeyEntity
    )
    SELECT DISTINCT
        e.Id,
        e.SourceList,
        e.SourceId,
        e.EntityType,
        e.PrimaryName,
        e.Programs,
        e.Remarks,
        e.ListedDate,
        e.UpdatedDate
    FROM RankedMatches AS rm
    INNER JOIN dbo.SanctionedEntity AS e ON e.Id = rm.EntityId
    WHERE rm.RowNum <= @MaxResultsPerKey
    ORDER BY e.Id;
END
GO
