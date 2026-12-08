# SanctionScreen

An ASP.NET Core sanctions name-screening engine focused on a problem most
open-source screening tools handle poorly: matching **Arabic names against
the many different Latin-script transliterations they appear under** (for
example, محمد can show up as Muhammad, Mohammed, Mohamed, or Mohamad). It
screens names against the public OFAC SDN sanctions list using a
hand-written normalization, transliteration, and fuzzy-matching pipeline
built specifically for Arabic names.

> **Status:** early and in progress. The matching engine (the core,
> hand-written fuzzy-matching logic) is implemented and unit tested. The
> database layer, HTTP API, and demo UI are scaffolded as building stub
> projects but not implemented yet. See `docs/PLAN.md` for the full roadmap
> and current phase status, and `docs/DECISIONS.md` for why later phases are
> currently paused.
>
> This placeholder will be replaced with a full README (what the project
> does, how to run it, example requests, and the matching algorithm writeup)
> in a later phase.

## Project layout

```
src/
  SanctionScreen.Domain/          Entities, value objects, zero dependencies
  SanctionScreen.Matching/        Pure matching engine — no I/O, no DB, no web
  SanctionScreen.Application/     Commands, queries, handlers, interfaces, DTOs
  SanctionScreen.Infrastructure/  Dapper repositories, OFAC importer, migrations (stub)
  SanctionScreen.Api/             Controllers, auth, rate limiting, Swagger (stub)
tests/
  SanctionScreen.Matching.Tests/      Unit tests for the matching engine
  SanctionScreen.Application.Tests/   stub
  SanctionScreen.Api.IntegrationTests/ stub
benchmarks/
  SanctionScreen.Benchmarks/      BenchmarkDotNet project (stub)
database/migrations/              Numbered .sql migration scripts (empty for now)
data/sample/                      Synthetic sanctions list sample data (empty for now)
docs/                              Plan, decisions log, package log
```

## License

MIT — see [`LICENSE`](LICENSE).
