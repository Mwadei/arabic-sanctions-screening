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

## Package policy

**Decision:** every NuGet package added to any project must be logged in
`docs/PACKAGES.md` with its name, version, purpose, and why it was chosen over
alternatives, and the project should take as few packages as possible.

**Reasoning:** this is a direct requirement from the brief, aimed at keeping
the dependency footprint small, auditable, and defensible in a portfolio
project meant to demonstrate the author's own engineering judgment.
