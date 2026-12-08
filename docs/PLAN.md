# SanctionScreen — Project Plan

Arabic-aware sanctions name screening engine and API, built around the OFAC SDN
public sanctions list. The project's central claim is that most open-source
screening tools do a poor job matching Arabic names against their many
different Latin-script transliterations (for example, محمد can appear as
Muhammad, Mohammed, Mohamed, or Mohamad). SanctionScreen closes that gap with a
hand-written normalization, transliteration, and fuzzy-matching pipeline
purpose-built for Arabic names.

## Status

- **Phase 1 — Scaffolding: done.** Full solution skeleton built, all
  projects build cleanly on `net10.0`.
- **Phase 2 — Matching engine: done.** Normalization, transliteration,
  phonetic key, hand-written Jaro-Winkler, token alignment, scoring, and
  explanation are implemented in `SanctionScreen.Matching`, with every
  mandatory Arabic test case passing in `SanctionScreen.Matching.Tests`
  (122 tests, all green).
- **Phase 3 — Database + import: done.** Schema, migrations, stored
  procedures, and both list importers are implemented in
  `SanctionScreen.Infrastructure`. Verified against a real, running SQL
  Server 2022 container (via `docker compose up -d sql-server`): migrations
  applied cleanly, the 50-entity synthetic list imported atomically with
  Arabic-script primary names round-tripping exactly, and
  `usp_GetCandidatesByPhoneticKeys` returned sensible candidates — plus the
  real `OfacSdnListSource`/`ListImporter` code was run by hand against the
  live OFAC SDN feed (not just inspected), importing all 19,568 real
  entities/20,216 aliases alongside the synthetic list without disturbing
  it. The automated suite (`SanctionScreen.Infrastructure.Tests`, 19 tests)
  spins up its own disposable SQL Server via Testcontainers and proves the
  synthetic-list path; see `docs/DECISIONS.md` for the OFAC live-feed
  numbers and why that part of the proof is manual rather than in CI.
- **Phase 4 — Application + API: done.** Lightweight hand-rolled CQRS
  (`SanctionScreen.Application`: commands/queries, handlers, a reflection-based
  dispatcher, repository ports — zero NuGet packages) and a full ASP.NET Core
  Web API (`SanctionScreen.Api`: controllers, API-key auth + admin key,
  built-in rate limiting, ProblemDetails validation, privacy-safe JSON
  logging, Swagger UI with working synthetic-list examples) now implement
  every route in the brief. Verified against the live `docker compose`
  SQL Server container (both the 50-row synthetic list and the full
  19,568-entity real OFAC-SDN list loaded side by side): a real Arabic
  transliteration match (عبدالرحمن القحطاني / "Abdurrahman Al Qahtani",
  score 1.0, full per-token explanation), batch screening, entity-by-id
  lookup with aliases, list status, the admin list-refresh trigger, the
  health check, 401/403 auth enforcement, 400 validation errors, and 429
  rate limiting all confirmed working by hand; `SanctionScreen.Application.Tests`
  adds 28 handler-level unit tests against fake repositories (122 + 19 + 28
  = 169 tests, all green). See `docs/DECISIONS.md` for the design decisions
  this phase made, including one known candidate-pool limitation flagged for
  Phase 5.
- **Phase 5 — Demo/integration/perf: done.** Fixed the candidate-pool-
  starvation limitation Phase 4 flagged: `usp_GetCandidatesByPhoneticKeys`
  (migration 005) now caps candidates per requested phonetic key instead of
  globally, proven by a new `SanctionScreen.Infrastructure.Tests` case (205
  decoy entities sharing a popular key no longer crowd out a target entity
  reachable via a second, rare key) and confirmed live against the real
  OFAC-scale database: a screening call for "Mohamad Al Rashidi" — the exact
  query that used to return only OFAC noise — now correctly returns SYN-001
  at score 1.0. Added a static demo page (`src/SanctionScreen.Api/wwwroot/`:
  plain HTML/CSS/JS, Arabic-aware RTL input, threshold slider, a results
  table with a score bar and expandable per-match explanation), manually
  verified against the live API with both an Arabic-script and a Latin-
  transliteration query, both rendering real matches with populated
  explanations. `SanctionScreen.Api.IntegrationTests` (previously an empty
  stub) now boots the real API via `WebApplicationFactory<Program>` against
  its own disposable Testcontainers SQL Server (fully isolated from the
  long-lived `docker compose` database), covering an end-to-end Arabic-name
  match, batch screening, entity lookup, list status, the admin-gated
  refresh endpoint (allowed and forbidden), auth rejection, validation
  errors, and the health check — 15 tests, all green.
  `SanctionScreen.Benchmarks` (previously an empty stub) now measures both a
  full screening call against the live ~19,568-entity OFAC-scale database
  (31.77 ms mean) and the pure in-memory matching engine cost with no I/O
  (2.582 μs mean) — see `docs/benchmark-results.md` for the real numbers
  from an actual run on this machine and what the roughly 12,300x gap
  between them means for where screening latency actually comes from.
  Final count: `SanctionScreen.Matching.Tests` 122 + `SanctionScreen.Application.Tests`
  28 + `SanctionScreen.Infrastructure.Tests` 20 (19 Phase 3/4 + 1 new) +
  `SanctionScreen.Api.IntegrationTests` 15 (new) = 185 tests, all passing;
  `dotnet build` is 0 warnings/0 errors across the whole solution. See
  `docs/DECISIONS.md` for this phase's design decisions, including the
  demo page's API-key handling and the two distinct 400-shape finding from
  the integration tests.
- **Phase 6 — Documentation: done.** `README.md` rewritten in full (problem
  statement, architecture diagram, matching pipeline summary with a real
  worked example, quick start for both Docker and local SQL Server, real
  `curl` examples for all six routes using actual synthetic-list entities
  and the real DTO shapes, the real 185-test breakdown, the real benchmark
  numbers, and an honest limitations/roadmap section), `README.ar.md` (a
  shorter Arabic-language summary linking back to the English README),
  `docs/matching-algorithm.md` (a full engineering walkthrough of every
  pipeline stage plus three worked examples with scores and explanations
  produced by actually running `NameMatchEngine.Match` against the compiled
  library, not hand-estimated), and `docs/linkedin-post.md` (an English and
  an Arabic draft post, written in first person, covering the vowel-fuzzing
  Jaro-Winkler decision and the Phase 5 candidate-pool-starvation bug and
  fix). `dotnet build` re-confirmed clean (0 warnings/0 errors) after this
  phase; no source, test, or database file was touched.
- **Phase 7 — Review + delivery: done.** Fixed the two known bugs flagged at
  the end of Phase 6 (Dockerfile's `COPY SanctionScreen.sln` referenced a file
  that doesn't exist — fixed to copy `SanctionScreen.slnx`; `docker-compose.yml`
  had no `ApiKeys` values at all — fixed with committed synthetic-data demo
  defaults, see `docs/DECISIONS.md` for why that's safe here), then did a true
  fresh-clone test: a real `git clone` of this repository (not a file copy)
  into a clean temp folder, `dotnet build`/`dotnet test` run there (186 tests,
  all passing — one more than Phase 6's 185; see below), and
  `docker compose up --build` built and run completely fresh, with real
  `curl` calls proving the health check, Swagger UI, the demo page, API-key
  auth (401/403), the admin refresh endpoint, batch screening, entity lookup,
  rate limiting (429 on the 31st request in a window), and both a Latin- and
  an Arabic-script screening call all actually work end to end — not just
  that the containers came up. That process found and fixed two more bugs
  neither Phase 6 nor any earlier phase had caught: a missing
  `.dockerignore` (a host-built `obj/` directory, if one happened to exist
  from running `dotnet build` locally first, would get copied over the
  container's own fresh restore and break `dotnet publish` with a confusing
  Windows-path NuGet error), and `MigrationRunner` assuming its target
  database already existed rather than creating it — true for every
  developer's own hand-created local database and for Testcontainers' default
  connection string (which targets `master`), but not true for a brand-new
  SQL Server container with nothing in it yet, which is exactly what
  `docker compose up` itself produces. Each fix was re-verified against
  another fresh clone before being considered resolved; see `docs/DECISIONS.md`
  for all four fixes' full reasoning and `docs/DELIVERY.md` for the complete
  delivery report. No GitHub repository was created and no remote was
  touched — publishing remains a separate decision for the developer.

### Why phases 3–5 were paused, and why that's now resolved

This development machine originally had no Docker, no WSL, and no running
SQL Server engine (only the unrelated `SQLWriter` Windows service, which is
not a database server), so Phases 3–5 were paused after Phase 2 pending a
decision about how to get a real SQL Server instance running — see
`docs/DECISIONS.md`'s "Phases 3–5 paused" entry for the reasoning at the
time. Docker Desktop was later installed and confirmed working, which
resolved the blocker; Phase 3 (this phase) resumed and is now complete.
Phases 4–5 remain not started, by design — each phase in this project stops
at a real, fully-tested milestone rather than reaching ahead into the next
one.

### Running a real OFAC SDN import by hand (Phase 4 will add a proper trigger for this)

There is deliberately no CLI/admin endpoint for this yet — that belongs with
Phase 4's API work. To run one now: start the SQL Server container
(`docker compose up -d sql-server`), create the `SanctionScreen` database if
it doesn't exist yet, then run code equivalent to:

```csharp
var connectionString = "Server=localhost,1433;Database=SanctionScreen;User Id=sa;Password=<see docker-compose.yml>;TrustServerCertificate=True;";
await new MigrationRunner(connectionString, "database/migrations").ApplyAsync();

// Synthetic list (no internet required):
await new ListImporter(connectionString).ImportAsync(new SyntheticCsvListSource("data/sample/synthetic-list.csv"));

// Real OFAC SDN list (internet required; see docs/DECISIONS.md for the URLs/format):
using var httpClient = new HttpClient();
await new ListImporter(connectionString).ImportAsync(new OfacSdnListSource(httpClient, new OfacImportOptions()));
```

This exact sequence (synthetic import, then OFAC import, into the same
database) is what was actually run during Phase 3 development to produce
the verification numbers above.

## Phase roadmap

### Phase 1 — Scaffolding

Plan doc, solution and project layout, `.gitignore`, `.editorconfig`, MIT
`LICENSE`, `docker-compose.yml`, `.github/workflows/ci.yml`, git init, first
commit(s).

**Done when:** `dotnet build` succeeds for the whole solution.

### Phase 2 — Matching engine

Arabic and Latin name normalization, rule-based transliteration, a phonetic
key for candidate lookup, hand-written Jaro-Winkler similarity, token
alignment across word order and missing tokens, weighted scoring, and a
structured match explanation. No database involved at all — this stage is a
pure, dependency-free library plus its unit tests.

**Done when:** all mandatory Arabic test cases (documented in
`SanctionScreen.Matching.Tests`) pass.

### Phase 3 — Database + import

T-SQL migration scripts, stored procedures, a synthetic sample-list importer,
and a real OFAC SDN list reader/importer.

**Done when:** the synthetic list imports successfully (and the real OFAC SDN
list too, if network access allows at that point).

### Phase 4 — Application + API

CQRS-style handlers, HTTP routes, authentication, rate limiting, request
validation, logging, Swagger/OpenAPI docs, and a screening audit log.

**Done when:** every route works from the Swagger UI against the synthetic
list.

### Phase 5 — Demo page + integration + performance

A static `wwwroot` demo page for manual screening, integration tests against
the full stack, and a BenchmarkDotNet project measuring matching throughput.

**Done when:** integration tests pass and real performance numbers exist.

### Phase 6 — Documentation

Full `README.md`, `README.ar.md` (Arabic summary), `docs/matching-algorithm.md`,
an architecture diagram, and a `docs/linkedin-post.md` draft.

**Done when:** someone who has never heard of sanctions screening can read the
README and understand what the project does and why it matters. **Done** —
see the Phase 6 entry in Status above.

### Phase 7 — Review + delivery

A fresh-clone build/test run to catch anything that only worked because of
leftover local state, and a `docs/DELIVERY.md` report summarizing the result.

**Done when:** the fresh clone builds and passes tests. Then **stop** and wait
for the human before ever creating a public GitHub repository. **Done** — see
the Phase 7 entry in Status above and `docs/DELIVERY.md`. No GitHub
repository was created; that remains the developer's own call.

## Solution layout

```
SanctionScreen/
├── src/
│   ├── SanctionScreen.Domain/          # Entities, value objects, zero dependencies
│   ├── SanctionScreen.Matching/        # Pure matching engine — no I/O, no DB, no web
│   ├── SanctionScreen.Application/     # Commands, queries, handlers, interfaces, DTOs — zero NuGet packages
│   ├── SanctionScreen.Infrastructure/  # Dapper repositories, migration runner, synthetic + OFAC importers
│   └── SanctionScreen.Api/             # Controllers, auth, rate limiting, Swagger UI, wwwroot/ static demo page
├── tests/
│   ├── SanctionScreen.Matching.Tests/          # xUnit — Phase 2, 122 tests
│   ├── SanctionScreen.Infrastructure.Tests/    # xUnit — Phase 3/5/7, 21 tests (import/schema + OFAC CSV parsing + the Phase 5 candidate-pool-starvation fix + the Phase 7 fresh-database-creation fix)
│   ├── SanctionScreen.Application.Tests/       # xUnit — Phase 4, 28 tests (handlers against fake repositories)
│   └── SanctionScreen.Api.IntegrationTests/    # xUnit — Phase 5, 15 tests (WebApplicationFactory + Testcontainers, full HTTP pipeline)
├── benchmarks/SanctionScreen.Benchmarks/   # BenchmarkDotNet — Phase 5, see docs/benchmark-results.md
├── database/migrations/                # 001_create_schema.sql, 002_create_staging_tables.sql, 003_create_types_and_procedures.sql, 004_create_phase4_procedures.sql, 005_fix_candidate_lookup_per_key_cap.sql
├── data/sample/synthetic-list.csv      # 50 fictional entities, applied by SyntheticCsvListSource
├── docs/                                # this plan, decisions log, package log
├── .github/workflows/ci.yml            # restore, build, test on push/PR
├── docker-compose.yml                  # API + SQL Server 2022 container — tested against this phase
├── .gitignore / .editorconfig / LICENSE (MIT)
└── README.md                           # full README — Phase 6
```

Target framework: `net10.0` across all projects (see `docs/DECISIONS.md`).
`SanctionScreen.Matching` has zero external dependencies beyond the base
class library, so it can be published as a standalone NuGet package later.

## Phase 2 pipeline in detail

```
Input name
↓ ArabicNormalizer        strip diacritics/tatweel, unify hamza/alef forms,
                           ة→ه, ى→ي, ؤ→و, ئ→ي, Arabic-Indic digits→Latin,
                           collapse whitespace, unify split/attached "Abd al-"
↓ ArabicTransliterator    rule-based table → several Latin candidates
                           (محمد → muhammad / mohammed / mohamed), definite
                           article handling with optional sun-letter
                           assimilation
↓ LatinNormalizer         lowercase, strip punctuation, -/' as separators,
                           ou/oo→u, ee→i, ph→f, doubled letters→single,
                           abdel/abdul/abd al/abd el → one canonical form,
                           al-/el- prefix handling, recognizes bin/ibn/bint/
                           abu/ben as low-weight connectors (never dropped)
↓ PhoneticKeyGenerator    Soundex/Metaphone-inspired key for Latinized Arabic;
                           candidate lookup only, never used in the final score
↓ TokenAligner + JaroWinkler  hand-written Jaro-Winkler per token; best
                           pairing between input and candidate tokens,
                           tolerant of word order and missing middle names
↓ Scorer                  weighted final score (rarer tokens weigh more),
                           penalizes unmatched tokens, optional small boost
                           hook for date-of-birth/nationality match, default
                           threshold 0.85 (configurable)
↓ MatchExplainer           structured explanation: which input token matched
                           which candidate token, the similarity, which rule
                           fired
```

See `docs/matching-algorithm.md` (written in Phase 6) for the full writeup,
and `SanctionScreen.Matching.Tests` for the mandatory Arabic test cases this
pipeline must satisfy before Phase 2 is considered done.
