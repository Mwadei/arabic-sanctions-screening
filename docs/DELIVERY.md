# Delivery report — Phase 7

This is the final, honest status of the project as committed, written after
a genuine fresh-clone build/test/run verification (not a re-check of this
same working copy). It is meant to be read by the developer deciding whether
and how to publish this repository.

## 1. What actually works — checklist

Everything below was verified during this phase by actually running it
(fresh `git clone`, not this development copy), not inferred from reading
code:

- [x] `dotnet build` — whole solution, `Release` configuration, **0 warnings,
      0 errors**.
- [x] `dotnet test` — whole solution, **186/186 tests passing** (see
      [Test counts](#3-test-counts-and-benchmark-numbers) below).
- [x] `docker compose up --build` — builds both images from scratch (no
      cached layers from any earlier phase) and brings up SQL Server 2022 and
      the API together, with **zero manual steps**.
- [x] Database migrations apply automatically on API startup, against a
      brand-new, empty SQL Server instance (the container
      `docker compose up` itself just created) — including creating the
      `SanctionScreen` database itself, not only its schema.
- [x] `GET /health` reports `Healthy`.
- [x] Swagger UI (`/swagger`) and its underlying OpenAPI document
      (`/swagger/v1/swagger.json`) both load.
- [x] The static demo page (`/`) loads, including its JS/CSS assets, and its
      own `fetch` call target (`POST /api/v1/screening/name`) was confirmed
      working independently.
- [x] API-key auth: a request with no key is `401`; `POST /api/v1/lists/refresh`
      with a valid `X-Api-Key` but no/invalid `X-Admin-Api-Key` is `403`.
- [x] `docker-compose.yml` ships working default demo API keys out of the
      box — no manual edit needed before the first run.
- [x] `POST /api/v1/lists/refresh` (admin-keyed) imports the 50-entity
      synthetic list: confirmed response
      `{"sourceList":"SYNTHETIC","entityCount":50,"aliasCount":68,"tokenCount":356}`.
- [x] `GET /api/v1/lists/status` reports the import as `Succeeded`.
- [x] A real Latin-transliteration screening call (`"Mohamad Al Rashidi"`)
      returns a correct match (`SYN-001`, score `1.0`) with a populated,
      per-token explanation.
- [x] A real Arabic-script screening call (`"عبدالرحمن القحطاني"`) returns a
      correct match (`SYN-003`, score `1.0`), proving UTF-8 Arabic text
      round-trips correctly end to end through the HTTP body, the database,
      and back.
- [x] Batch screening (`POST /api/v1/screening/batch`) returns one result per
      input name, including a genuine no-match case.
- [x] Entity lookup (`GET /api/v1/entities/{id}`) returns full detail —
      aliases, attributes, and an Arabic-script primary name rendered
      correctly in the JSON response.
- [x] Rate limiting fires exactly as documented: the 31st request from the
      same key inside one 10-second window returned `429`; the prior 30 all
      returned `200`.

Nothing in this list is aspirational — every line above was hit with a real
HTTP request against a real, freshly built container during this phase.

## 2. How to run it

### With Docker (recommended — this is the path verified above)

```bash
git clone <this-repository>
cd arabic-sanctions-screening
docker compose up --build
```

That's it — no manual edits, no secrets to set. Once both containers are up:

- API: `http://localhost:8080`
- Swagger UI: `http://localhost:8080/swagger`
- Demo page: `http://localhost:8080/`
- Health check: `http://localhost:8080/health`

Database migrations apply automatically on startup, but the sample list does
not load itself — seed it once (safe to re-run any time):

```bash
curl -X POST http://localhost:8080/api/v1/lists/refresh \
  -H "X-Api-Key: demo-api-key-synthetic-data-only" \
  -H "X-Admin-Api-Key: demo-admin-key-synthetic-data-only"
```

Then try a real screening call:

```bash
curl -X POST http://localhost:8080/api/v1/screening/name \
  -H "Content-Type: application/json" \
  -H "X-Api-Key: demo-api-key-synthetic-data-only" \
  -d '{ "name": "Mohamad Al Rashidi", "threshold": 0.85, "maxResults": 10 }'
```

The default demo keys (`demo-api-key-synthetic-data-only` /
`demo-admin-key-synthetic-data-only`) are committed synthetic-data demo
defaults, not production secrets — see `docs/DECISIONS.md`. Replace every
value in `docker-compose.yml` (API keys and the SQL password) before using
this anywhere beyond a local sandbox/demo.

### Without Docker

Point the API at any SQL Server instance you already have (local install,
a standalone `docker run` of the SQL Server image, or a remote instance),
configured via user-secrets so nothing real ever lands in a committed file:

```bash
cd src/SanctionScreen.Api
dotnet user-secrets set "ConnectionStrings:SanctionScreen" "Server=localhost,1433;Database=SanctionScreen;User Id=sa;Password=<your-password>;TrustServerCertificate=True;"
dotnet user-secrets set "ApiKeys:ApiKey" "demo-api-key-synthetic-data-only"
dotnet user-secrets set "ApiKeys:AdminApiKey" "demo-admin-key-synthetic-data-only"
dotnet run
```

Migrations apply automatically on startup (including creating the database
itself if it doesn't exist yet), exactly as in the Docker path. Then seed the
synthetic list the same way shown above, against `http://localhost:5011`
(the port `launchSettings.json` configures for `dotnet run`).

### Building and testing the whole solution

```bash
dotnet build SanctionScreen.slnx -c Release
dotnet test SanctionScreen.slnx -c Release
```

`SanctionScreen.Infrastructure.Tests` and `SanctionScreen.Api.IntegrationTests`
both spin up their own disposable SQL Server containers via Testcontainers —
Docker must be running for `dotnet test` to pass, but no other setup is
needed.

## 3. Test counts and benchmark numbers

| Project | What it covers | Tests |
|---|---|---:|
| `SanctionScreen.Matching.Tests` | Normalization, transliteration, Jaro-Winkler, phonetic keys, scoring — every mandatory Arabic test case | 122 |
| `SanctionScreen.Application.Tests` | CQRS handlers against fake repositories | 28 |
| `SanctionScreen.Infrastructure.Tests` | Schema/migrations/import against a real, disposable SQL Server (Testcontainers), including the Phase 7 fresh-database-creation fix | 21 |
| `SanctionScreen.Api.IntegrationTests` | Full HTTP pipeline via `WebApplicationFactory`, against its own isolated database | 15 |
| **Total** | | **186** |

**186/186 passing, 100% pass rate** — confirmed twice during this phase from
two independent, genuinely fresh `git clone` copies (the second one taken
after this phase's own fixes were committed), not just in this development
copy. `dotnet build` is 0 warnings/0 errors across the whole solution in both
clones.

Real benchmark numbers (full detail, machine spec, and methodology in
[`docs/benchmark-results.md`](benchmark-results.md); not re-run this phase —
nothing performance-relevant changed):

| Benchmark | Mean | What it measures |
|---|---:|---|
| Full screening call against ~19,568 OFAC + 50 synthetic entities (real DB) | **31.77 ms** | Candidate lookup + alias fetch + scoring + audit write — three DB round trips |
| Pure in-memory matching engine (one name vs. one candidate, no I/O) | **2.582 μs** | Normalize + transliterate + align + score, zero database |

The ~12,300x gap means the matching engine itself is not the bottleneck at
this scale — see [Known limitations](#7-known-limitations-and-suggested-next-steps)
below.

## 4. .NET SDK version

**.NET SDK 10.0.404**, targeting **`net10.0`** across every project in the
solution — consistent since Phase 1 and reconfirmed this phase (see
`docs/DECISIONS.md`'s "Target framework: net10.0" entry).

## 5. OFAC list source and the synthetic list tests depend on

`SanctionScreen.Infrastructure.Import.OfacSdnListSource` downloads OFAC's
flat, header-less CSV export:

- Primary records: `https://sanctionslistservice.ofac.treas.gov/api/download/sdn.csv`
- Aliases: the matching `alt.csv` from the same service, joined back by `ent_num`

Both URLs are configurable via `OfacImportOptions`, never hardcoded into a
connection string or used outside configuration. See `docs/DECISIONS.md`'s
"Phase 3: OFAC SDN list — format, URL, and what was actually verified" entry
for the full column layout, the real numbers from an actual live download
(19,568 entities, 20,216 aliases), and why the flat CSV was chosen over OFAC's
richer "Enhanced XML" export.

**The committed, automated test suite never touches the live OFAC feed.** It
depends entirely on `data/sample/synthetic-list.csv` — 50 fictional entities
(35 persons, 10 companies, 3 vessels, 2 aircraft) purpose-built to exercise
every transliteration/scoring rule this project implements. This is
deliberate: it means `dotnet test` works with zero internet access and
without an ~18-second, 19,500-row download on every run. Importing the real
OFAC list is still fully supported and was manually verified working during
Phase 3/4/5 (see `docs/PLAN.md`), and can be triggered any time via
`POST /api/v1/lists/refresh?source=ofac`.

## 6. NuGet packages

Full table with versions and one-line justifications for each:
[`docs/PACKAGES.md`](PACKAGES.md). No package was added or changed in Phase 7.
Summary by project:

- **`SanctionScreen.Matching`** — zero packages (hard requirement; the
  hand-written matching engine is the project's entire value proposition).
- **`SanctionScreen.Application`** — zero packages (hand-rolled CQRS
  dispatcher against the base-class-library `IServiceProvider` only).
- **`SanctionScreen.Infrastructure`** — `Dapper` (maps hand-written T-SQL
  results to objects, no EF Core), `Microsoft.Data.SqlClient` (the SQL Server
  driver), `CsvHelper` (RFC4180-correct CSV parsing for both the synthetic
  and OFAC sources).
- **`SanctionScreen.Api`** — `Swashbuckle.AspNetCore` (Swagger UI +
  OpenAPI generation).
- **Test projects** — `xunit` + `xunit.runner.visualstudio` +
  `Microsoft.NET.Test.Sdk` + `coverlet.collector` (standard xUnit stack),
  `Testcontainers.MsSql` (disposable, real SQL Server containers for
  integration tests), `Microsoft.AspNetCore.Mvc.Testing` (`WebApplicationFactory`
  for the API integration suite), `Microsoft.Extensions.DependencyInjection`
  (test-only, so the hand-rolled dispatcher is proven against a real DI
  container).
- **`SanctionScreen.Benchmarks`** — `BenchmarkDotNet` (statistically sound
  micro-benchmarking).

## 7. Known limitations and suggested next steps

Honest, pulled directly from the project's own decision log and README —
nothing new invented for this report:

- **Only the OFAC SDN list is implemented.** UN and EU consolidated sanctions
  lists are a natural next step; the importer architecture (one
  `IListSource` per feed, merged through the same staging-table pipeline) was
  built to make adding one straightforward.
- **One `SqlConnection` per repository call, per screening request.** A
  single screening call opens three separate connections (candidate lookup,
  candidate detail, audit write) instead of sharing one connection or
  transaction across the call. The benchmark numbers above show this —
  not the matching algorithm — is where real optimization effort should go
  first (sharing one connection/transaction across a screening call).
- **OFAC's flat CSV format doesn't carry nationality for most entities.**
  The SDN flat-file export has no structured nationality field;
  `OfacSdnListSource` only recovers a best-effort date of birth and place of
  birth for `Person` records via a regex over the free-text remarks column.
  Nationality is left blank for every OFAC-sourced record — a known, accepted
  accuracy trade-off of the public flat-file format, not an importer bug.
- **The candidate pool's per-phonetic-key cap is a mitigation, not a cure.**
  Migration 005 caps candidates per requested phonetic key (default 200),
  which closed the specific starvation bug found in Phase 4/5 testing. A
  single phonetic key with more genuine matches than that cap allows still
  drops the excess, ordered by entity id — an accepted, documented limit, not
  every theoretical case of starvation.
- **The static-weight scoring model is a placeholder for real corpus
  frequency.** Common-given-name weighting is a small, hand-picked hard-coded
  list rather than word frequencies computed from the imported list itself.

## 8. Recording `docs/demo.gif`

Not recorded automatically — the developer should capture this by hand, since
it benefits from a human choosing good pacing. Suggested sequence, using the
Docker quick start above:

1. Start the stack (`docker compose up --build`) and seed the synthetic list
   via the refresh endpoint (see [How to run it](#2-how-to-run-it)).
2. Open `http://localhost:8080/` in a browser and start screen recording.
3. Click the **"Mohamad Al Rashidi"** example chip (pre-filled, Latin
   transliteration) and press **Screen** — show the result row appear with
   its score bar, then click to expand the per-token explanation.
4. Clear the field and click the **"عبدالرحمن القحطاني"** example chip
   (Arabic script, RTL input) and press **Screen** again — show a second
   real match with its own explanation, to demonstrate both scripts working.
5. Optionally, drag the match-threshold slider up past the current score to
   show a result drop out of the match list, then back down — this
   demonstrates the threshold is live, not cosmetic.
6. Stop the recording and save/convert it as `docs/demo.gif` at the repo
   root's `docs/` folder.

Keep it short (15-30 seconds) — the point is showing one Latin and one
Arabic match actually resolve against the real API, not a full feature tour.
