# Packages

Every NuGet package used anywhere in this solution, logged with its purpose
and why it was chosen over alternatives. The goal is to keep this list as
short as possible — see `docs/DECISIONS.md` for the package policy.

| Package | Version | Used in | Purpose | Why this over alternatives |
|---|---|---|---|---|
| xunit | 2.9.3 | `SanctionScreen.Matching.Tests`, `SanctionScreen.Application.Tests`, `SanctionScreen.Api.IntegrationTests` | Unit/integration test framework. | De facto standard for modern .NET; what `dotnet new xunit` scaffolds; required by the brief for the matching engine tests. Chosen over NUnit/MSTest to keep one test framework across the whole solution. |
| xunit.runner.visualstudio | 3.1.4 | same test projects | Lets `dotnet test` and IDE test explorers discover and run xUnit tests. | Standard companion package for xUnit; no real alternative for this role. |
| Microsoft.NET.Test.Sdk | 17.14.1 | same test projects | MSBuild/test-host integration required for any .NET test project. | Required by the `dotnet test` tooling itself, not an optional choice. |
| coverlet.collector | 6.0.4 | same test projects | Code coverage data collector for `dotnet test`. | Default coverage collector scaffolded by `dotnet new xunit`; kept so coverage reporting is available later without adding a package then. |
| Microsoft.AspNetCore.OpenApi | 10.0.15 | `SanctionScreen.Api` | Generates the OpenAPI document the ASP.NET Core Web API template wires up by default. | Built into the `webapi` template and maintained by Microsoft as part of ASP.NET Core itself, so it needs no separate justification over a third-party OpenAPI generator at this stage (Swagger UI packaging, if wanted, is decided in Phase 4 — see below). |
| Dapper | 2.1.100 | `SanctionScreen.Infrastructure` | Micro-ORM: maps T-SQL query/stored-procedure results to objects without generating any SQL itself. | Matches the brief's "T-SQL only, no EF Core" requirement — Dapper never writes a query for you, it only maps the results of queries you wrote by hand. The de facto standard choice for this role in .NET. |
| Microsoft.Data.SqlClient | 8.0.0 | `SanctionScreen.Infrastructure` | The actual ADO.NET driver to SQL Server — connections, `SqlBulkCopy`, transactions. Dapper and `SqlBulkCopy` both need a real `IDbConnection`/`SqlConnection` underneath. | The actively-maintained Microsoft SQL Server client (the older in-box `System.Data.SqlClient` is in maintenance mode); not really a choice so much as the only current option. |
| CsvHelper | 33.1.0 | `SanctionScreen.Infrastructure` | Parses the synthetic sample CSV and the real OFAC SDN/ALT CSV exports, including RFC4180 quoted fields with embedded commas/quotes (OFAC's `Remarks` column routinely contains both). | A hand-rolled `string.Split(',')` parser would silently mis-split exactly this kind of quoted field — a correctness bug that is especially unacceptable in sanctions-screening data. CsvHelper is the long-established standard library for this in .NET, which is why it was worth the one extra package. Pinned to the 33.x line specifically: 34.x is a from-scratch rewrite with an entirely different API surface (no more `CsvConfiguration`/`CsvReader(TextReader, config)`); 33.1.0 is the last release on the classic, well-documented API this project's code is written against. |
| Testcontainers.MsSql | 4.17.0 | `SanctionScreen.Infrastructure.Tests` | Spins up a real, throwaway SQL Server 2022 container for the import integration test, then tears it down automatically. | Lets the test suite prove the schema/migrations/import logic against a real SQL Server engine (required — this project is explicitly T-SQL-only, so no in-memory fake database would actually prove anything) without a developer having to remember to start one by hand before running `dotnet test`. Already the documented plan for this stack (see `docs/PLAN.md`/`docs/DECISIONS.md`). |
| Swashbuckle.AspNetCore | 11.0.1 | `SanctionScreen.Api` | Swagger/OpenAPI document generation plus the interactive Swagger UI page. | The brief explicitly asks for a working Swagger **UI**, not just an OpenAPI JSON document — the built-in `Microsoft.AspNetCore.OpenApi` package (already present from Phase 1's scaffolding) only generates the document, with no bundled UI, so it was removed and replaced with Swashbuckle, which brings both the generator and the UI in one package rather than two. Pulls in `Microsoft.OpenApi` 3.x as a transitive dependency, which moved every model type into the flat `Microsoft.OpenApi` namespace and changed schema/media-type `Example` to a plain `System.Text.Json.Nodes.JsonNode` — both adjusted for in `ScreeningExamplesOperationFilter`. |
| Microsoft.Extensions.DependencyInjection | 11.0.0 | `SanctionScreen.Application.Tests` | A real, minimal `IServiceProvider`/`ServiceCollection` for `DispatcherTests`, so the hand-rolled CQRS dispatcher is proven against the actual DI container it runs under in `SanctionScreen.Api`, not a hand-faked stand-in. | Test-only dependency — `SanctionScreen.Application` itself still takes zero NuGet packages (see below); only its test project needs a concrete container to construct. |

No packages have been added to `SanctionScreen.Domain` or
`SanctionScreen.Matching` — in particular, `SanctionScreen.Matching` is
required by the brief to have zero external dependencies beyond the base
class library, so it is expected to stay empty in this table permanently.
**`SanctionScreen.Application` also stays at zero NuGet packages through
Phase 4** — its hand-rolled CQRS dispatcher depends only on the base-class-
library `System.IServiceProvider`, not `Microsoft.Extensions.DependencyInjection`,
and its options classes are plain POCOs bound by `SanctionScreen.Api`'s
composition root rather than `IOptions<T>` — see docs/DECISIONS.md.

Packages that will be needed starting in later phases (not added yet, listed
here so the intent is visible ahead of time):

- **BenchmarkDotNet** (Phase 5) — standard .NET benchmarking harness, used in
  `SanctionScreen.Benchmarks`.
