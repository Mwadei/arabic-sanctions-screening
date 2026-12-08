-- 001_create_schema.sql
-- Core tables for SanctionScreen: sanctioned entities, their aliases and
-- biographical attributes, normalized name tokens for candidate lookup, and
-- the two audit tables (one screening call per row, one list-import attempt
-- per row).
--
-- Conventions used throughout every migration in this folder:
--   * every text column is NVARCHAR so Arabic (and any other script) round
--     trips correctly; every string literal in this file is N'...' for the
--     same reason.
--   * every table gets a CreatedAtUtc/StartedAtUtc-style timestamp column
--     defaulted to SYSUTCDATETIME() so rows are self-dating without the
--     application having to remember to set it.
--   * foreign keys cascade from SanctionedEntity down to its children
--     (EntityAlias, EntityAttribute, NameToken) so deleting an entity cleans
--     up everything that belongs to it in one statement — this is relied on
--     by the atomic list-merge stored procedure (see
--     003_create_types_and_procedures.sql), which deletes and re-inserts a
--     whole source list's entities on every import.

SET NOCOUNT ON;
GO

CREATE TABLE dbo.SanctionedEntity
(
    Id            BIGINT IDENTITY(1,1) NOT NULL,
    SourceList    NVARCHAR(50)   NOT NULL,
    SourceId      NVARCHAR(50)   NOT NULL,
    EntityType    NVARCHAR(20)   NOT NULL,
    PrimaryName   NVARCHAR(400)  NOT NULL,
    Programs      NVARCHAR(400)  NULL,
    Remarks       NVARCHAR(MAX)  NULL,
    ListedDate    DATE           NULL,
    UpdatedDate   DATE           NULL,
    CreatedAtUtc  DATETIME2(3)   NOT NULL CONSTRAINT DF_SanctionedEntity_CreatedAtUtc DEFAULT (SYSUTCDATETIME()),
    CONSTRAINT PK_SanctionedEntity PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT UQ_SanctionedEntity_Source UNIQUE (SourceList, SourceId),
    CONSTRAINT CK_SanctionedEntity_EntityType CHECK (EntityType IN (N'Person', N'Company', N'Vessel', N'Aircraft', N'Unknown'))
);
GO

CREATE NONCLUSTERED INDEX IX_SanctionedEntity_SourceList ON dbo.SanctionedEntity (SourceList);
GO

CREATE TABLE dbo.EntityAlias
(
    Id            BIGINT IDENTITY(1,1) NOT NULL,
    EntityId      BIGINT         NOT NULL,
    AliasName     NVARCHAR(400)  NOT NULL,
    AliasType     NVARCHAR(20)   NOT NULL CONSTRAINT DF_EntityAlias_AliasType DEFAULT (N'aka'),
    CreatedAtUtc  DATETIME2(3)   NOT NULL CONSTRAINT DF_EntityAlias_CreatedAtUtc DEFAULT (SYSUTCDATETIME()),
    CONSTRAINT PK_EntityAlias PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT FK_EntityAlias_SanctionedEntity FOREIGN KEY (EntityId)
        REFERENCES dbo.SanctionedEntity (Id) ON DELETE CASCADE
);
GO

CREATE NONCLUSTERED INDEX IX_EntityAlias_EntityId ON dbo.EntityAlias (EntityId);
GO

CREATE TABLE dbo.EntityAttribute
(
    Id            BIGINT IDENTITY(1,1) NOT NULL,
    EntityId      BIGINT         NOT NULL,
    DateOfBirth   DATE           NULL,
    Nationality   NVARCHAR(100)  NULL,
    PlaceOfBirth  NVARCHAR(200)  NULL,
    CreatedAtUtc  DATETIME2(3)   NOT NULL CONSTRAINT DF_EntityAttribute_CreatedAtUtc DEFAULT (SYSUTCDATETIME()),
    CONSTRAINT PK_EntityAttribute PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT FK_EntityAttribute_SanctionedEntity FOREIGN KEY (EntityId)
        REFERENCES dbo.SanctionedEntity (Id) ON DELETE CASCADE
);
GO

CREATE NONCLUSTERED INDEX IX_EntityAttribute_EntityId ON dbo.EntityAttribute (EntityId);
GO

-- NameToken.SourceAliasId intentionally does NOT cascade: SQL Server refuses
-- a second cascading path to the same root table (SanctionedEntity already
-- cascades into NameToken via EntityId), so this FK is NO ACTION. The
-- EntityId cascade alone is enough to clean up every token when an entity is
-- deleted; a dangling-but-harmless SourceAliasId after an individual alias
-- row is removed without removing the whole entity is an accepted edge case
-- (does not happen in this project's own import path, which only ever
-- deletes/re-inserts a whole entity's aliases together) — see docs/DECISIONS.md.
CREATE TABLE dbo.NameToken
(
    Id             BIGINT IDENTITY(1,1) NOT NULL,
    EntityId       BIGINT        NOT NULL,
    SourceAliasId  BIGINT        NULL,
    TokenText      NVARCHAR(200) NOT NULL,
    PhoneticKey    NVARCHAR(10)  NOT NULL,
    TokenOrder     INT           NOT NULL,
    IsConnector    BIT           NOT NULL CONSTRAINT DF_NameToken_IsConnector DEFAULT (0),
    CreatedAtUtc   DATETIME2(3)  NOT NULL CONSTRAINT DF_NameToken_CreatedAtUtc DEFAULT (SYSUTCDATETIME()),
    CONSTRAINT PK_NameToken PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT FK_NameToken_SanctionedEntity FOREIGN KEY (EntityId)
        REFERENCES dbo.SanctionedEntity (Id) ON DELETE CASCADE,
    CONSTRAINT FK_NameToken_EntityAlias FOREIGN KEY (SourceAliasId)
        REFERENCES dbo.EntityAlias (Id) ON DELETE NO ACTION
);
GO

-- The index the brief calls for: fast lookup of every NameToken row sharing
-- a phonetic key, which is exactly what usp_GetCandidatesByPhoneticKeys scans.
CREATE NONCLUSTERED INDEX IX_NameToken_PhoneticKey ON dbo.NameToken (PhoneticKey) INCLUDE (EntityId);
GO

CREATE TABLE dbo.ScreeningAudit
(
    Id              BIGINT IDENTITY(1,1) NOT NULL,
    RequestedAtUtc  DATETIME2(3)  NOT NULL CONSTRAINT DF_ScreeningAudit_RequestedAtUtc DEFAULT (SYSUTCDATETIME()),
    QueryName       NVARCHAR(400) NULL,
    ThresholdUsed   FLOAT         NOT NULL,
    ResultCount     INT           NOT NULL,
    TopScore        FLOAT         NULL,
    DurationMs      INT           NOT NULL,
    CONSTRAINT PK_ScreeningAudit PRIMARY KEY CLUSTERED (Id)
);
GO

CREATE NONCLUSTERED INDEX IX_ScreeningAudit_RequestedAtUtc ON dbo.ScreeningAudit (RequestedAtUtc);
GO

CREATE TABLE dbo.ListImportRun
(
    Id             BIGINT IDENTITY(1,1) NOT NULL,
    SourceList     NVARCHAR(50)  NOT NULL,
    Status         NVARCHAR(20)  NOT NULL,
    RecordCount    INT           NULL,
    StartedAtUtc   DATETIME2(3)  NOT NULL,
    FinishedAtUtc  DATETIME2(3)  NULL,
    ErrorMessage   NVARCHAR(MAX) NULL,
    CONSTRAINT PK_ListImportRun PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT CK_ListImportRun_Status CHECK (Status IN (N'Started', N'Succeeded', N'Failed'))
);
GO

CREATE NONCLUSTERED INDEX IX_ListImportRun_SourceList ON dbo.ListImportRun (SourceList, StartedAtUtc DESC);
GO
