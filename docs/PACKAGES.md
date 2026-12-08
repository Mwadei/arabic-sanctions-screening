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

No packages have been added yet to `SanctionScreen.Domain`,
`SanctionScreen.Matching`, `SanctionScreen.Application`,
`SanctionScreen.Infrastructure`, `SanctionScreen.Api`, or
`SanctionScreen.Benchmarks` — in particular, `SanctionScreen.Matching` is
required by the brief to have zero external dependencies beyond the base
class library, so it is expected to stay empty in this table permanently.

Packages that will be needed starting in later phases (not added yet, listed
here so the intent is visible ahead of time):

- **Dapper** (Phase 3) — micro-ORM for mapping T-SQL query results to objects
  without generating SQL itself, matching the "T-SQL only, no EF Core"
  requirement. See `docs/DECISIONS.md`.
- **BenchmarkDotNet** (Phase 5) — standard .NET benchmarking harness, used in
  `SanctionScreen.Benchmarks`.
- **Swashbuckle.AspNetCore** or the built-in `Microsoft.AspNetCore.OpenApi`
  (Phase 4) — Swagger/OpenAPI documentation for the API. Final pick will be
  logged here once Phase 4 starts.
