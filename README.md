# SanctionScreen

[![CI](https://github.com/Mwadei/arabic-sanctions-screening/actions/workflows/ci.yml/badge.svg)](https://github.com/Mwadei/arabic-sanctions-screening/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)
![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet&logoColor=white)

An Arabic-aware sanctions name-screening engine and API, built from the
ground up around the public OFAC SDN sanctions list — a hand-written
normalization, transliteration, and fuzzy-matching pipeline purpose-built for
Arabic-origin names, not a generic string-similarity library pressed into
service after the fact.

[العربية](README.ar.md) · [Matching algorithm deep dive](docs/matching-algorithm.md)

## The problem

Most open-source and off-the-shelf screening tools do a poor job matching
Arabic names, because Arabic short vowels (fatha, damma, kasra) have no
single fixed Latin spelling. The same person's name gets transliterated
differently by every government, bank, and airline that touches it. Take a
single fictional test record from this project's own sample list: **محمد
الرشيدي** appears across its aliases as *Mohammed Al-Rashidi*, *Muhammad
Al-Rashidi*, *Mohamed Al-Rashidi*, and *Mohammad Al Rashidi* — four spellings,
all correct, none of them a typo. A generic fuzzy-matching library (plain
Levenshtein distance, off-the-shelf Jaro-Winkler, a phonetic algorithm tuned
for English surnames) scores most of these pairs as only "fairly similar"
rather than "the same name," which is exactly backwards for a compliance
system: miss the match and a sanctioned person opens an account under an
alternate spelling; over-match and analysts drown in false positives. This
project exists to close that specific, narrow gap.

## Demo

![Demo](docs/demo.gif)

*(Placeholder — record this from the live demo page once the stack is
running locally; see Quick start below. The page itself is real and working
today, the GIF just hasn't been captured yet.)*

## Features

- **Hand-written Arabic-aware matching engine** — Arabic normalization,
  rule-based transliteration, phonetic candidate keys, a domain-tuned
  Jaro-Winkler, token alignment, weighted scoring, and a structured
  explanation. Zero NuGet packages — no fuzzy-matching library underneath.
- **Phonetic candidate lookup** so a list with tens of thousands of entities
  doesn't need a full Jaro-Winkler pass on every one of them for every query.
- **Single-name and batch screening** endpoints, both returning a full
  per-token match explanation, not just a score.
- **Secondary-signal boost** — an optional date-of-birth/nationality match
  nudges the score up slightly when supplied.
- **Compliance audit logging** — every screening call is written in full to
  a `ScreeningAudit` database row, while the operational log stream never
  carries a raw name (only a SHA-256 hash and the name's length).
- **API-key authentication** with a separate, additional admin key gating the
  list-refresh endpoint, plus per-key rate limiting.
- **Swagger / OpenAPI UI** with working, pre-filled example requests against
  the synthetic sample list.
- **Static demo page** — plain HTML/CSS/JS, right-to-left-aware input, a
  match-threshold slider, and an expandable per-match explanation table.
- **Real OFAC SDN importer** alongside a 50-entity synthetic sample list, so
  the whole stack is testable and demoable without needing the real feed.
- **Docker Compose stack** — API + SQL Server 2022 in two services.
- **186 automated tests, all green**, across the matching engine,
  application layer, database/import, and a full-HTTP-pipeline integration
  suite — see [Tests](#tests) below.

## Architecture

```mermaid
graph TD
    Demo["wwwroot demo page<br/>(static HTML/CSS/JS)"] -->|HTTP| Api
    Api["SanctionScreen.Api<br/>controllers, auth, rate limiting, Swagger"] --> Application
    Api --> Infrastructure
    Infrastructure["SanctionScreen.Infrastructure<br/>Dapper repositories, migrations, list importers"] --> Application
    Infrastructure --> Matching
    Application["SanctionScreen.Application<br/>CQRS commands/queries, handlers, validation"] --> Matching
    Application --> Domain
    Infrastructure --> Domain
    Matching["SanctionScreen.Matching<br/>pure matching engine, zero dependencies"]
    Domain["SanctionScreen.Domain<br/>entities and value objects"]
    Infrastructure -->|Dapper / T-SQL| SqlServer[(SQL Server)]
```

- **`SanctionScreen.Domain`** — plain entities and value objects, no
  dependencies on anything else in the solution.
- **`SanctionScreen.Matching`** — the pure, dependency-free matching engine:
  normalization, transliteration, phonetic keys, Jaro-Winkler, token
  alignment, scoring, and explanation. No I/O, no database, no web — it only
  compares two strings and explains why they did or didn't match.
- **`SanctionScreen.Application`** — hand-rolled CQRS (commands, queries,
  handlers, a reflection-based dispatcher), repository ports, and input
  validation. Zero NuGet packages here either — it depends only on the base
  class library plus `Domain` and `Matching`.
- **`SanctionScreen.Infrastructure`** — Dapper repositories over hand-written
  T-SQL stored procedures, the migration runner, and both list importers
  (synthetic CSV, real OFAC SDN). The only layer that talks to SQL Server.
- **`SanctionScreen.Api`** — ASP.NET Core controllers, API-key + admin-key
  auth middleware, rate limiting, ProblemDetails validation, Swagger UI, and
  the static demo page under `wwwroot/`. Thin by design: it maps HTTP to a
  command/query and dispatches, nothing else.
- **SQL Server** — the only datastore. No EF Core anywhere in the stack —
  every query is a hand-written stored procedure, called through Dapper.

## How matching works

```
Input name
  -> ArabicNormalizer       strip diacritics/tatweel, unify hamza/alef forms,
                            ة->ه, ى->ي, ؤ->و, ئ->ي, Arabic-Indic digits->Latin,
                            join split "عبد " + next word into one word
  -> ArabicTransliterator   curated lexicon lookup first (محمد -> muhammad /
                            mohammed / mohamed / mohamad), generic
                            letter-by-letter fallback otherwise, with
                            "abd-" and definite-article ("ال") handling
  -> LatinNormalizer        lowercase, strip punctuation, fold ou/oo->u,
                            ee->i, ph->f, collapse doubled letters, canonicalize
                            every abdul/abdel/abd al/abdurrahman-style spelling
                            to one token, tag bin/ibn/bint/abu/ben as
                            low-weight connectors
  -> PhoneticKeyGenerator   Soundex/Metaphone-style key, candidate lookup
                            only — never used in the final score
  -> TokenAligner           greedy best-first pairing between input and
                            candidate tokens, tolerant of word order and a
                            missing middle name
  -> JaroWinkler            hand-written, with a/e, e/i, o/u treated as
                            equal (Arabic short vowels have no fixed Latin
                            spelling)
  -> Scorer                 weighted score — rarer tokens weigh more than
                            common given names, an unmatched input token
                            costs more than an unmatched candidate token,
                            default match threshold 0.85
  -> MatchExplainer          structured, per-token explanation of the score
```

See [`docs/matching-algorithm.md`](docs/matching-algorithm.md) for the full
engineering writeup, including the scoring weights and real worked examples.

**Worked example**, using an actual entity from the sample list (`SYN-003`):
screening `"Abdul Rahman Al-Qahtani"` against the candidate's Arabic primary
name `"عبدالرحمن القحطاني"` scores a perfect `1.0` — a real, directly
reproducible run of `NameMatchEngine.Match`, simplified to the shape the API
actually returns:

```json
{
  "queryName": "Abdul Rahman Al-Qahtani",
  "matchedName": "عبدالرحمن القحطاني",
  "score": 1.0,
  "isMatch": true,
  "explanation": [
    { "input": "abdrahman", "candidate": "abdrahman", "similarity": 1.0, "rule": "abd-prefix canonicalization" },
    { "input": "alqahtani", "candidate": "alqahtani", "similarity": 1.0, "rule": "definite article handling" }
  ]
}
```

Both spellings canonicalize to the same two tokens — "abdrahman" (every
Abdul-/Abdel-/Abdur-/Abd al- Rahman spelling collapses to this one form) and
"alqahtani" (every Al-/Al / Alqahtani spelling of the definite article does
the same) — which is exactly the class of spelling variation this project's
pipeline exists to recognize as one name.

## Quick start

### With Docker (recommended)

`docker-compose.yml` brings up SQL Server 2022 and the API together, with no
manual setup required:

```bash
docker compose up --build
```

The API listens on `http://localhost:8080` (Swagger UI at `/swagger`, the
demo page at `/`, health check at `/health`). Database migrations apply
automatically on startup; the sample list does not load itself — seed it once
with the refresh endpoint (see the API reference below).

`docker-compose.yml` ships with working default API keys
(`demo-api-key-synthetic-data-only` / `demo-admin-key-synthetic-data-only`) so
the stack is authenticatable out of the box — these are synthetic-data demo
defaults, not production secrets (see `docs/DECISIONS.md`). Change them in
`docker-compose.yml` for anything beyond a local sandbox/demo.

### Without Docker

Point the API at any SQL Server instance you already have (local install,
`docker run -d -p 1433:1433 ... mcr.microsoft.com/mssql/server:2022-latest`,
or a remote instance), then configure it via user-secrets so nothing real
ever lands in a committed file:

```bash
cd src/SanctionScreen.Api
dotnet user-secrets set "ConnectionStrings:SanctionScreen" "Server=localhost,1433;Database=SanctionScreen;User Id=sa;Password=<your-password>;TrustServerCertificate=True;"
dotnet user-secrets set "ApiKeys:ApiKey" "demo-api-key-synthetic-data-only"
dotnet user-secrets set "ApiKeys:AdminApiKey" "demo-admin-key-synthetic-data-only"
dotnet run
```

Migrations apply automatically on startup, same as the Docker path. Then
seed the synthetic sample list (see below).

## Running against PostgreSQL

This project's primary, fully-documented, fully-tested stack is **SQL
Server/T-SQL** — that is the real showcase, and everything above assumes it.
A second, parallel PostgreSQL provider also exists
(`SanctionScreen.Infrastructure.Postgres`, implementing the exact same
`SanctionScreen.Application.Abstractions` interfaces as the SQL Server
repositories), for one reason only: it lets this project run on a **free,
always-on hosted demo** (Render for the API, Neon for PostgreSQL — both
genuinely free, no credit card, unlike any free SQL Server hosting option) so
LinkedIn visitors can try it live. It is purely additive — the SQL Server
path is unchanged and remains the default.

Select the provider via one config key, `Database:Provider`:
`ConnectionStrings__SanctionScreen` always holds whichever provider's
connection string is active. `SqlServer` (or leaving the key unset) is the
default and runs exactly as described above. Setting it to `Postgres` makes
the API apply migrations from `database/migrations-postgres/` instead of
`database/migrations/`, and registers the PostgreSQL repositories/importer
instead of the SQL Server ones — nothing else about the API changes.

To run the PostgreSQL path locally: point `ConnectionStrings:SanctionScreen`
at any PostgreSQL 14+ instance (a local install, `docker run -d -p 5432:5432
-e POSTGRES_PASSWORD=... postgres:16-alpine`, or a free Neon project), set
`Database:Provider` to `Postgres`, and run the API the same way as the SQL
Server quick start above — migrations apply automatically on startup, same
as always. To run just the PostgreSQL data-layer tests (a real, disposable
PostgreSQL container via Testcontainers, same pattern as the SQL Server
suite):

```bash
dotnet test tests/SanctionScreen.Infrastructure.Postgres.Tests
```

See `docs/DECISIONS.md` for the full architectural reasoning (why a second
provider rather than a full swap, how PostgreSQL's lack of table-valued
parameters and `SqlBulkCopy` were handled, and how the SQL Server
candidate-lookup per-key-cap fix carries over) and `docs/PACKAGES.md` for the
PostgreSQL-specific packages.

## API reference

All six routes, with real `curl` examples against entities that actually
exist in [`data/sample/synthetic-list.csv`](data/sample/synthetic-list.csv).
Every `/api/v1/*` route requires `X-Api-Key`; the refresh route additionally
requires `X-Admin-Api-Key`. Response shapes below are the real DTOs returned
by the controllers, abridged where noted.

**1. Screen one name** — `POST /api/v1/screening/name`

```bash
curl -X POST http://localhost:8080/api/v1/screening/name \
  -H "Content-Type: application/json" \
  -H "X-Api-Key: demo-api-key-synthetic-data-only" \
  -d '{ "name": "Mohamad Al Rashidi", "threshold": 0.85, "maxResults": 10 }'
```

```json
{
  "queryName": "Mohamad Al Rashidi",
  "thresholdUsed": 0.85,
  "matches": [
    {
      "entityId": 1,
      "sourceList": "SYNTHETIC",
      "sourceId": "SYN-001",
      "entityType": "Person",
      "matchedName": "Mohammed Al-Rashidi",
      "score": 1.0,
      "isMatch": true,
      "explanation": [
        { "input": "mohamad", "candidate": "mohamed", "similarity": 1.0, "rule": "fuzzy match (jaro-winkler)" },
        { "input": "alrashidi", "candidate": "alrashidi", "similarity": 1.0, "rule": "definite article handling" }
      ]
    }
  ],
  "durationMs": 32
}
```

(`entityId` is assigned by SQL Server's identity column at import time and
will differ on your own database — the name, score, and explanation shape are
real.)

**2. Screen a batch of names** — `POST /api/v1/screening/batch`

```bash
curl -X POST http://localhost:8080/api/v1/screening/batch \
  -H "Content-Type: application/json" \
  -H "X-Api-Key: demo-api-key-synthetic-data-only" \
  -d '{ "names": ["Mohamad Al Rashidi", "Abdul Rahman Al-Qahtani"], "threshold": 0.85 }'
```

Returns a JSON array of the same `ScreeningResult` shape as above, one entry
per input name, in order.

**3. Look up one entity by id** — `GET /api/v1/entities/{id}`

```bash
curl http://localhost:8080/api/v1/entities/3 \
  -H "X-Api-Key: demo-api-key-synthetic-data-only"
```

```json
{
  "id": 3,
  "sourceList": "SYNTHETIC",
  "sourceId": "SYN-003",
  "entityType": "Person",
  "primaryName": "عبدالرحمن القحطاني",
  "programs": "SYN-TERROR-B",
  "remarks": "Fictional test record for abd-compound canonicalization (primary name in Arabic script).",
  "listedDate": "2024-01-12",
  "updatedDate": "2024-06-02",
  "aliases": [
    { "id": 7, "aliasName": "Abdul Rahman Al-Qahtani", "aliasType": "aka" },
    { "id": 8, "aliasName": "Abdel Rahman Al-Qahtani", "aliasType": "aka" },
    { "id": 9, "aliasName": "Abdurrahman Alqahtani", "aliasType": "aka" },
    { "id": 10, "aliasName": "Abd al-Rahman Al Qahtani", "aliasType": "aka" }
  ],
  "attributes": [
    { "dateOfBirth": "1965-11-20", "nationality": "Fictiland", "placeOfBirth": "Fictional City Two" }
  ]
}
```

(Entity/alias ids are assigned by SQL Server at import time and will differ
on your own database; `sourceId`, `primaryName`, every alias spelling, and
the attribute values are the real SYN-003 row from the synthetic list.)

**4. List import status** — `GET /api/v1/lists/status`

```bash
curl http://localhost:8080/api/v1/lists/status \
  -H "X-Api-Key: demo-api-key-synthetic-data-only"
```

```json
[
  {
    "sourceList": "SYNTHETIC",
    "status": "Succeeded",
    "recordCount": 50,
    "startedAtUtc": "2026-12-08T10:15:00Z",
    "finishedAtUtc": "2026-12-08T10:15:01Z"
  }
]
```

**5. Trigger a list refresh (admin-only)** — `POST /api/v1/lists/refresh`

```bash
curl -X POST "http://localhost:8080/api/v1/lists/refresh?source=synthetic" \
  -H "X-Api-Key: demo-api-key-synthetic-data-only" \
  -H "X-Admin-Api-Key: demo-admin-key-synthetic-data-only"
```

```json
{
  "importRunId": 1,
  "sourceList": "SYNTHETIC",
  "entityCount": 50,
  "aliasCount": 68,
  "tokenCount": 356
}
```

(These three counts are exact for the committed synthetic list — 50 entities,
68 aliases across them, 356 `NameToken` rows once every primary name and
alias is normalized and tokenized.)

`source` defaults to `synthetic` (fast, no internet) when omitted; pass
`source=ofac` to download and import the real, much larger OFAC SDN list
(~19,500 entities) instead.

**6. Health check** — `GET /health`

```bash
curl http://localhost:8080/health
```

Returns plain-text `Healthy` (200) or `Unhealthy` (503), backed by a real
`SELECT 1` against the configured database.

## Tests

199 automated tests, all passing, across five test projects — 186 of them
are the original SQL Server-path suite (unchanged); the rest prove the
PostgreSQL path described above:

| Project | What it covers | Tests |
|---|---:|---:|
| `SanctionScreen.Matching.Tests` | Normalization, transliteration, Jaro-Winkler, phonetic keys, scoring — every mandatory Arabic test case | 122 |
| `SanctionScreen.Application.Tests` | CQRS handlers against fake repositories (validation, scoring pipeline, alias selection) | 28 |
| `SanctionScreen.Infrastructure.Tests` | Schema/migrations/import against a real, disposable SQL Server (Testcontainers) | 21 |
| `SanctionScreen.Api.IntegrationTests` | Full HTTP pipeline via `WebApplicationFactory`, against its own isolated database (15 SQL Server + 2 PostgreSQL end-to-end) | 17 |
| `SanctionScreen.Infrastructure.Postgres.Tests` | Schema/migrations/import/candidate-lookup against a real, disposable PostgreSQL (Testcontainers) | 11 |
| **Total** | | **199** |

`dotnet build` is clean across the whole solution: 0 warnings, 0 errors.

## Performance

Real numbers from one `BenchmarkDotNet` run on a 2017-era quad-core desktop
(Intel i7-7700, SQL Server in a local Docker container on the same machine —
see [`docs/benchmark-results.md`](docs/benchmark-results.md) for the full
machine spec and methodology):

| Benchmark | Mean | What it measures |
|---|---:|---|
| Full screening call against ~19,568 OFAC + 50 synthetic entities | **31.77 ms** | Candidate lookup + alias fetch + scoring + audit write, three DB round trips |
| Pure in-memory matching engine (one name vs. one candidate, no I/O) | **2.582 μs** | Normalize + transliterate + align + score, zero database |

The roughly **12,300x gap** between those two numbers means the matching
engine itself is not the bottleneck at this scale — three separate
`SqlConnection`s opened per screening call (one per repository) account for
nearly all of the 31.77 ms. See the roadmap below.

## Limitations and future roadmap

- **Only the OFAC SDN list is implemented.** UN and EU consolidated sanctions
  lists are a natural next step, and the importer architecture (one
  `IListSource` per feed, merged through the same staging-table pipeline) was
  built to make adding one straightforward.
- **One `SqlConnection` per repository call, per screening request.** A
  single screening call opens three separate connections (candidate lookup,
  candidate detail, audit write) instead of sharing one connection or
  transaction across the call. The benchmark above shows this is where
  real optimization effort should go first — not the matching algorithm.
- **OFAC's flat CSV format doesn't carry nationality for most entities.**
  The SDN flat-file export has no structured nationality field at all;
  `OfacSdnListSource` only recovers a best-effort date of birth and place of
  birth for `Person` records via a regex over the free-text remarks column.
  Nationality is left blank for every OFAC-sourced record as a result — a
  known, accepted accuracy trade-off of the public flat-file format, not a
  bug in the importer.
- **The candidate pool's per-phonetic-key cap is a mitigation, not a cure.**
  A single phonetic key with more genuine matches than its configured cap
  allows still drops the excess, ordered by entity id. This closed the
  specific starvation bug found during manual testing (see migration 005),
  not every theoretical case of it.
- **The static-weight scoring model is a placeholder for real corpus
  frequency.** Common-given-name weighting is currently a small, hand-picked
  hard-coded list rather than word frequencies computed from the imported
  list itself.

## Disclaimer

This is an independent educational and portfolio project, built entirely on
public data (the OFAC SDN list) and a synthetic, fictional sample list. It is
not affiliated with, endorsed by, or representative of any employer, and it
is **not** a certified, audited, or production-grade sanctions screening
solution. Do not use it to make real compliance decisions.

AI tools were used to help reach a satisfying result on this small project.

## License

MIT — see [`LICENSE`](LICENSE).
