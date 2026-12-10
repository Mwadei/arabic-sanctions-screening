-- 003_create_types_and_procedures.sql
-- User-defined table type (for passing a set of phonetic keys into a stored
-- procedure in one round trip) plus the three stored procedures the
-- candidate-lookup and import pipeline needs:
--   * usp_GetCandidatesByPhoneticKeys — candidate lookup for the matching
--     engine, keyed by phonetic key, with a configurable result cap.
--   * usp_WriteScreeningAudit         — records one screening call.
--   * usp_MergeStagedImport           — the atomic staging-to-live merge at
--     the heart of list import (see 002_create_staging_tables.sql for the
--     staging side of this).
--
-- The type must exist before usp_GetCandidatesByPhoneticKeys can declare a
-- parameter of that type, so it is created first in its own batch.

SET NOCOUNT ON;
GO

CREATE TYPE dbo.PhoneticKeyList AS TABLE
(
    PhoneticKey NVARCHAR(10) NOT NULL PRIMARY KEY
);
GO

-- Returns up to @MaxResults sanctioned entities that have at least one
-- NameToken whose PhoneticKey is in the supplied set. One row per candidate
-- entity (not per matching token) — callers that also want the specific
-- alias/token that matched can join EntityAlias/NameToken by EntityId
-- themselves; keeping this proc to "which entities are worth scoring" keeps
-- it a cheap pre-filter, matching NameToken/PhoneticKeyGenerator's documented
-- role as a candidate-pool shrinker, never the final match decision.
CREATE PROCEDURE dbo.usp_GetCandidatesByPhoneticKeys
    @PhoneticKeys dbo.PhoneticKeyList READONLY,
    @MaxResults INT = 200
AS
BEGIN
    SET NOCOUNT ON;

    SELECT TOP (@MaxResults)
        e.Id,
        e.SourceList,
        e.SourceId,
        e.EntityType,
        e.PrimaryName,
        e.Programs,
        e.Remarks,
        e.ListedDate,
        e.UpdatedDate
    FROM dbo.SanctionedEntity AS e
    WHERE EXISTS (
        SELECT 1
        FROM dbo.NameToken AS nt
        WHERE nt.EntityId = e.Id
          AND EXISTS (SELECT 1 FROM @PhoneticKeys AS k WHERE k.PhoneticKey = nt.PhoneticKey)
    )
    ORDER BY e.Id;
END
GO

CREATE PROCEDURE dbo.usp_WriteScreeningAudit
    @QueryName NVARCHAR(400) = NULL,
    @ThresholdUsed FLOAT,
    @ResultCount INT,
    @TopScore FLOAT = NULL,
    @DurationMs INT
AS
BEGIN
    SET NOCOUNT ON;

    INSERT INTO dbo.ScreeningAudit (RequestedAtUtc, QueryName, ThresholdUsed, ResultCount, TopScore, DurationMs)
    VALUES (SYSUTCDATETIME(), @QueryName, @ThresholdUsed, @ResultCount, @TopScore, @DurationMs);

    SELECT CAST(SCOPE_IDENTITY() AS BIGINT) AS Id;
END
GO

-- Replaces every live SanctionedEntity/EntityAlias/EntityAttribute row for
-- @SourceList with whatever is currently sitting in the Staging* tables for
-- that same source list, atomically. A full-replace rather than a row-by-row
-- upsert, because every source this project imports (OFAC's SDN file,
-- the synthetic list) publishes a complete snapshot each time rather than an
-- incremental diff, so "delete this list's old rows, insert the new ones" is
-- both correct and far simpler than reconciling adds/updates/removals.
--
-- NameToken rows are NOT written here: tokenizing a name requires
-- SanctionScreen.Matching's normalizer and phonetic-key generator, which are
-- .NET code, not T-SQL. Instead this procedure's final result set lists
-- every (EntityId, NameText) pair — the entity's primary name plus every
-- alias — that still needs tokenizing; SanctionScreen.Infrastructure's
-- ListImporter reads that result set, builds the NameToken rows in memory,
-- and bulk-inserts them using the SAME SqlTransaction this procedure ran
-- under, so the whole merge (entities, aliases, attributes, tokens) commits
-- or rolls back together.
CREATE PROCEDURE dbo.usp_MergeStagedImport
    @SourceList NVARCHAR(50)
AS
BEGIN
    SET NOCOUNT ON;

    DELETE FROM dbo.SanctionedEntity WHERE SourceList = @SourceList;

    DECLARE @IdMap TABLE (SourceId NVARCHAR(50) NOT NULL, EntityId BIGINT NOT NULL PRIMARY KEY);

    INSERT INTO dbo.SanctionedEntity (SourceList, SourceId, EntityType, PrimaryName, Programs, Remarks, ListedDate, UpdatedDate)
    OUTPUT inserted.SourceId, inserted.Id INTO @IdMap (SourceId, EntityId)
    SELECT SourceList, SourceId, EntityType, PrimaryName, Programs, Remarks, ListedDate, UpdatedDate
    FROM dbo.StagingSanctionedEntity
    WHERE SourceList = @SourceList;

    INSERT INTO dbo.EntityAlias (EntityId, AliasName, AliasType)
    SELECT m.EntityId, s.AliasName, s.AliasType
    FROM dbo.StagingEntityAlias AS s
    INNER JOIN @IdMap AS m ON m.SourceId = s.SourceId
    WHERE s.SourceList = @SourceList;

    INSERT INTO dbo.EntityAttribute (EntityId, DateOfBirth, Nationality, PlaceOfBirth)
    SELECT m.EntityId, s.DateOfBirth, s.Nationality, s.PlaceOfBirth
    FROM dbo.StagingEntityAttribute AS s
    INNER JOIN @IdMap AS m ON m.SourceId = s.SourceId
    WHERE s.SourceList = @SourceList;

    -- Every name that needs a NameToken row: each entity's primary name,
    -- plus each of its aliases.
    SELECT m.EntityId, NULL AS SourceAliasId, e.PrimaryName AS NameText
    FROM @IdMap AS m
    INNER JOIN dbo.SanctionedEntity AS e ON e.Id = m.EntityId
    UNION ALL
    SELECT m.EntityId, a.Id AS SourceAliasId, a.AliasName AS NameText
    FROM @IdMap AS m
    INNER JOIN dbo.EntityAlias AS a ON a.EntityId = m.EntityId;
END
GO
