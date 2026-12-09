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

## Phase 2: hybrid transliteration (curated lexicon + generic letter fallback)

**Decision:** `ArabicTransliterator` looks a normalized Arabic word up in a
curated dictionary of common given names, family names, and "abd-" compounds
first (`TransliterationTable.CommonWords`), and only falls back to a generic
letter-by-letter substitution table for words it doesn't recognize.

**Reasoning:** real Arabic-to-Latin name transliteration is driven by
convention and dialect, not a fixed algorithm — the same unwritten short
vowel can become "a", "e", or nothing at all depending on the name and the
country. A purely algorithmic transliterator cannot reconstruct unwritten
short vowels at all, so it would never produce "Muhammad" vs "Mohammed" vs
"Mohamed" from the bare consonant skeleton of محمد. Real organizations that
screen names (OFAC's own SDN list included) solve exactly this problem by
maintaining curated "also known as" alias lists. The generic letter-fallback
still exists so an uncurated name produces a reasonable transliteration
rather than nothing, but its accuracy is necessarily lower — this is a known,
documented limitation, not an oversight.

## Phase 2: domain-tuned Jaro-Winkler with vowel-confusability pairs

**Decision:** the hand-written `JaroWinkler.Similarity` treats a small, fixed
set of character pairs — a↔e, e↔i, o↔u — as equal when matching characters,
in addition to true equality. The pairs are applied directly between the two
specific strings being compared, not as transitive equivalence classes (so a
direct 'a' vs 'i' mismatch is never silently treated as a match just because
both separately pair with 'e').

**Reasoning:** Arabic short vowels (fatha, damma, kasra) have no single fixed
Latin spelling, so the same name routinely differs only in a vowel between
sources ("Mohamed" vs "Muhammad" once doubled letters collapse, "Khaled" vs
"Khalid", "Hussein" vs "Husain" vs "Hossein"). A plain character-equality
Jaro-Winkler scores these pairs only "fairly similar" (observed ~0.75-0.83 in
manual calculation before this change), which is below the 0.85 default match
threshold for some of the mandatory single-token test cases. Since this
project's whole premise is that Arabic transliteration variation should be
recognized as the same name, and the brief explicitly asks for a *hand-written*
Jaro-Winkler (not a library), tuning the character-equality test for this
domain is squarely in scope rather than a workaround. The trade-off is a
slightly higher false-positive risk for names that happen to differ only in
one of these vowels for an unrelated reason — accepted as reasonable given the
project's purpose, and confirmed in `JaroWinklerTests.DoesNotTransitivelyEquateUnrelatedVowels`
that the fuzziness does not chain through a third vowel.

## Phase 2: "abd" + definite-article glue canonicalization

**Decision:** `LatinNormalizer` reduces every spelling of an "Abd-" compound
(Abdulrahman, Abd al-Rahman, Abdel Rahman, Abdurrahman, Abd Rahman) to one
canonical token ("abd" + root, e.g. "abdrahman") by stripping a recognized
glue infix ("ul", "el", "al", "u", "i") between "abd" and the root, whether
that glue is its own word, attached to "abd", or attached to the root. The
same canonicalization runs on definite-article surnames (Al-Qahtani /
Alqahtani / El Qahtani → "alqahtani").

**Reasoning:** this is the single biggest source of spelling variation in
Gulf and Levantine Arabic names, and the brief calls it out explicitly. A
naive implementation that only recognized "abd" as its own separate token
missed the extremely common "Abdel Rahman" / "Abdul Aziz" style of writing,
where the glue is attached to "abd" and the root is the next word — this was
caught by the mandatory test suite (`AbdCompoundVariants_Match` initially
failed on exactly this spelling) and fixed by also recognizing a token that
is "abd" plus nothing but a glue infix as a signal to merge with the
following word.

## Phase 2: asymmetric unmatched-token penalty

**Decision:** `Scorer` penalizes a token present in the input but matched to
nothing at full weight (effectively zero credit), but a token present only
on the candidate side (e.g. a middle name the input didn't provide) at a
much smaller flat penalty (15% of that token's weight), and normalizes the
whole score against the input name's total token weight only.

**Reasoning:** these are not symmetric risks in a screening context. An
input name containing a word absent from the candidate record is the more
suspicious direction — it suggests the input may simply be a different
person. A candidate record having extra detail (a middle name, a longer
official name) the input omitted is common and expected; real input from a
user very often is just "first name, last name" even when the watchlist
entry has a full name. See the mandatory "missing middle name" test:
"Mohammed Al-Qahtani" still matches "Mohammed Saeed Al-Qahtani" but scores
lower than a full match.

## Phase 2: static common-given-name weighting (placeholder for Phase 3)

**Decision:** `ScoringOptions.CommonGivenNames` is a small, hand-picked,
hard-coded set of common Arabic given names (already in their normalized
form) that get a lower scoring weight than any other token, which defaults
to the "surname" weight.

**Reasoning:** the brief explicitly says real corpus-derived word frequency
isn't available until the synthetic/OFAC list is imported in Phase 3, and
that a reasonable static default is acceptable for now as long as it's
documented as a placeholder — this is that placeholder. It will be replaced
with real frequency weighting computed from the imported list once Phase 3
starts.

## Phase 2: greedy best-first token alignment, not optimal bipartite matching

**Decision:** `TokenAligner` scores every possible (input token, candidate
token) pair and greedily accepts matches from highest similarity to lowest,
skipping any token already claimed by a higher-scoring pair, rather than
computing a globally optimal assignment (e.g. the Hungarian algorithm).

**Reasoning:** real person and company names have very few tokens (2-5), so
a greedy approach and an optimal one will essentially always agree, and the
greedy version is far simpler to hand-write, explain, and test. This is a
deliberate scope decision, not an oversight — documented in case Phase 5's
performance benchmarking or an unusual future test case ever reveals a
pathological ordering it handles poorly.

## Phase 2: phonetic key keeps the first letter literal (classic Soundex limitation)

**Decision:** `PhoneticKeyGenerator` keeps a word's first letter exactly as
written rather than mapping it into the same consonant-merge classes used
for the rest of the word, so e.g. "Qasim" and "Kasim" do not share a
phonetic key even though 'q' and 'k' are a documented merge group.

**Reasoning:** this matches classic Soundex convention (which keeps the
first letter of a name as its literal bucket anchor) and is a known,
accepted limitation of Soundex-family algorithms in general — real systems
work around it by treating the phonetic key purely as a candidate-pool
prefilter, never as the final decision, which is exactly the role this key
plays here (see `Scorer`, which never reads it). Documented and covered by
`PhoneticKeyGeneratorTests.FirstLetterIsKeptLiterally_ClassicSoundexLimitation`
rather than silently accepted.

## Phase 3: Docker/SQL Server became available — resuming from the pause

**Decision:** Docker Desktop is now installed and working on this machine
(`docker ps` succeeds), so Phase 3 resumes exactly where the Phase 2 pause
left off, using the `docker-compose.yml` SQL Server 2022 service already
committed in Phase 1.

**Reasoning:** this removes the blocker recorded in the "Phases 3–5 paused"
decision above; no architectural choice changes, this entry just closes that
open question.

## Phase 3: migration runner — hand-rolled, not DbUp

**Decision:** migrations are applied by a small hand-rolled
`SanctionScreen.Infrastructure.Migrations.MigrationRunner` rather than the
DbUp package the Phase 1 plan flagged as the leading candidate.

**Reasoning:** once an actual migration file existed
(`003_create_types_and_procedures.sql`, which needs `CREATE TYPE` and
`CREATE PROCEDURE` in separate batches), the one genuinely hard part of
"just run my .sql files in order" turned out to be splitting a file on
`GO` separators — `GO` is a `sqlcmd`/SSMS client convention, not real T-SQL,
so a single `SqlCommand.ExecuteNonQuery()` call can't run a multi-batch file
as-is. That splitter is about 15 lines (a regex on `^\s*GO\s*$` lines). Once
that's written, the rest of "DbUp" is: a tracking table
(`dbo.SchemaMigrations`), reading `*.sql` files in filename order, and
wrapping each file in a transaction — all of which is simpler to hand-write
and fully own than to learn and configure a third-party package for. This
keeps the dependency count down (the stated package policy) without giving
up anything DbUp would have provided for this project's needs.

**Scope note:** the runner lives in and is wired into
`SanctionScreen.Infrastructure` now, and is exercised by the integration test
and manual verification in this phase. Having `SanctionScreen.Api`'s
`Program.cs` call it automatically at API startup is deferred to Phase 4 —
Phase 3's brief explicitly excludes touching the API project beyond what's
listed, and "wire this into `SanctionScreen.Infrastructure`" is satisfied by
the runner existing and working inside that project.

## Phase 3: atomic import — staging tables plus one transaction that spans a stored procedure and a C# bulk copy

**Decision:** `ListImporter.ImportAsync` (1) bulk-loads a parsed list into
`StagingSanctionedEntity`/`StagingEntityAlias`/`StagingEntityAttribute`
(truncated and reloaded on every run, not scoped for concurrent imports —
a single-writer assumption accepted for a portfolio project), then (2) opens
one `SqlTransaction` under which it calls `usp_MergeStagedImport` (a
full delete-and-reinsert of that source list's rows in
`SanctionedEntity`/`EntityAlias`/`EntityAttribute`, using OFAC's own
"publish a complete snapshot every time" model rather than a row-level
upsert), reads back the proc's result set of every `(EntityId, NameText)`
pair that needs tokenizing, builds `NameToken` rows in C# using
`SanctionScreen.Matching`'s `NormalizedNameBuilder`/`PhoneticKeyGenerator`,
bulk-inserts those into the same transaction, finalizes the
`ListImportRun` row, and commits.

**Reasoning:** tokenizing a name needs the matching engine, which is .NET
code, not T-SQL — so the merge genuinely cannot be one single stored
procedure call. Spanning the transaction across a stored procedure call and
a subsequent `SqlBulkCopy`, both against the same `SqlTransaction` object, is
ordinary ADO.NET and keeps the "API never sees a half-imported list"
guarantee: entities, aliases, attributes, and their name tokens all commit
or roll back together. Staging itself is deliberately *not* part of that
transaction — it's a working area the API never reads, so there's nothing to
protect there; only the final move into the live tables needs atomicity, and
that's exactly the boundary the brief described.

## Phase 3: NameToken's domain class is named NameTokenRecord, not NameToken

**Decision:** the table is `NameToken` (per the brief), but its Domain POCO
is `SanctionScreen.Domain.Entities.NameTokenRecord`.

**Reasoning:** `SanctionScreen.Matching` already defines a type called
`NameToken` (one position in a normalized name, with its candidate
spellings). `SanctionScreen.Infrastructure` uses both types in the same
methods when building rows for the database table (a `Matching.NameToken`
in, a `Domain.NameTokenRecord` row out), and the two namespaces being
otherwise unrelated made constant qualification (`Matching.NameToken` vs
`Entities.NameToken`) more confusing than just giving the Domain type its
own distinct name. The SQL table name is unaffected.

## Phase 3: NameToken→EntityAlias foreign key does not cascade

**Decision:** `NameToken.EntityId` cascades on delete (deleting a
`SanctionedEntity` deletes its tokens); `NameToken.SourceAliasId` does not
(`ON DELETE NO ACTION`).

**Reasoning:** SQL Server rejects a schema where a table has two cascading
paths back to the same ancestor ("may cause cycles or multiple cascade
paths") — `NameToken` already reaches `SanctionedEntity` directly via
`EntityId`, and also indirectly via `EntityAlias.EntityId`, so a cascading
`SourceAliasId` FK is simply not legal here. This project's own import path
never deletes an individual alias without deleting its whole parent entity
(the merge procedure replaces a source list's entities wholesale), so the
theoretical dangling-`SourceAliasId` case this could otherwise cause never
actually arises in practice.

## Phase 3: candidate lookup returns one row per entity, not per matching token

**Decision:** `usp_GetCandidatesByPhoneticKeys` returns one row per distinct
`SanctionedEntity` that has at least one `NameToken` matching any of the
supplied phonetic keys (core entity fields only), rather than one row per
matching token or a row that also embeds every alias spelling.

**Reasoning:** the phonetic key's documented role (see the Phase 2 decision
on it) is only ever to shrink the candidate pool before the expensive
Jaro-Winkler scoring runs — so the proc's job is "which entities are worth
scoring," not "here is everything you'd need to score them." A caller that
also wants the full alias list for a candidate (which the Phase 4
application layer scoring pipeline will) can query `EntityAlias` by
`EntityId` directly; keeping this proc narrow keeps it fast and keeps the
database layer from needing to know anything about how scoring consumes its
output.

## Phase 3: OFAC SDN list — format, URL, and what was actually verified

**Decision:** `OfacSdnListSource` downloads and parses OFAC's flat,
header-less CSV export:
`https://sanctionslistservice.ofac.treas.gov/api/download/sdn.csv` (primary
records) and the matching `alt.csv` (aliases, joined back by `ent_num`),
both configurable via `OfacImportOptions` (never hardcoded as a connection
string or used without going through configuration). A `User-Agent` header
is required by the Sanctions List Service — the default
`HttpClient`/no-header request is refused.

**Column layout actually observed from a live download during this phase**
(no public schema doc was found for this exact flat-CSV flavor, so this was
verified by downloading and inspecting the real file rather than assumed):
`sdn.csv` is 12 comma-separated, double-quoted columns with **no header
row** — `ent_num, SDN_Name, SDN_Type, Program, Title, Call_Sign, Vess_type,
Tonnage, GRT, Vess_flag, Vess_owner, Remarks` — where an absent value is
literally the string `-0-` rather than an empty field. `alt.csv` is 5
columns: `ent_num, alt_num, alt_type, alt_name, alt_remarks`. `SDN_Type` is
`individual` for people, `vessel`/`aircraft` for those, and blank (`-0-`)
for the great majority of non-individual records, which this importer maps
to `Company` — OFAC's flat CSV does not distinguish "a company" from "some
other non-individual entity type" any more precisely than that.

**Why this format over the alternatives OFAC also publishes:** the same
service also serves an "Enhanced XML" export
(`sdn_advanced.xml`-style, under `/api/PublicationPreview/exports/`) with
richer structured fields (including, per its schema, dedicated DOB/place-of-
birth/nationality features) — but parsing that would be substantially more
code for a benefit this phase doesn't strictly need (`EntityAttribute`'s
brief says every field is optional), and the flat CSV is lighter, well
within what this phase's scope calls for, and is still the plainly
documented, officially supported distribution format for exactly "primary
names and aliases," which is what the brief asked this importer to read.
Because the flat CSV has no structured DOB/nationality/place-of-birth
fields at all, `OfacSdnListSource` extracts a best-effort date of birth and
place of birth for `Person` records with a regex over the free-text
`Remarks` column (`"DOB 10 Dec 1948"`, `"POB Egypt"` — patterns actually
observed in the live file); nationality is left `null` for every OFAC-
sourced record, since it isn't present in any reliably parseable form in
this format. This is a deliberate, documented accuracy trade-off, not an
oversight — `EntityAttribute`'s brief explicitly allows every field to be
optional.

**What was and wasn't tested against the live feed:** this environment
*does* have working internet access, and `OfacSdnListSource`/`ListImporter`
were actually run by hand, end to end, against the real live feed during
development (not just inspected): 19,568 entities and 20,216 aliases
downloaded and parsed, then imported into a real running SQL Server
container as source list `OFAC-SDN` — landing all 19,568 rows in
`SanctionedEntity`, generating 142,735 `NameToken` rows, and (significant
for the atomic per-source-list merge design above) leaving the 50
`SYNTHETIC` rows already in the same database completely untouched, proving
`usp_MergeStagedImport`'s `WHERE SourceList = @SourceList` scoping actually
isolates the two source lists from each other. Of the live entities, 10,117
mapped to `Company`, 7,547 to `Person`, 1,562 to `Vessel`, and 342 to
`Aircraft`; 8,874 had at least one alias; 7,218 individual records yielded
a best-effort DOB/POB from the `Remarks` regex. What was **not** done is
wire this into an *automated* test — the committed test suite deliberately
only exercises `OfacSdnListSource`'s parsing/mapping logic against small
saved local fixtures (and `ListImporter`/the schema end-to-end against the
synthetic list via Testcontainers), so CI and any future developer's offline
machine can run the full suite with zero internet access and without an
~18-second, 19.5k-row download/import on every test run, per the brief's
explicit requirement that the synthetic list is what tests depend on. To
repeat the real import by hand, see the command in `docs/PLAN.md`'s Phase 3
entry.

## Phase 3: synthetic sample list format

**Decision:** `data/sample/synthetic-list.csv` is a flat, header-led CSV with
one row per entity: `SourceId,EntityType,PrimaryName,Aliases,AliasTypes,
Programs,Remarks,ListedDate,UpdatedDate,DateOfBirth,Nationality,
PlaceOfBirth`, where `Aliases`/`AliasTypes` are semicolon-separated lists
(aligned by position; `AliasTypes` defaults every entry to `"aka"` when
blank).

**Reasoning:** this is this project's own format, not an imitation of
OFAC's three-file layout — there's no reason to recreate OFAC's awkward
`ent_num`-join-across-three-files shape for data this project owns outright,
and a single flat file with one row per entity (aliases inlined) is much
easier to read, review, and hand-edit. 50 entirely fictional records: 35
persons (most with 2-3 alternate Latin transliterations of an Arabic name,
directly exercising the abd-compound/vowel-confusability/definite-article
rules documented in the Phase 2 decisions above; a mix of Western and one
Italian-transliteration name for contrast), 10 companies, 3 vessels, and 2
aircraft — deliberately spanning every `EntityKind` value. About a third of
the person records also carry a date of birth/nationality/place of birth, and
the rest deliberately omit them, to exercise `EntityAttribute`'s "all
optional" requirement both ways.

## Phase 3: new test project — SanctionScreen.Infrastructure.Tests

**Decision:** the Testcontainers-backed import integration test lives in a
new `tests/SanctionScreen.Infrastructure.Tests` project, not in the existing
`tests/SanctionScreen.Api.IntegrationTests`.

**Reasoning:** `SanctionScreen.Api.IntegrationTests` currently references
only `SanctionScreen.Api`, and this phase's brief is explicit that the API
project itself is out of scope beyond what's listed — pulling database-
container test infrastructure into a test project whose whole purpose is
API-level testing (full HTTP pipeline, `WebApplicationFactory`, the kind of
thing Phase 4/5 will add) would blur that boundary for no benefit. A
dedicated project that references only `SanctionScreen.Infrastructure`
(and transitively `Domain`/`Matching`) keeps each test project's dependency
graph honest about what it actually tests.

## Phase 3: Testcontainers test also exercised against the docker-compose container

**Decision:** besides the Testcontainers-based automated test (which starts
its own disposable SQL Server container), the migrations/import were also
run and manually verified against the long-lived SQL Server container
started via `docker compose up -d sql-server` from the repo's own
`docker-compose.yml` — the same container the eventual Phase 4 API will
point at.

**Reasoning:** the brief asks for both: an automated test that proves the
import works, and hands-on verification against "the actual running SQL
Server container." Testcontainers satisfies the former reliably and
repeatably (fresh database every run, no state leakage between test runs);
the docker-compose container is the one worth checking by hand because it's
the one the rest of this project's stack (and a human reviewer) will
actually interact with. No fallback was needed — Testcontainers worked
against this machine's Docker Desktop without issue, so there was no
Docker-in-this-environment problem to work around.

## Phase 5: candidate-pool-starvation fix — per-key cap via migration 005, not an edit to 003

**Decision:** `usp_GetCandidatesByPhoneticKeys` (migration
`005_fix_candidate_lookup_per_key_cap.sql`) now caps its result set PER
requested phonetic key, using `ROW_NUMBER() OVER (PARTITION BY nt.PhoneticKey
ORDER BY EntityId) <= @MaxResultsPerKey`, rather than the old single global
`TOP (@MaxResults) ... ORDER BY e.Id` across every requested key's matches
combined. The parameter is renamed `@MaxResults` -> `@MaxResultsPerKey` to
make the new semantics explicit at the call site; `CandidateLookupRepository`
still exposes a public `maxResults` parameter (unchanged call sites in
`SanctionScreen.Application`/its tests), just passed through to the renamed
stored-procedure parameter. This is a brand-new migration file, not an edit
to `003_create_types_and_procedures.sql`, because `MigrationRunner` tracks
applied migrations by filename in `dbo.SchemaMigrations` and 003 has already
run against every database this project has touched, including the
long-lived `docker-compose` container holding the full OFAC-SDN import —
editing 003 in place would never re-run there.

**Reasoning:** this closes the "known limitation" flagged at the end of
Phase 4's decision log. The real incident: screening "Mohamad Alrashidi"
generates two phonetic keys (one matching 200+ low-Id OFAC entries, one
matching essentially only the target synthetic entity); the old global cap
let the first key's noise consume the entire budget before the second key's
lone genuine match was ever considered, even though the target entity itself
carried both keys. Capping per key instead means a candidate reachable only
through a rare key always gets that key's own, independent budget, regardless
of how swamped an unrelated popular key is — exactly the property the real
screening pipeline needs, since it requests every one of a name's tokens'
keys in one call. This is a documented, accepted partial fix, not a claim
that candidate starvation is now impossible: a single key with more genuine
matches than `@MaxResultsPerKey` allows still drops the excess (ordered by
`EntityId`, so still favors earlier-imported entities) — proved directly in
`SanctionScreen.Infrastructure.Tests`' new
`GetCandidatesByPhoneticKeys_PerKeyCapGivesARareKeyItsOwnBudgetEvenWhenAPopularKeyIsSwamped`,
which asserts both halves: a single swamped key still starves (sanity check
on the test's own setup) and the same target surfaces once its second, rare
key is requested alongside it.

## Phase 5: demo page API key — a Development-only same-origin config endpoint, with a manual-override fallback

**Decision:** `src/SanctionScreen.Api/wwwroot/` is a plain HTML/CSS/JS demo
page (no framework, no build step) served by ASP.NET Core's own static-file
middleware (`UseDefaultFiles` + `UseStaticFiles`, both already part of the
`Microsoft.NET.Sdk.Web` shared framework — no new package). It calls
`POST /api/v1/screening/name` directly. To supply the required `X-Api-Key`
header without hardcoding a real key into a committed file, the page first
calls a new `GET /demo/config` endpoint — mapped directly in `Program.cs`,
deliberately outside `/api/v1` so `ApiKeyAuthMiddleware` never touches it, and
deliberately gated behind `app.Environment.IsDevelopment()` so it can never
exist in a production-configured deployment — which hands back the server's
own configured `ApiKeys:ApiKey` value. If that call fails (any environment
other than Development), a "Use a different API key…" link on the page
reveals a plain text box so a key can be pasted in by hand instead.

**Reasoning:** the brief explicitly frames this as "a simple client-side
config or a same-origin dev convenience... document whatever approach you
pick... this is a demo page, not a security boundary," and explicitly rules
out needing a real security model here. A same-origin, dev-only endpoint
means the page works with zero manual setup for anyone running the API
locally via `dotnet run` (the normal local workflow, which defaults to
Development) — no config file to hand-edit, no key to copy out of
user-secrets by hand. Gating it to Development specifically (rather than
"just don't deploy this publicly") keeps the trade-off honest and bounded:
the endpoint structurally cannot leak a key in any environment configured as
Production, which is the one property worth actually enforcing in code
rather than only in a comment. The manual-override box is a cheap fallback
for the one real gap this leaves — anyone who points the page at a
non-Development deployment still needs a way in.

## Phase 5: API integration tests — WebApplicationFactory + Testcontainers, one shared collection fixture

**Decision:** `SanctionScreen.Api.IntegrationTests` uses
`Microsoft.AspNetCore.Mvc.Testing`'s `WebApplicationFactory<Program>` to boot
the real API (real routing, real `ApiKeyAuthMiddleware`, real rate limiter,
real controllers/dispatcher/handlers/Dapper repositories, real matching
engine) against its own disposable SQL Server container — the same
`Testcontainers.MsSql` package and pattern
`SanctionScreen.Infrastructure.Tests.ImportTestFixture` already established,
reused rather than reinvented. `ApiTestFixture` starts the container, applies
every migration, imports the synthetic list, then creates the factory with
`ConfigureAppConfiguration` overriding `ConnectionStrings:SanctionScreen` and
both `ApiKeys:*` values to point at that isolated database and test-only
keys — never the real local `docker-compose` database or this machine's own
user-secrets. One `ApiTestFixture` instance is shared by every test class in
the assembly via `ICollectionFixture`/`[Collection("Api collection")]`
(rather than one per test class via `IClassFixture`, which would start a
separate container per class) — xUnit runs test classes within one
collection sequentially against each other, which is exactly what sharing
one mutable fixture like a single running API instance needs. `Program.cs`
gained a trailing `public partial class Program { }` purely so
`WebApplicationFactory<Program>` can reference the type from a different
assembly — the compiler-synthesized class from top-level statements is
`internal` otherwise.

Exposing `Program.cs`'s entry point this way also meant deciding what
"the API's own configured API key" (needed by the new demo page) should mean
in an integration-test context: it doesn't, by design — these tests never
touch the Development-only `/demo/config` endpoint at all, supplying their
own fixed test keys directly as headers instead, which is simpler and keeps
the two concerns (the demo page's convenience endpoint, the test suite's
auth) unrelated to each other.

**Reasoning:** the brief asks for genuine isolation from the long-lived
manual-testing `docker compose` container's data — reusing Phase 3's
Testcontainers approach rather than, say, pointing the test suite at a
pre-shared test database is what actually delivers that, the same way it
already did for `SanctionScreen.Infrastructure.Tests`. Routing requests
through the real HTTP pipeline (rather than calling handlers directly, which
`SanctionScreen.Application.Tests` already does with fake repositories) is
the entire point of an *API* integration suite: it is the only place
`ApiKeyAuthMiddleware`, ASP.NET Core's automatic model-state validation
(discovered to matter directly — see the next entry), and the real
Dapper/stored-procedure path are all exercised together. Tests look up
entity ids dynamically via a screening call rather than hardcoding identity
values, since a fresh container means fresh auto-generated ids every run.

## Phase 5: two distinct 400 shapes for "no name" — an empty string trips ASP.NET Core's own model validation, not the Application layer's

**Decision:** no code change; documented after being caught empirically by
this phase's own integration test. `ScreenNameRequest.Name` carries
`[Required]`, and `RequiredAttribute` treats a blank or whitespace-only
string as missing (it trims before checking length) — so an empty-string
`name` in the request body is rejected by `[ApiController]`'s automatic
model-state validation (producing an `errors: { "Name": [...] }` shape,
PascalCase, model-binding's own message) before the request ever reaches
`NameScreeningEngine.ValidateName` (which would have produced lowercase
`"name"`, the Application layer's own message). Both are valid 400
`application/problem+json` responses; `AuthAndValidationTests` asserts on the
shape actually observed (case-insensitive key match on `"name"`) rather than
assuming which validation path fires.

**Reasoning:** this is the same "two paths, two shapes" trade-off Phase 4's
decision log already called out and explicitly judged not worth unifying
further — this entry just records the specific, previously-unverified detail
of which path an empty string actually takes (discovered only because this
phase's integration test calls the real HTTP endpoint, rather than the
Application-layer unit tests, which call `NameScreeningEngine` directly and
so never exercise model binding's own `[Required]` check at all).

## Phase 5: benchmarks — real NameScreeningEngine against the live docker-compose database, not a simplified stand-in

**Decision:** `SanctionScreen.Benchmarks` (previously an empty stub) adds two
`[Benchmark]` classes: `MatchingEngineBenchmarks` calls
`NameMatchEngine.Match` directly (pure in-memory, no I/O at all — the Phase 2
engine in isolation) and `ScreeningBenchmarks` constructs the real
`NameScreeningEngine` with the real `CandidateLookupRepository`/
`CandidateDetailRepository`/`ScreeningAuditRepository` Infrastructure classes,
pointed at a connection string that defaults to `docker-compose.yml`'s own
already-committed local-dev credentials (overridable via the
`SANCTIONSCREEN_BENCHMARK_CONNECTION` environment variable), and calls
`ScreenAsync` exactly as `ScreeningController` does. The project gained
`ProjectReference`s to `SanctionScreen.Application` and
`SanctionScreen.Infrastructure` for this. Results are written by hand into
`docs/benchmark-results.md` from one real `dotnet run -c Release` run on this
machine (BenchmarkDotNet's own raw per-iteration artifacts stay gitignored
under `BenchmarkDotNet.Artifacts/`, already covered by the existing
`.gitignore` entry).

**Reasoning:** the brief asks for "a single name screening against the full
candidate pool at realistic scale" using the already-imported ~19,568-entity
OFAC dataset, specifically so the number reflects real production code, not
a simplified approximation — constructing the actual `NameScreeningEngine`
with the actual Dapper repositories against the actual long-lived database
is the only way to honestly claim that. Reusing `docker-compose.yml`'s
already-public, documented, throwaway dev password (the same one
`docs/PLAN.md`'s own manual-run instructions already show in plain text) is
not a new secret — hardcoding a *default* for a *benchmark* convenience is
materially different from configuring it for a deployed API, and the
environment-variable override keeps a path open for anyone whose local setup
differs. Keeping `MatchingEngineBenchmarks` in a separate class with zero
I/O is what makes it possible to tell network/database time apart from pure
matching-engine CPU time in the results — see `docs/benchmark-results.md`
for that comparison and what it means for where a real optimization effort
would need to focus.

## Phase 7: Dockerfile COPY fixed to reference SanctionScreen.slnx, not a nonexistent .sln

**Decision:** `src/SanctionScreen.Api/Dockerfile`'s build stage now does
`COPY SanctionScreen.slnx ./` instead of `COPY SanctionScreen.sln ./`.

**Reasoning:** the repository has only ever had `SanctionScreen.slnx` (the
newer, XML-free solution format) — no `.sln` file exists anywhere in this
project's history, so the old `COPY SanctionScreen.sln ./` line failed `docker
compose up --build` at that exact step on a clean clone (Docker's `COPY` fails
the build if the source path doesn't exist). This was flagged during Phase 6's
documentation review but left unfixed pending Phase 7, which is where it's
addressed. Note the copied solution file is not actually read by anything in
the Dockerfile (`dotnet restore`/`dotnet publish` both target the API
`.csproj` directly) — it's copied only so the build context matches what a
developer opening this repo would expect to see; copying the real `.slnx`
file keeps that expectation accurate instead of just deleting the line.

## Phase 7: default demo API keys committed directly in docker-compose.yml

**Decision:** `docker-compose.yml`'s `api` service now sets
`ApiKeys__ApiKey=demo-api-key-synthetic-data-only` and
`ApiKeys__AdminApiKey=demo-admin-key-synthetic-data-only` directly, rather
than leaving both unset (which Phase 4's "fail-closed" design turns into every
`/api/v1/*` request returning 500 "server misconfiguration").

**Reasoning:** this project is a public portfolio/demo repository with only
synthetic data behind it by default (the real OFAC-SDN list is an opt-in,
explicit `POST /api/v1/lists/refresh?source=ofac` call, never loaded
automatically) — there is no production deployment, customer data, or real
credential anywhere near these keys, so the usual "never commit a secret"
rule doesn't actually apply to them the way it would for, say, the OFAC feed
URL or a real connection-string password (both already handled correctly:
`ConnectionStrings__SanctionScreen`'s password is itself just a committed
local-sandbox-only SQL Server password, consistent with the project's
existing practice). Requiring a manual edit before the very first
`docker compose up --build` (as Phase 6's README instructed, and as
Phase 4's own decision log anticipated) directly contradicts this phase's
"zero manual steps" requirement and is also the kind of instruction most
likely to go stale or be skipped by someone just trying the project out.
Anyone taking this to production is expected to replace every value in
`docker-compose.yml` (the SQL password included) with real secrets delivered
through their own deployment's secret management — exactly as the comment at
the top of `docker-compose.yml` now says. `src/SanctionScreen.Api/appsettings.json`
is unchanged (still ships empty `ApiKeys` values with the existing comment) —
this decision only affects the Docker Compose path, which is the one that
previously had no working default at all. `README.md`'s Quick Start and all
of its `curl` examples now use these same default values so they can be
copy-pasted and actually work without edits.

## Phase 7: API container now carries its own migrations folder and synthetic list

**Decision:** `src/SanctionScreen.Api/Dockerfile`'s runtime stage now also
copies `database/` and `data/sample/` into the image (`/app/database`,
`/app/data/sample`), and `docker-compose.yml` sets
`Database__MigrationsDirectory=/app/database/migrations` and
`ListImport__SyntheticCsvPath=/app/data/sample/synthetic-list.csv` on the
`api` service explicitly, rather than leaving both unset.

**Reasoning:** found live, running the fresh-clone `docker compose up --build`
stack this phase built and watching the API container actually come up:
`RepoPaths.cs` resolves both paths as two directories above the API's content
root (`environment.ContentRootPath/../..`), which is correct for `dotnet run`
from `src/SanctionScreen.Api` locally but resolves to the container's
filesystem root when running as `dotnet SanctionScreen.Api.dll` from `/app` —
and neither `database/` nor `data/` was ever copied into the image at all, so
migrations would have failed (or the synthetic-list refresh endpoint would
have failed) the first time either ran inside a container, every time,
reliably. `RepoPaths.cs`'s own doc comment already named this exact
assumption as something "fully overridable via configuration... for any
deployment shape where that assumption doesn't hold (e.g. the Docker image,
which copies the repo into its own layout)" — that override was simply never
wired up in `docker-compose.yml`, which this phase now does. No C# code
changed; this is entirely a Docker/Compose-layer fix.

## Phase 7: added a .dockerignore

**Decision:** added `.dockerignore` at the repository root, excluding
`bin/`/`obj/`/`.vs/`/`.vscode/`/`BenchmarkDotNet.Artifacts/` everywhere, plus
`.git/`, `.github/`, `docs/`, and root-level `.md` files (none of which the
Dockerfile's `COPY` instructions ever reference).

**Reasoning:** found during this phase's fresh-clone verification: with no
`.dockerignore`, running `dotnet build`/`dotnet test` locally in the exact
same working copy before running `docker compose up --build` (an entirely
realistic sequence — a developer trying the project locally first, or a CI
job that does both) leaves a host-built `obj/` directory sitting in `src/`,
and the Dockerfile's `COPY src/ src/` step (which runs *after* its own
`dotnet restore` inside the container) then overwrites that fresh,
Linux-correct restore output with the host's Windows-built `obj/` files —
which embed a Windows-only NuGet fallback-folder path. The next step,
`dotnet publish --no-restore`, then fails inside the container with
`NuGet.Packaging.Core.PackagingException: Unable to find fallback package
folder 'C:\Program Files (x86)\Microsoft Visual Studio\Shared\NuGetPackages'`
— a confusing error with no obvious connection to its real cause unless you
already know to suspect a stray `obj/` directory. A `.dockerignore` excluding
`bin/`/`obj/` makes `docker compose up --build` robust regardless of what
else has already been built on the host, which is the property worth having
even though a truly fresh `git clone` (with nothing built in it yet) would
not itself have reproduced this exact failure.

## Phase 7: MigrationRunner now creates its own target database

**Decision:** `MigrationRunner.ApplyAsync` now connects to `master` first (same
server/credentials, different `Initial Catalog`) and runs
`IF DB_ID(N'<name>') IS NULL CREATE DATABASE [<name>];` for the connection
string's configured database, before doing anything else — a no-op when no
specific database is configured, or it's already `master`. A new test,
`MigrationRunnerTests.ApplyAsync_CreatesTheConfiguredDatabaseAndIsIdempotent`,
proves both that this creates the database and that a second run against the
same now-existing database is still a clean no-op (`SanctionScreen.Infrastructure.Tests`
is now 21 tests, bringing the solution total to 186).

**Reasoning:** found live, running the fresh-clone `docker compose up --build`
stack end to end this phase: the API container crashed on startup with
`SqlException: Cannot open database "SanctionScreen" ... Login failed for
user 'sa'`. A brand-new SQL Server container (such as the one `docker compose
up` itself just created) has no databases beyond the system ones — nothing
had ever created the `SanctionScreen` database itself, only its *schema*
(`MigrationRunner` always assumed the database already existed and only
handled the tables/procedures inside it). This had gone completely unnoticed
until now because every other path that exercises `MigrationRunner` in this
project's history was manual against a database a developer had already
created by hand ahead of time (see `docs/PLAN.md`'s Phase 3 manual-run
instructions, which literally say "create the `SanctionScreen` database if it
doesn't exist yet" as a separate, assumed step) — and every *automated* test
(`ImportTestFixture`) uses Testcontainers' own default connection string,
which names no database at all and so connects to `master` implicitly,
never exercising this code path either. `docker compose up --build` is the
first and only path in this project's history that hands `MigrationRunner` a
connection string naming a database on a server that has never had anything
run against it before — exactly the "zero manual steps" scenario Phase 7 is
meant to prove works, so this is squarely the kind of gap Phase 7 exists to
catch. Doing this inside `MigrationRunner` itself (rather than, say, a
separate bootstrap script) keeps the fix in the one place every caller
(the API at startup, `docs/PLAN.md`'s manual-run snippet, every test fixture)
already goes through.

## Package policy

**Decision:** every NuGet package added to any project must be logged in
`docs/PACKAGES.md` with its name, version, purpose, and why it was chosen over
alternatives, and the project should take as few packages as possible.

**Reasoning:** this is a direct requirement from the brief, aimed at keeping
the dependency footprint small, auditable, and defensible in a portfolio
project meant to demonstrate the author's own engineering judgment.

## Phase 4: hand-rolled CQRS dispatcher, zero packages in Application

**Decision:** `SanctionScreen.Application` defines its own minimal
`ICommand<TResult>`/`IQuery<TResult>`/`ICommandHandler`/`IQueryHandler`
markers plus a single `Dispatcher` that resolves the right handler type via
reflection (`ICommandHandler<,>.MakeGenericType(...)`) against a plain
`System.IServiceProvider` and invokes it with `MethodInfo.Invoke`. No
MediatR (ruled out in Phase 1's plan) and, just as deliberately, no
`Microsoft.Extensions.DependencyInjection.Abstractions` package either —
`Dispatcher` depends only on the base-class-library `IServiceProvider`
(`object? GetService(Type)`), not that package's `GetRequiredService`
extension method.

**Reasoning:** the whole point of ruling out MediatR was to keep this piece
of plumbing small and fully owned; reflection plus one interface marker per
request/response shape is the entire mechanism needed and is easy to read
top to bottom. Avoiding the DI abstractions package on top of that means
`SanctionScreen.Application` has exactly the same zero-NuGet-package profile
`SanctionScreen.Matching` has always had — every actual service registration
(handlers, repositories, options) happens in `SanctionScreen.Api`'s
composition root (`Composition/ServiceRegistration.cs`), which already has
the ASP.NET Core shared framework's DI container, so nothing is lost by
keeping Application itself dependency-free.

## Phase 4: Dispatcher must be registered Scoped, not Singleton

**Decision:** `IDispatcher`/`Dispatcher` is registered with
`services.AddScoped<IDispatcher, Dispatcher>()`, not `AddSingleton`.

**Reasoning:** found the hard way during this phase's manual end-to-end
verification — registering `Dispatcher` as a Singleton meant the
`IServiceProvider` ASP.NET Core injected into its constructor was the
container's *root* provider (captured once, at singleton-creation time), and
every repository/handler in this phase is registered Scoped (one Dapper
connection's worth of lifetime per HTTP request). Resolving a Scoped service
from the root provider is exactly the mistake ASP.NET Core's scope validator
exists to catch, and it failed loudly and immediately
(`InvalidOperationException: Cannot resolve scoped service ... from root
provider`) the first time any endpoint actually dispatched a query. Making
`Dispatcher` itself Scoped means it receives the current request's scoped
provider instead, which can resolve both Scoped and Singleton services
correctly.

## Phase 4: Application-level repository ports, adapted onto Phase 3's concrete repositories

**Decision:** `SanctionScreen.Application.Abstractions` defines its own
repository interfaces (`ICandidateLookupRepository`, `IScreeningAuditRepository`,
`ICandidateDetailRepository`, `IEntityRepository`, `IListStatusRepository`,
`IListImportService`) with their own plain-record DTOs
(`CandidateMatch`, `CandidateDetail`, `EntityDetail`, `ListStatusEntry`, ...),
separate from the Dapper-row types `SanctionScreen.Infrastructure.Repositories`
already defined in Phase 3 (`CandidateEntity`). `CandidateLookupRepository`
implements `ICandidateLookupRepository` via an **explicit** interface member
(mapping `CandidateEntity` rows to `CandidateMatch`) rather than changing its
existing public `GetCandidatesAsync` method, and `ScreeningAuditRepository`
implements `IScreeningAuditRepository` directly since its existing method
signature already matched exactly.

**Reasoning:** `SanctionScreen.Infrastructure`'s `.csproj` already referenced
`SanctionScreen.Application` from Phase 3 onward (so Infrastructure can
implement Application's ports), which means the dependency only goes one
way — Application cannot reference Infrastructure's `CandidateEntity` type
without a circular project reference, so Application needs its own DTO
shape. Doing the `CandidateLookupRepository` adaptation as an *explicit*
interface implementation, rather than changing its existing public method,
means `SanctionScreen.Infrastructure.Tests`' Phase 3 tests (which call
`GetCandidatesAsync` directly and assert on `CandidateEntity` fields) keep
working completely unmodified — only the migration-count assertion in
`ImportTestFixture` needed updating, to 4, since this phase adds a fourth
migration file.

## Phase 4: new migration 004 adds two stored procedures and one more table type, nothing structural

**Decision:** `database/migrations/004_create_phase4_procedures.sql` adds
`dbo.EntityIdList` (a second table-valued-parameter type, alongside Phase 3's
`dbo.PhoneticKeyList`) and three new procedures: `usp_GetCandidateDetails`
(aliases + attributes for a set of candidate entity ids, one round trip),
`usp_GetEntityDetail` (full detail for one entity, backing `GET
/entities/{id}`), and `usp_GetListStatus` (latest import run per source
list, backing `GET /lists/status`). No existing table or procedure from
001–003 is altered.

**Reasoning:** Phase 3's Infrastructure already covered candidate lookup and
audit writes; this phase's new routes (entity detail, list status) and the
screening pipeline's need for alias/attribute data per candidate (see the
next entry) are new query shapes that didn't exist before, and the brief is
explicit that any new query goes through Infrastructure as a T-SQL stored
procedure, never raw SQL in Application/Api. Keeping it to one additive
migration file (rather than editing 001–003) matches the numbered-migration
convention the project already uses, and the Testcontainers-based
`ImportTestFixture` now expects 4 applied migrations instead of 3 to match.

## Phase 4: screening scores the input against the primary name AND every alias, keeping the best

**Decision:** for each phonetic-key candidate, `NameScreeningEngine` calls
`NameMatchEngine.Match` once against the candidate's `PrimaryName` and once
more per alias (fetched in bulk via `usp_GetCandidateDetails`), and keeps
whichever comparison scored highest as that candidate's result — its
`MatchedName` in the API response is whichever spelling won, not always the
primary name.

**Reasoning:** Phase 3's own decision log flagged this directly: "A caller
that also wants the full alias list for a candidate (which the Phase 4
application layer scoring pipeline will) can query EntityAlias by EntityId
directly." A candidate entity's primary name is sometimes in a different
script or style than any of its aliases (the synthetic list's own SYN-001
has an Arabic-script primary name and four Latin alias spellings); scoring
only the primary name would under-report genuine matches whenever the best
transliteration happens to live on an alias row instead. Verified directly
in this phase's manual testing: `FakeCandidateDetailRepository`-backed unit
test `ScreenName_PrefersTheBestScoringAliasOverThePrimaryName`, and live
against the real database where SYN-003 (عبدالرحمن القحطاني) scores 1.0 by
matching its alias "Abdul Rahman Al-Qahtani"-style spellings, not its raw
Arabic primary name directly (though in that particular case the primary
name alone would also have scored well, since both normalize through the
same Arabic transliteration pipeline).

## Phase 4: admin list-refresh endpoint — source selection and default

**Decision:** `POST /api/v1/lists/refresh` takes an optional `source` query
parameter ("synthetic" or "ofac", case-insensitive), defaulting to
"synthetic" when omitted, and rejects anything else with a 400. It is
implemented by a new `SanctionScreen.Infrastructure.Import.ListImportService`
that wraps the Phase 3 `ListImporter` plus `SyntheticCsvListSource`/
`OfacSdnListSource`, behind a new `IListImportService` port in Application.

**Reasoning:** the brief doesn't specify which list "re-trigger the list
importer" means, and the two real options have very different operational
weight — the synthetic list is a 50-row local CSV with zero network
dependency (safe to re-run casually, including in this phase's own manual
verification), while the real OFAC SDN list is a multi-second internet
download of ~19,500 records. Defaulting to the safe, fast, always-available
option and requiring an explicit opt-in for the heavier one is the simplest
solution that can't surprise an operator who just calls the endpoint with no
body. This is also literally the "proper trigger" `docs/PLAN.md`'s Phase 3
entry said Phase 4 would add, replacing the "run this code by hand"
instructions there.

## Phase 4: API key auth as plain middleware, not an ASP.NET Core authentication scheme

**Decision:** `ApiKeyAuthMiddleware` is a small, hand-written piece of
middleware (not an `AuthenticationHandler`/policy scheme) that checks the
`X-Api-Key` header against configuration for every `/api/v1/*` request, and
additionally checks a second, distinct `X-Admin-Api-Key` header against a
separate configured value only for `POST /api/v1/lists/refresh`. Both
comparisons use `CryptographicOperations.FixedTimeEquals`. A missing/invalid
`X-Api-Key` is a 401; a missing/invalid `X-Admin-Api-Key` on the refresh
route (with a valid `X-Api-Key` already present) is a 403.

**Reasoning:** the entire requirement is "two static configured keys, one of
which gates one extra route" — ASP.NET Core's full authentication/
authorization/policy machinery (schemes, claims, `[Authorize]` policies) is
built for a much richer problem (multiple identities, roles, external
identity providers) than this needs, and would be more code and more
concepts for no behavioral benefit here. The brief's "a separate, distinct
admin key required additionally" was read as two independent headers (one
mandatory everywhere under `/api/v1`, one mandatory in addition only on the
refresh route) rather than, say, one key that's a superset of the other —
the simplest literal reading, and it keeps the two concerns (any caller is
allowed vs. this caller is allowed to trigger an import) fully separable in
configuration.

## Phase 4: rate limiting — fixed window per API key (or IP), not per route

**Decision:** one global `PartitionedRateLimiter`, partitioned by the
caller's `X-Api-Key` header value (falling back to remote IP if absent), 30
requests per rolling 10-second fixed window by default, both configurable
via the "RateLimiting" section. Applied via ASP.NET Core's built-in
`Microsoft.AspNetCore.RateLimiting` middleware, no extra package.

**Reasoning:** the brief only asks for rate limiting to exist, not for a
specific shape; partitioning by API key (rather than one shared global
counter, or a separate counter per route) means one noisy caller can't
starve another caller's budget, which is the one property worth getting
right without over-engineering a per-route policy matrix this project
doesn't need yet. Confirmed working in this phase's manual verification: the
31st request inside one 10-second window from the same key received 429:
`Too Many Requests` (30 prior requests all returned 200).

## Phase 4: validation surfaces as ProblemDetails via a global exception handler, not controller try/catch

**Decision:** Application handlers validate their own input (empty name,
threshold outside [0,1], unrecognized entity type, non-positive `maxResults`,
batch too large, non-positive entity id, unrecognized refresh source) and
throw `ScreeningValidationException` (a field-name -> messages dictionary,
shaped like ASP.NET Core's own `ValidationProblemDetails`). `SanctionScreen.Api`
catches it in one place — `UseScreeningExceptionHandling`, wired via
`app.UseExceptionHandler` — and turns it into a 400
`ValidationProblemDetails`; anything else becomes a generic 500
`ProblemDetails` that doesn't leak internals. Controllers have no try/catch
at all.

**Reasoning:** keeps controllers thin (map HTTP to a command/query and
dispatch, nothing else, per this phase's brief) while keeping validation
logic inside Application, where it's testable with plain xUnit against fake
repositories and never needs a running web host — every validation rule
above has a corresponding `SanctionScreen.Application.Tests` case asserting
on `ScreeningValidationException.Errors`. Request-shape problems ASP.NET
Core's model binding already catches on its own (e.g. a JSON body missing
the required `name` field entirely) still produce a 400 automatically via
`[ApiController]`'s built-in `ValidationProblemDetails` behavior — the two
paths produce slightly different JSON shapes (different `title`), both still
valid `application/problem+json` 400 responses, which was judged not worth
unifying further for this phase.

## Phase 4: privacy logging — the Information log stream never carries a full name, the database audit row always does

**Decision:** `SanctionScreen.Application.NameHasher.HashForLogging` returns
the first 12 hex characters of a name's SHA-256 digest. Controllers log at
Information level using only that hash plus the name's character length
(e.g. "Screening completed: name hash 2EF25E018F14 (17 chars), ..."); the
full name is logged at Debug level only, and separately, every screening
call's full `QueryName` is still written in full to the `ScreeningAudit`
database row exactly as Phase 3's schema already provided for.

**Reasoning:** the brief is explicit that full names must not appear in the
normal (Information-level, JSON-console, log-aggregator-visible) log
stream — a screened name is sensitive personal data, and a hash still lets
an operator correlate repeated log lines for the "same" input without the
log stream itself becoming a de facto copy of every name ever screened. This
is a genuinely different concern from the `ScreeningAudit` table, which is a
deliberately access-controlled, purpose-built compliance record (its own
`QueryName` column's doc comment already says "kept for audit/replay
purposes") — restricting that row's content to a hash as well would defeat
its entire purpose. Verified directly in this phase's manual testing: the
running API's JSON console log never printed a raw screened name at
Information level across every test call made.

## Phase 4: Swagger UI via Swashbuckle, replacing Microsoft.AspNetCore.OpenApi

**Decision:** `SanctionScreen.Api` now uses `Swashbuckle.AspNetCore` 11.0.1
for both OpenAPI document generation and the interactive Swagger UI page,
removing the `Microsoft.AspNetCore.OpenApi` package Phase 1's scaffolding
had included. A custom `ScreeningExamplesOperationFilter` sets a concrete,
working JSON example on the two screening endpoints, built from real
synthetic-list entities (SYN-001, SYN-003).

**Reasoning:** the brief explicitly asks for a working Swagger **UI** with
example requests, not just an OpenAPI document — `Microsoft.AspNetCore.OpenApi`
(Microsoft's own package, already present) only generates the JSON document
and ships no UI at all, so some UI-serving package was always going to be
needed, and Swashbuckle is the long-established standard choice for that
role, bundling the generator and the UI together rather than adding a
second package on top of the first. One consequence worth recording:
Swashbuckle 11.0.1 pulls in `Microsoft.OpenApi` 3.x, a from-scratch rewrite
that moved every model type (`OpenApiOperation`, `OpenApiInfo`, ...) out of
`Microsoft.OpenApi.Models` into the flat `Microsoft.OpenApi` namespace and
replaced the old `IOpenApiAny`/`OpenApiString`/`OpenApiObject` example types
with plain `System.Text.Json.Nodes.JsonNode` — both were discovered only by
attempting the build and reading the resulting compiler errors, since no
migration guide was consulted; `ScreeningExamplesOperationFilter` is written
against this newer API.

## Phase 4: configuration placeholders and local secrets

**Decision:** `appsettings.json` ships `ConnectionStrings:SanctionScreen`,
`ApiKeys:ApiKey`, and `ApiKeys:AdminApiKey` as empty strings with an adjacent
`_..._Comment` key explaining where the real value comes from (user-secrets
locally, environment variables — e.g. `ConnectionStrings__SanctionScreen` —
anywhere else, matching `docker-compose.yml`'s existing env-var naming). For
this phase's own local manual verification, real values were set via
`dotnet user-secrets` (`UserSecretsId` added to `SanctionScreen.Api.csproj`),
never written into any committed file.

**Reasoning:** direct brief requirement ("never hardcoded... document the
expected config keys"); an empty configured key is also a deliberate
fail-closed default — `ApiKeyAuthMiddleware` treats an empty configured
`ApiKey` as a server misconfiguration (500) rather than silently accepting
every caller, so a developer who forgets to set a real key finds out
immediately rather than shipping an effectively unauthenticated API.

## Phase 4: known limitation — a very common phonetic key can crowd a high-id entity out of the candidate pool

**Decision:** not fixed this phase; documented here for Phase 5 (or sooner,
if the developer wants it addressed now) to pick up.
`usp_GetCandidatesByPhoneticKeys` (Phase 3) returns `TOP (@MaxResults)`
candidates `ORDER BY e.Id`, and `ScreeningApiOptions.MaxCandidatePoolSize`
caps that at 200 by default. Found during this phase's live manual
verification: after using the new `POST /lists/refresh` endpoint to
re-import the synthetic list (which re-inserts all 50 synthetic entities
with fresh, high `Id` values, since the real OFAC-SDN list's ~19,568 rows
were already occupying the lower id range in this shared database), a
screening call for "Mohamad Alrashidi" — expected to match the newly
re-imported SYN-001 — instead returned only OFAC noise: the "mohamed"-
pattern phonetic key alone matched well over 200 OFAC entries, all with
lower ids than the freshly re-imported SYN-001, so the true best match never
made it into the scored candidate pool at all. A less common phonetic key
(SYN-003's "abdrahman"/"alqahtani") did not hit this ceiling and still
ranked its synthetic entity first with a perfect score, proving the scoring
and alias logic are correct — this is purely a candidate-pool-selection
starvation issue, not a matching-algorithm bug.

**Reasoning for not fixing now:** this only manifests when a very large
list (real OFAC-SDN) and a repeatedly-reimported smaller list coexist in the
same database and share a common phonetic bucket — exactly the
"synthetic-list examples are what this project documents and tests against,
OFAC coexisting is incidental" situation the brief already anticipated.
Fixing it properly (e.g. capping per-phonetic-key rather than globally,
ordering candidates by some relevance signal instead of `Id`, or simply
raising `MaxCandidatePoolSize`) is a real design question with performance
trade-offs that belongs with Phase 5's benchmarking work, not a one-line
patch squeezed into this phase's close. Flagged explicitly in the final
report for this phase rather than left for someone to rediscover by surprise.

## Phase 6: all illustrative numbers in the README/docs are either exact or clearly flagged as illustrative

**Decision:** every count that can be verified from a committed file is
exact, not estimated — the 185-test breakdown and the benchmark numbers are
copied straight from `docs/PLAN.md`/`docs/benchmark-results.md` (and
cross-checked by counting `[Fact]`/`[Theory]`+`[InlineData]` attributes
directly in each test project during this phase), and the synthetic-list
import-summary example in the README (`entityCount: 50`, `aliasCount: 68`,
`tokenCount: 356`) was computed by actually running
`NormalizedNameBuilder.Build` against every primary name and alias in
`data/sample/synthetic-list.csv` (50 entities + 68 aliases = 118 names
tokenized, 356 total `NameToken` rows), not estimated. Anything that can only
be known by actually running a live import against a real database —
specifically, entity/alias/import-run **id** values, which SQL Server
assigns via identity columns at import time — is left as a plausible
placeholder and explicitly flagged in the surrounding text as illustrative
("ids are assigned at import time and will differ on your own database").

**Reasoning:** the brief for this phase was explicit that every number and
claim must come from the real files, not be invented — most figures already
exist in committed docs or are directly computable from committed data
without needing a live database, so there was no reason to guess at them.
The one category that genuinely cannot be known without a live database run
(identity-column ids) is the one category called out as illustrative, rather
than either guessing a specific number or blocking documentation on spinning
up a database that this phase was told not to touch.

## Phase 6: Quick start documents a required manual edit to `docker-compose.yml`'s `environment:` block

**Decision:** the README's Docker quick start tells the reader to add
`ApiKeys__ApiKey`/`ApiKeys__AdminApiKey` lines to the `api` service's
`environment:` block in `docker-compose.yml` themselves before running
`docker compose up --build`, rather than presenting the command as needing
no setup at all.

**Reasoning:** `docker-compose.yml` as committed only sets
`ConnectionStrings__SanctionScreen` for the `api` service — it does not set
either `ApiKeys` value, and `ApiKeyAuthMiddleware` fails every `/api/v1/*`
request closed (500, "server misconfiguration") when no key is configured,
by design (see this file's Phase 4 "configuration placeholders" entry). That
is the correct behavior for never committing a real key, but it does mean
the Docker path cannot actually be a single zero-configuration command as
written today — documenting the one manual step honestly, instead of writing
instructions that would visibly fail the moment someone tried them, was
judged more valuable than a cleaner-looking but inaccurate quick start. This
phase did not edit `docker-compose.yml` itself (explicitly out of scope —
documentation only); see this phase's final report for a related Dockerfile
issue the next phase (or the developer) should look at before relying on
`docker compose up --build` end to end.

## CI fix: connection string resolved lazily from DI instead of captured before `Build()`

**Decision:** `ServiceRegistration.AddSanctionScreenServices` and
`Program.cs`'s `SqlServerHealthCheck` registration no longer read
`ConnectionStrings:SanctionScreen` out of `IConfiguration` once, into a
local variable, while registering services (i.e. while running on
`builder`, before `builder.Build()` is called). Instead, every repository,
`IListImportService`, and `SqlServerHealthCheck` is registered with a
factory delegate that resolves `IConfiguration` from the service provider
and reads the connection string *inside* the delegate — which only runs the
first time something actually asks DI for that service, always after the
host has fully built. `Program.cs`'s own startup-migration block now also
re-reads the connection string from `app.Configuration` after `Build()`
rather than reusing a pre-`Build()` local.

**Reasoning:** this was the real root cause of the first GitHub Actions CI
run failing 8/15 in `SanctionScreen.Api.IntegrationTests` (health check
`Unhealthy("No database connection string is configured")`,
`CandidateLookupRepository`/`EntityRepository` throwing
`InvalidOperationException: The ConnectionString property has not been
initialized`) while the same suite had passed 15/15 during local
development. `ApiTestFixture` boots the real app via
`WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
builder.ConfigureAppConfiguration(...))` to point the app at its own
disposable Testcontainers SQL Server instance instead of whatever is
configured for a normal run. That override is only applied to the
configuration as part of the `WebApplicationFactory` machinery's handling of
the `builder.Build()` call inside `Program.cs`'s top-level statements — it
cannot and does not affect anything that already ran *before* that line.
Both `AddSanctionScreenServices` (called from `builder.Services...` before
`Build()`) and the health check registration were reading
`configuration.GetConnectionString("SanctionScreen")` into a plain `string`
at that point and closing over it, so every repository and the health check
permanently held whichever value was configured *before* the test's
override ever had a chance to apply — never the isolated test database's
connection string.

This was never visible locally because this machine has a real
`ConnectionStrings:SanctionScreen` value in this project's user-secrets
(pointing at the long-lived `sanctionscreen-sql` Docker Compose container
used for manual testing). That pre-`Build()` read quietly picked up a real,
reachable connection string instead of an empty one, so the app's
repositories silently queried the long-lived dev database — not the
fixture's isolated Testcontainers one as every test's intent and comments
assume — and happened not to throw, so the suite still reported 15/15.
Reproducing the exact CI command sequence locally
(`dotnet build --no-restore --configuration Release` then
`dotnet test --no-build --configuration Release`) with this project's
user-secrets temporarily cleared reproduced the CI failure exactly (8/15
failing, same exceptions), confirming the bug has nothing to do with
Debug/Release or `--no-build`/`--no-restore` and everything to do with this
ordering. GitHub Actions' `ubuntu-latest` runner simply has no user-secrets
and no `ConnectionStrings__SanctionScreen` environment variable, so it saw
the real bug: an empty placeholder baked in permanently.

The fix (resolve from `IServiceProvider`/`IConfiguration` at the point of
actual use, instead of capturing a value read once up front) is the smallest
change that makes the override reach every connection-string consumer
reliably, in every environment — CI, local development with user-secrets
set, and a from-source Debug run alike — rather than only papering over the
one test-visible symptom.

## Dual-provider data access: a second, parallel PostgreSQL path for the free hosted demo

**Decision:** added `SanctionScreen.Infrastructure.Postgres`, a second,
complete implementation of every `SanctionScreen.Application.Abstractions`
repository interface (`ICandidateLookupRepository`, `IEntityRepository`,
`ICandidateDetailRepository`, `IScreeningAuditRepository`,
`IListStatusRepository`, `IListImportService`), a parallel migrations folder
(`database/migrations-postgres/`), and a config-driven switch
(`Database:Provider`, `"SqlServer"` by default or `"Postgres"`) in
`ServiceRegistration.cs`/`Program.cs` that picks which concrete set gets
registered. The existing `SanctionScreen.Infrastructure` (SQL Server/T-SQL)
path is untouched in behavior — every one of its 186 pre-existing tests still
passes unmodified, and the default (`Database:Provider` unset) still runs
exactly the SQL Server path it always did.

**Reasoning:** the developer wants a free, always-reachable live demo for
LinkedIn visitors, and no hosting provider offers free, always-on, 24/7
managed SQL Server with no credit card anywhere — Render (API hosting) +
Neon (PostgreSQL) do. This project's whole identity and purpose, though, is
showcasing real, hand-written SQL Server/T-SQL work for financial-compliance
screening — that has to stay the primary, fully-documented, fully-tested
path, not get replaced or diluted. A second, additive, parallel provider
behind a config switch gets a free demo without weakening that, and without
touching a single line of the SQL Server path's own code — the two providers
share only `SanctionScreen.Application`'s interfaces and
`SanctionScreen.Domain`'s types, exactly the seam this project's layering was
already built around. The alternative (swapping SQL Server out for
PostgreSQL everywhere, or building some abstraction layer both providers run
through) was rejected: either would mean the project's primary, intended
showcase stack is no longer what's actually tested/running day to day, which
directly contradicts the brief's explicit instruction not to weaken the SQL
Server path.

## Dual-provider: PostgreSQL repositories stay raw SQL/Dapper too — no EF Core on either side

**Decision:** `SanctionScreen.Infrastructure.Postgres` uses Npgsql + Dapper
directly, the same way `SanctionScreen.Infrastructure` uses
`Microsoft.Data.SqlClient` + Dapper — no Entity Framework Core, no other ORM,
on either provider.

**Reasoning:** this project's documented rule is "T-SQL only, no EF Core" —
but the real reason behind that rule is "hand-written SQL done right" as this
project's whole identity, not merely "T-SQL specifically." Letting the
PostgreSQL path reach for an ORM because it's "only a demo path" would turn
one half of this dual-provider story into a worse advertisement for the
other half: a visitor curious enough to open the repository and compare the
two provider folders should find the same engineering standard in both, not
a shortcut taken the moment SQL Server wasn't the engine in play.

## Dual-provider: snake_case schema with column aliasing, not quoted PascalCase

**Decision:** every PostgreSQL table/column name in
`database/migrations-postgres/` is snake_case and unquoted (idiomatic
PostgreSQL — unquoted identifiers fold to lower case). Every repository query
that feeds a Dapper-mapped C#/record type aliases its `SELECT` columns back
to the exact PascalCase name Dapper needs (e.g. `source_list AS "SourceList"`).

**Reasoning:** the alternative — literally mirroring SQL Server's
`PK_SanctionedEntity`-style PascalCase table/column names via quoted
PostgreSQL identifiers (`CREATE TABLE "SanctionedEntity" ("SourceList" ...)`)
— would require every single reference to those objects, in every migration
file and every query, to carry exact-case double quotes forever, with a
silent runtime error (not a compile error) the moment anyone forgot one.
snake_case is how PostgreSQL schemas are actually written in practice, and
the handful of `AS "PascalCase"` aliases needed for Dapper materialization is
a small, localized, easy-to-get-right cost by comparison — paid once per
query, not once per identifier reference everywhere.

## Dual-provider: no TVPs — `text[]`/`bigint[]` array parameters with `ANY(...)`/`unnest()` instead

**Decision:** wherever the SQL Server path passes a set of values into a
query via a table-valued parameter (`dbo.PhoneticKeyList` for
`usp_GetCandidatesByPhoneticKeys`, `dbo.EntityIdList` for
`usp_GetCandidateDetails`), the PostgreSQL path instead passes a plain CLR
array (`string[]`/`long[]`) straight through Npgsql, matched in SQL with
`= ANY(@Param)` (a plain filter) or `unnest(@Param)` (when the set itself
needs to be queried as rows, as in `get_candidates_by_phonetic_keys`'s
`WHERE nt.phonetic_key = ANY(phonetic_keys)`).

**Reasoning:** PostgreSQL has no table-valued-parameter concept at all — its
native, idiomatic equivalent for "pass a set of scalars into a query" is an
array parameter, which Npgsql maps directly to/from a CLR array with no extra
plumbing (no `DataTable`, no named user-defined type to create first). This
is not a workaround or a simplification of the SQL Server approach; it is
the actual standard way to do this in PostgreSQL.

## Dual-provider: only `get_candidates_by_phonetic_keys` and `merge_staged_import` are PostgreSQL functions

**Decision:** of the five SQL Server stored procedures
(`usp_GetCandidatesByPhoneticKeys`, `usp_GetCandidateDetails`,
`usp_GetEntityDetail`, `usp_GetListStatus`, `usp_WriteScreeningAudit`,
`usp_MergeStagedImport`), only the candidate-lookup and staged-import-merge
logic were reimplemented as PostgreSQL functions
(`database/migrations-postgres/003_create_functions.sql`). The rest
(`EntityRepository`, `CandidateDetailRepository`, `ListStatusRepository`,
`ScreeningAuditRepository`) issue a single straight-line parameterized query
directly through Dapper, with no PostgreSQL function wrapping it.

**Reasoning:** "every query lives in a stored procedure" is a deliberate SQL
Server-side convention this project follows throughout, but the two
PostgreSQL functions that do exist each have a concrete technical reason to
exist as functions rather than inline SQL: `get_candidates_by_phonetic_keys`
needs the `ROW_NUMBER() OVER (PARTITION BY ...)` per-key-cap window-function
logic (see the next entry) wrapped somewhere reusable, and
`merge_staged_import` needs genuinely sequential, multi-statement procedural
logic (DELETE, then INSERT-with-RETURNING, then two more INSERTs, then a
final SELECT) that a single declarative SQL statement cannot safely express
(see the dedicated entry on this below). Every other query here is one
`SELECT`/`INSERT ... RETURNING` with no branching and no ordering
requirement beyond what one statement already guarantees — wrapping those in
a function too would be reproducing a SQL Server idiom for its own sake,
not because PostgreSQL needs it. The trade-off this creates (`EntityRepository`
runs 3 sequential queries over one connection instead of SQL Server's single
`usp_GetEntityDetail` call with 3 result sets; `CandidateDetailRepository`
runs 2 instead of 1) is accepted deliberately: `GET /entities/{id}` is not
the round-trip-count-sensitive hot path this project's own benchmark/roadmap
flags (screening is — see README's Performance and Limitations sections),
and PostgreSQL has no multiple-result-sets-from-one-call concept the way a
SQL Server stored procedure's batch of `SELECT`s does, so preserving the
exact round-trip count there would need real extra machinery (e.g. a JSON-
aggregating function) for a peripheral endpoint, not a natural translation.

## Dual-provider: the per-phonetic-key cap (SQL Server migration 005's fix) is simply how the PostgreSQL schema was written from the start

**Decision:** `get_candidates_by_phonetic_keys` bakes in the per-requested-
-key `ROW_NUMBER() OVER (PARTITION BY phonetic_key ORDER BY entity_id)` cap
directly — there is no PostgreSQL equivalent of a separate "005" follow-up
migration that fixes an earlier, buggier global-`TOP(@MaxResults)` version.

**Reasoning:** migration 005 exists on the SQL Server side specifically
because a previously-deployed SQL Server database (including the long-lived
`docker-compose` container holding the real OFAC-SDN import) already had the
buggy global-cap procedure in it, and `MigrationRunner` only ever applies new
migrations forward, never edits an already-applied one in place — see that
migration's own file comment for the full incident. The PostgreSQL schema has
no equivalent history: it is created fresh by this same change, with no
previously-deployed PostgreSQL database anywhere carrying the old, buggy
behavior that a follow-up migration would need to correct. Writing the
correct, already-fixed logic directly into the one candidate-lookup function
this schema has ever had is therefore not a shortcut — it is the complete,
correct equivalent, verified by
`SanctionScreen.Infrastructure.Postgres.Tests`'s own
`GetCandidatesByPhoneticKeys_PerKeyCapGivesARareKeyItsOwnBudgetEvenWhenAPopularKeyIsSwamped`
test, which reproduces the exact starvation shape the SQL Server incident
found (a popular key's 200+ decoys vs. a target reachable only through a
second, rare key) and proves the PostgreSQL function does not fall into it.

## Dual-provider: `merge_staged_import` is PL/pgSQL with a local temp table, not one chained CTE statement

**Decision:** `merge_staged_import` (the PostgreSQL equivalent of
`usp_MergeStagedImport`) is written as a PL/pgSQL function whose statements
— `DELETE`, then an `INSERT ... RETURNING` into a session-local temporary
table (`ON COMMIT DROP`), then two more `INSERT`s joined against that temp
table, then a final `RETURN QUERY` — execute strictly in the order written,
rather than as one single declarative SQL statement built from chained
writable CTEs (`WITH deleted AS (DELETE ...), inserted AS (INSERT ...
RETURNING ...), ... SELECT ...`).

**Reasoning:** PostgreSQL does not guarantee an execution order between
independent (non-data-dependent) writable CTEs inside one `WITH` clause — the
documentation is explicit that "the order in which the specified updates
actually happen is unpredictable" unless one CTE's output is read by another.
A `deleted AS (DELETE FROM sanctioned_entity WHERE source_list = ...)` CTE
with nothing reading its result has no data dependency forcing it to run
before the `inserted AS (INSERT INTO sanctioned_entity ...)` CTE that follows
it in the same statement — which matters a great deal here specifically
because `sanctioned_entity` has a `UNIQUE (source_list, source_id)`
constraint, and a re-import (the normal, expected case — see
`Import_IsIdempotentWhenRunTwice` in both test suites) inserts rows with the
exact same `(source_list, source_id)` pairs the DELETE is supposed to have
already removed. Racing (or simply reordering) those two in a single
statement risks a unique-constraint violation or, worse, a successful but
wrong result, on every single re-import — an unacceptable risk for the exact
same atomic-replace guarantee `usp_MergeStagedImport` exists to provide. A
PL/pgSQL function body's statements, by contrast, are documented to execute
strictly sequentially, so wrapping this in `LANGUAGE plpgsql` instead of a
single `LANGUAGE sql` statement removes the ambiguity entirely rather than
relying on a specific PostgreSQL version's planner behavior staying lucky.
The temporary table (created and dropped within the same function
invocation, so nothing survives beyond that one call even under connection
pooling) plays the same role SQL Server's `@IdMap` table variable plays in
`usp_MergeStagedImport` — a plpgsql array variable populated via a
`WITH ... INSERT ... SELECT ... INTO` was considered as an alternative to
avoid a physical temp table, but was judged more code and more cognitive
overhead (parallel-array bookkeeping, `unnest()` to rejoin) for no actual
correctness or performance benefit at this project's scale, so the simpler,
more auditable temp-table version was kept.

## Dual-provider: `PostgresMigrationRunner` needs no `GO`-splitting and no "create the database" step

**Decision:** `PostgresMigrationRunner` sends each migration file's entire
text as one parameterless `NpgsqlCommand`, with no client-side statement
splitting of any kind, and does not attempt to create the target database
the way `MigrationRunner` (SQL Server) does.

**Reasoning:** `sqlcmd`'s `GO` batch separator is a SQL Server *client*
convention with no PostgreSQL equivalent — PostgreSQL's own server-side
parser already fully understands a script containing ordinary DDL statements
mixed with one or more dollar-quoted `CREATE FUNCTION ... AS $$ ... $$`
bodies (semicolons and all), because Npgsql sends a parameterless,
multi-statement command via the "simple query" wire protocol, handing the
*whole* script to that parser as one unit rather than pre-splitting it
client-side the way the SQL Server runner's regex has to. There is
therefore nothing for this class to get wrong by naively splitting on
semicolons — the one risk this project's brief specifically flagged — because
it never attempts to split at all. Likewise, every PostgreSQL connection
string this project is ever configured against already names an existing
database: Testcontainers.PostgreSql's container always starts with one
pre-created, and Neon (the real deployment target) always provisions a
default database per project when the developer creates one — unlike a bare
SQL Server instance, which can genuinely have no databases beyond the system
ones yet (the scenario `MigrationRunner.EnsureDatabaseExistsAsync` exists
for). Creating a database in PostgreSQL also requires running outside any
open transaction, against a different database first (`CREATE DATABASE`
cannot run inside a transaction block) — real added complexity for a
scenario that cannot actually arise on either of this project's two
PostgreSQL targets.

## Dual-provider: `ListImporter`/`PostgresListImporter` share `IListSource` and both list sources, not duplicated

**Decision:** `SanctionScreen.Infrastructure.Postgres` references
`SanctionScreen.Infrastructure` directly and reuses `IListSource`,
`ParsedEntity`, `ParsedAlias`, `ParsedAttribute`, `ImportResult`,
`SyntheticCsvListSource`, `OfacSdnListSource`, and `OfacImportOptions`
as-is — only `ListImporter` itself (the SQL-Server-specific
staging/bulk-copy/merge orchestration) and `ListImportService` are
reimplemented, as `PostgresListImporter`/`PostgresListImportService`.

**Reasoning:** `OfacSdnListSource` and `SyntheticCsvListSource` are pure
HTTP-download-and-CSV-parse code — they reference `CsvHelper` and
`SanctionScreen.Domain.Entities` only, with zero SQL-Server-specific coupling
anywhere in either class (verified by reading both in full before writing
this provider). Duplicating OFAC's CSV column-layout parsing (ent_num/
sdn_name/sdn_type/program/remarks positions, the DOB/POB remarks regexes, the
null-placeholder handling) into a second copy would be a correctness risk for
no benefit — two copies of free-text-parsing logic drifting apart over time
is exactly the kind of bug this project's "hand-written SQL done right"
identity should not tolerate elsewhere in the stack either. Referencing the
existing project directly (rather than carving a third, shared "Import.Core"
project out first) was chosen over the alternative because every type that
needed sharing was already public and already provider-agnostic — introducing
a new project layer to host code that didn't need to move at all would be
exactly the kind of "elaborate shared abstraction" the brief said not to
over-engineer. The genuinely SQL-Server-specific half (`ListImporter`'s
`SqlBulkCopy`/`usp_MergeStagedImport`/transaction orchestration) was the only
part that actually needed a parallel PostgreSQL implementation, and got one.

## Dual-provider: no `SqlBulkCopy` — Npgsql binary `COPY` instead, same staging-then-merge shape

**Decision:** `PostgresListImporter` uses
`NpgsqlConnection.BeginBinaryImportAsync` (PostgreSQL's native binary `COPY`
protocol) everywhere `ListImporter` uses `SqlBulkCopy` — loading the three
`staging_*` tables, and loading `name_token` under the same transaction
`merge_staged_import` ran under — preserving the exact same "stage, merge
atomically, bulk-insert tokens under the same transaction" shape.

**Reasoning:** binary `COPY` is PostgreSQL's fastest bulk-load path and the
direct, idiomatic analog of `SqlBulkCopy` — not a makeshift substitute. It
ties naturally to whatever transaction is already open on the connection
(the same way `SqlBulkCopy(connection, SqlBulkCopyOptions.Default,
transaction)` is handed an explicit transaction), so the atomicity guarantee
the SQL Server importer provides (entities/aliases/attributes/tokens all
commit or roll back together, never a partially-imported list) carries over
unchanged.

## Dual-provider: health check is provider-aware via one `IHealthCheck` registration, not a renamed `SqlServerHealthCheck`

**Decision:** `Program.cs` now registers a single `IHealthCheck` singleton
(resolved lazily from `IConfiguration`, same timing discipline as every other
provider-switched registration) that returns either the existing
`SqlServerHealthCheck` (untouched, same class, same behavior as before this
change) or the new `PostgresHealthCheck`, depending on `Database:Provider`.
`AddHealthChecks().AddCheck<IHealthCheck>("database")` resolves whichever one
was registered.

**Reasoning:** this keeps `SqlServerHealthCheck` itself byte-for-byte
unchanged (satisfying the "SQL Server path must remain behaviorally
identical" requirement at the class level, not just "produces the same
result") while still letting the `/health` endpoint's single "database"
check work against whichever provider is actually configured — the same
approach already used for every repository in `ServiceRegistration.cs`,
applied to the one piece of provider-aware wiring that lives in `Program.cs`
instead.

## Dual-provider: lean Postgres test suite, plus two focused end-to-end tests added to the existing API suite

**Decision:** `tests/SanctionScreen.Infrastructure.Postgres.Tests` covers the
PostgreSQL data layer directly (import counts, Arabic round-trip, the
per-key-cap fix, the audit-write path, idempotent re-import) — 11 tests,
deliberately narrower than `SanctionScreen.Infrastructure.Tests`'s 21.
Proving the whole stack boots end to end against PostgreSQL did not get a
parameterized rebuild of `ApiTestFixture`/`ApiTestCollection` (which would
risk the existing 15 SQL Server API tests as a side effect of a shared,
reworked fixture) — instead, a fully separate `PostgresApiTestFixture` +
`PostgresApiTestCollection` (its own collection name, so xUnit never
interleaves it with the SQL Server suite's shared mutable fixture) were added
to the same `SanctionScreen.Api.IntegrationTests` project, backing exactly
two tests in `PostgresProviderEndToEndTests`: `/health` reports healthy, and
one real screening call (the same "Abdul Rahman Al-Qahtani" ->
`عبدالرحمن القحطاني` case `ScreeningEndpointTests` already proves against SQL
Server) proves a real `1.0` score with its full explanation against
PostgreSQL.

**Reasoning:** the brief was explicit that this should be lean — "doesn't
need to be as exhaustive as the SQL Server suite" for the data layer, and "a
focused one-off test ... without heavily duplicating the existing 15
Api.IntegrationTests" for the end-to-end proof. A brand-new, separate fixture
achieves the second goal with less risk than parameterizing the existing one:
the existing 186 SQL Server tests needed to keep passing completely
unmodified, and the safest way to guarantee that is to not touch
`ApiTestFixture`/`ApiTestCollection`/any of its 15 dependent tests at all.
Reusing the same `Program`/`WebApplicationFactory<Program>` machinery (just a
different `ConfigureAppConfiguration` override, setting
`Database:Provider=Postgres` and a PostgreSQL connection string instead) is
what actually proves the dual-provider switch works at the composition-root
level, not merely that the PostgreSQL repositories work in isolation — which
is exactly what the brief asked this layer of testing to prove and the data-
layer suite above cannot.

## Dual-provider: manual real-OFAC-to-PostgreSQL verification

**Decision:** beyond the automated suites above (which deliberately only
ever import the synthetic list, for the same fast/deterministic/offline
reasons the SQL Server suite does), a one-off manual verification imported
the real, live OFAC SDN list into a real, disposable PostgreSQL 16 container
via `OfacSdnListSource` + `PostgresListImporter`, the same way Phase 3
originally verified the SQL Server importer against the real feed by hand.

**Reasoning:** the actual Render+Neon deployment will be seeded with the real
OFAC list, not the synthetic one, so a visitor can search real sanctioned
names — this was a developer clarification given after the architecture was
already underway (see this phase's own delivery notes). Proving that import
path works was therefore necessary, not merely nice to have, and "the
synthetic import works" is not evidence that the real, much larger, much
messier live feed also does (its CSV has a different scale and the DOB/POB
remarks regexes are only ever exercised against sample fixtures in the
automated suite). The run imported **19,601 entities** (10,137 Company,
7,558 Person, 1,564 Vessel, 342 Aircraft), **20,227 aliases**, and
**142,858 `name_token` rows** in **19.1 seconds**, recorded a `Succeeded`
`list_import_run` row, and a real `get_candidates_by_phonetic_keys` lookup
against that full real-scale dataset (phonetic key for "mohamed") correctly
returned candidates capped at the requested per-key limit, including real
OFAC entries (e.g. "AL ZAWAHIRI, Dr. Ayman"). Zero of the real OFAC primary
names contain Arabic script — expected and already documented elsewhere in
this project (see README's Limitations section): OFAC's flat SDN export
already romanizes every primary name; Arabic script only ever appears in
this project's own synthetic sample list and in OFAC *aliases*, not primary
names. This confirms the real Render/Neon deployment seeding step (which the
developer will trigger themselves once that account exists) is built on a
verified-working import path, not an assumption. This verification was run
from a throwaway local harness, not committed to the repository — it exists
to de-risk the one step this phase's code cannot exercise through CI (CI has
no reason to download the live OFAC feed on every run, any more than the SQL
Server suite does).
