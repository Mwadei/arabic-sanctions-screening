# Decisions

A running log of choices made where the brief left room for judgment, plus
the reasoning, so nobody has to reverse-engineer "why" later.

## Target framework: net10.0

**Decision:** every project in the solution targets `net10.0`.

**Reasoning:** the .NET 10 SDK (10.0.404) is installed on this machine and is
the current release. There is no reason for a brand-new project to target an
older TFM, and a single shared TFM across the solution keeps project
references simple (no multi-targeting shims needed).

## Test framework: xUnit

**Decision:** xUnit is used for all test projects (`SanctionScreen.Matching.Tests`,
`SanctionScreen.Application.Tests`, `SanctionScreen.Api.IntegrationTests`).

**Reasoning:** xUnit is the de facto default for modern .NET projects (it is
what `dotnet new xunit` scaffolds, and what most current .NET OSS uses), has
first-class `dotnet test` support, and the brief explicitly asked for xUnit
for the matching engine tests. Using the same framework everywhere avoids
mixing test runners for no benefit.

## No fuzzy-matching NuGet packages

**Decision:** `SanctionScreen.Matching` takes no NuGet dependencies at all —
not even a general-purpose string-similarity package.

**Reasoning:** this is a hard requirement from the brief, not just a
preference: the hand-written matching engine (normalization, transliteration,
phonetic key, Jaro-Winkler, token alignment, scoring) is the entire value
proposition of this project. Pulling in an off-the-shelf fuzzy-matching
library would both violate that requirement and undercut the portfolio point
of the project.

## Database access: Dapper + hand-written T-SQL, no EF Core

**Decision:** when `SanctionScreen.Infrastructure` is implemented (Phase 3),
data access will use Dapper over hand-written T-SQL stored procedures/scripts,
not Entity Framework Core.

**Reasoning:** the brief mandates a T-SQL-only database layer with no EF Core.
Dapper is a thin, widely-used micro-ORM that maps query results to objects
without taking over SQL generation, so it fits "T-SQL only" better than a
full ORM would. This decision is recorded now, ahead of Phase 3, so the
`Infrastructure` project stub already assumes this direction.

## Migration tooling: plain numbered .sql files for now

**Decision:** `database/migrations/` will hold plain numbered `.sql` files
(e.g. `0001_create_sanctioned_entities.sql`) applied in order, rather than
adopting a migration-runner package (such as DbUp) in Phase 1.

**Reasoning:** no migrations exist yet in this run (Phase 3 is paused — see
`docs/PLAN.md`), so committing to a specific runner now would be premature.
Plain numbered files keep the folder meaningful today and leave the door open
to adopt a lightweight runner (DbUp is the leading candidate, since it is a
small library purpose-built for "just run my .sql files in order" without
pulling in a full ORM) once Phase 3 actually starts and a real SQL Server
instance is available to test against.

## Phases 3–5 paused pending a Docker/SQL Server decision

**Decision:** stop after Phase 2 and leave `SanctionScreen.Infrastructure`,
`SanctionScreen.Api`, and the non-matching test/benchmark projects as clean,
empty, building stubs.

**Reasoning:** this machine has no Docker, no WSL, and no running SQL Server
engine. Writing database or API code against an engine that cannot be
reached would mean either faking success or leaving untested code in the
repository, both of which are worse than stopping cleanly at a real,
fully-tested milestone (Phase 2) and asking the developer how they want to
get a SQL Server instance running (Docker Desktop, WSL2, or a remote
instance) before continuing.

## Package policy

**Decision:** every NuGet package added to any project must be logged in
`docs/PACKAGES.md` with its name, version, purpose, and why it was chosen over
alternatives, and the project should take as few packages as possible.

**Reasoning:** this is a direct requirement from the brief, aimed at keeping
the dependency footprint small, auditable, and defensible in a portfolio
project meant to demonstrate the author's own engineering judgment.
