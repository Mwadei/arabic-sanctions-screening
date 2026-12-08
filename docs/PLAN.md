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
- **Phases 3–5 — Database/import, Application+API, Demo/integration/perf:
  paused, pending a decision about installing Docker (see below).**

### Why phases 3–5 are paused

This development machine currently has no Docker, no WSL, and no running SQL
Server engine (only the unrelated `SQLWriter` Windows service, which is not a
database server). Phase 3 needs a real SQL Server instance to run migrations
and stored procedures against, and phases 4–5 build on top of that database
layer. Rather than writing untested database code against an engine that
cannot be reached, the plan is to:

1. Finish Phase 1 (full solution skeleton, all projects building) and Phase 2
   (the matching engine, which needs no database at all) completely and
   solidly in this run.
2. Leave `SanctionScreen.Infrastructure`, `SanctionScreen.Api`, and all test/
   benchmark stub projects in place as clean, empty, building stubs so the
   full shape of the solution is visible and ready to receive real code.
3. Stop and hand the project back to the developer to decide whether to
   install Docker Desktop (or WSL2 + SQL Server, or point at a remote SQL
   Server instance) before continuing into Phase 3.

This keeps every phase independently honest: nothing is faked or stubbed out
with fake success, and the parts that do exist (Phases 1–2) are fully real,
tested, and complete.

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
README and understand what the project does and why it matters.

### Phase 7 — Review + delivery

A fresh-clone build/test run to catch anything that only worked because of
leftover local state, and a `docs/DELIVERY.md` report summarizing the result.

**Done when:** the fresh clone builds and passes tests. Then **stop** and wait
for the human before ever creating a public GitHub repository.

## Solution layout

```
SanctionScreen/
├── src/
│   ├── SanctionScreen.Domain/          # Entities, value objects, zero dependencies
│   ├── SanctionScreen.Matching/        # Pure matching engine — no I/O, no DB, no web
│   ├── SanctionScreen.Application/     # Commands, queries, handlers, interfaces, DTOs
│   ├── SanctionScreen.Infrastructure/  # Dapper repositories, OFAC importer, migration runner (stub this run)
│   └── SanctionScreen.Api/             # Controllers, auth, rate limiting, Swagger (stub this run)
├── tests/
│   ├── SanctionScreen.Matching.Tests/      # xUnit — the important one this run
│   ├── SanctionScreen.Application.Tests/   # stub this run
│   └── SanctionScreen.Api.IntegrationTests/# stub this run
├── benchmarks/SanctionScreen.Benchmarks/   # stub this run (BenchmarkDotNet, wired up later)
├── database/migrations/                # empty this run, numbered .sql files land here later
├── data/sample/                        # synthetic-list.csv lands here later
├── docs/                                # this plan, decisions log, package log
├── .github/workflows/ci.yml            # restore, build, test on push/PR
├── docker-compose.yml                  # API + SQL Server 2022 container (not run this machine)
├── .gitignore / .editorconfig / LICENSE (MIT)
└── README.md                           # placeholder this run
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
