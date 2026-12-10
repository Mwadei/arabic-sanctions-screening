-- 004_create_phase4_procedures.sql
-- Additional lookups needed by the application/API layer, on top of the
-- candidate-lookup and audit procedures already created in 003:
--   * dbo.EntityIdList                  — table type for passing a set of
--                                          entity ids into a stored procedure
--                                          in one round trip (mirrors
--                                          dbo.PhoneticKeyList from 003).
--   * usp_GetCandidateDetails            — given the candidate entities the
--                                          phonetic-key lookup already found,
--                                          returns every alias name (for
--                                          scoring against, not just the
--                                          primary name) and every biographical
--                                          attribute (date of birth/nationality,
--                                          for the matching engine's optional
--                                          secondary-signal boost) for those
--                                          entities, in one call.
--   * usp_GetEntityDetail                 — full detail for one entity by id:
--                                          core fields, its aliases, and its
--                                          attributes — backs GET /entities/{id}.
--   * usp_GetListStatus                   — last import run per source list —
--                                          backs GET /lists/status.

SET NOCOUNT ON;
GO

CREATE TYPE dbo.EntityIdList AS TABLE
(
    EntityId BIGINT NOT NULL PRIMARY KEY
);
GO

-- One call, two result sets, for every candidate entity the phonetic-key
-- lookup returned: first every alias name (the matching engine scores the
-- input against the primary name AND every alias, since the best-matching
-- spelling is often an alias rather than the primary name — see
-- docs/DECISIONS.md), then every attribute row (date of birth/nationality)
-- the optional secondary-signal boost can compare the request's own
-- dateOfBirth/nationality fields against.
CREATE PROCEDURE dbo.usp_GetCandidateDetails
    @EntityIds dbo.EntityIdList READONLY
AS
BEGIN
    SET NOCOUNT ON;

    SELECT a.EntityId, a.AliasName
    FROM dbo.EntityAlias AS a
    WHERE EXISTS (SELECT 1 FROM @EntityIds AS k WHERE k.EntityId = a.EntityId)
    ORDER BY a.EntityId, a.Id;

    SELECT t.EntityId, t.DateOfBirth, t.Nationality
    FROM dbo.EntityAttribute AS t
    WHERE EXISTS (SELECT 1 FROM @EntityIds AS k WHERE k.EntityId = t.EntityId)
    ORDER BY t.EntityId, t.Id;
END
GO

-- Three result sets for one entity: the core row (empty result set if the id
-- doesn't exist — the caller distinguishes "not found" that way rather than
-- a sentinel value), its aliases, and its attributes.
CREATE PROCEDURE dbo.usp_GetEntityDetail
    @EntityId BIGINT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT Id, SourceList, SourceId, EntityType, PrimaryName, Programs, Remarks, ListedDate, UpdatedDate
    FROM dbo.SanctionedEntity
    WHERE Id = @EntityId;

    SELECT Id, AliasName, AliasType
    FROM dbo.EntityAlias
    WHERE EntityId = @EntityId
    ORDER BY Id;

    SELECT DateOfBirth, Nationality, PlaceOfBirth
    FROM dbo.EntityAttribute
    WHERE EntityId = @EntityId
    ORDER BY Id;
END
GO

-- One row per source list that has ever had an import run, describing its
-- most recent run (whatever its outcome) — status, record count (only set
-- once a run succeeds, per dbo.ListImportRun's own design), and timestamps.
CREATE PROCEDURE dbo.usp_GetListStatus
AS
BEGIN
    SET NOCOUNT ON;

    ;WITH RankedRuns AS (
        SELECT
            SourceList, Status, RecordCount, StartedAtUtc, FinishedAtUtc,
            ROW_NUMBER() OVER (PARTITION BY SourceList ORDER BY StartedAtUtc DESC) AS RowNum
        FROM dbo.ListImportRun
    )
    SELECT SourceList, Status, RecordCount, StartedAtUtc, FinishedAtUtc
    FROM RankedRuns
    WHERE RowNum = 1
    ORDER BY SourceList;
END
GO
