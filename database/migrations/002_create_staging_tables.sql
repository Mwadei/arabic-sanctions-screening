-- 002_create_staging_tables.sql
-- Staging tables for list import. SanctionScreen.Infrastructure's ListImporter
-- bulk-loads a freshly parsed list (synthetic CSV or OFAC SDN CSV) into these
-- tables first, then calls usp_MergeStagedImport inside a single transaction
-- to replace that source list's rows in the live tables atomically — the API
-- never observes a partially-imported list because the live tables only ever
-- change inside that one transaction.
--
-- These tables are plain working storage, not part of the permanent data
-- model: they carry the natural key (SourceList, SourceId) instead of a
-- surrogate id (the live identity columns don't exist yet at staging time),
-- and ListImporter truncates each one at the start of every import run
-- rather than trying to support concurrent imports — a documented scope
-- limitation for a single-writer portfolio project (see docs/DECISIONS.md).

SET NOCOUNT ON;
GO

CREATE TABLE dbo.StagingSanctionedEntity
(
    SourceList   NVARCHAR(50)  NOT NULL,
    SourceId     NVARCHAR(50)  NOT NULL,
    EntityType   NVARCHAR(20)  NOT NULL,
    PrimaryName  NVARCHAR(400) NOT NULL,
    Programs     NVARCHAR(400) NULL,
    Remarks      NVARCHAR(MAX) NULL,
    ListedDate   DATE          NULL,
    UpdatedDate  DATE          NULL
);
GO

CREATE TABLE dbo.StagingEntityAlias
(
    SourceList  NVARCHAR(50)  NOT NULL,
    SourceId    NVARCHAR(50)  NOT NULL,
    AliasName   NVARCHAR(400) NOT NULL,
    AliasType   NVARCHAR(20)  NOT NULL
);
GO

CREATE TABLE dbo.StagingEntityAttribute
(
    SourceList    NVARCHAR(50)  NOT NULL,
    SourceId      NVARCHAR(50)  NOT NULL,
    DateOfBirth   DATE          NULL,
    Nationality   NVARCHAR(100) NULL,
    PlaceOfBirth  NVARCHAR(200) NULL
);
GO

CREATE NONCLUSTERED INDEX IX_StagingEntityAlias_Source ON dbo.StagingEntityAlias (SourceList, SourceId);
GO

CREATE NONCLUSTERED INDEX IX_StagingEntityAttribute_Source ON dbo.StagingEntityAttribute (SourceList, SourceId);
GO
