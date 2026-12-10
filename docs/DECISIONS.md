# Decisions

Notes on the judgment calls behind this project — why the matching engine
works the way it does, and a few of the real bugs I hit building it.

## No off-the-shelf fuzzy-matching library

The whole point of this project is Arabic-aware name matching, so
`SanctionScreen.Matching` takes zero NuGet dependencies, not even a
general-purpose string-similarity package. Normalization, transliteration,
phonetic keying, Jaro-Winkler, token alignment and scoring are all
hand-written. A generic fuzzy-matching library tuned for English-style names
wouldn't give me the control I needed over the Arabic-specific cases below.

## Hybrid transliteration: curated lexicon first, generic fallback second

`ArabicTransliterator` looks a normalized Arabic word up in a curated
dictionary of common given names, family names and "abd-" compounds first,
and only falls back to a generic letter-by-letter substitution for words it
doesn't recognize.

Real Arabic-to-Latin transliteration is driven by convention and dialect,
not a fixed algorithm — the same unwritten short vowel can become "a", "e",
or nothing at all depending on the name and the country. A purely
algorithmic transliterator can't reconstruct unwritten short vowels at all,
so it would never produce "Muhammad" vs "Mohammed" vs "Mohamed" from the
bare consonant skeleton of محمد. OFAC's own SDN list solves exactly this
problem the same way: curated "also known as" alias lists. The generic
fallback exists so an uncurated name still gets a reasonable spelling rather
than nothing — lower accuracy, but a known, accepted trade-off rather than a
gap I didn't notice.

## Domain-tuned Jaro-Winkler: vowel-confusability pairs

The hand-written Jaro-Winkler treats a↔e, e↔i and o↔u as equal when matching
characters, on top of true equality — applied directly between the two
specific strings being compared, never as a transitive equivalence class (so
'a' vs 'i' is never silently treated as a match just because both separately
pair with 'e'; there's a test that proves this directly).

Arabic short vowels have no single fixed Latin spelling, so the same name
routinely differs only in a vowel between sources ("Mohamed" vs "Muhammad",
"Khaled" vs "Khalid", "Hussein" vs "Husain" vs "Hossein"). A plain
character-equality Jaro-Winkler scores these as only "fairly similar" —
measured around 0.75-0.83 before this change, below the 0.85 match
threshold for some of the cases that matter most for this project. Since
recognizing transliteration variation as the same name is the entire
premise here, tuning the comparison for this domain is the point, not a
workaround. The trade-off — a slightly higher false-positive risk for names
that happen to differ only in one of these vowels for unrelated reasons — is
worth it for what this project is trying to demonstrate.

## Asymmetric unmatched-token penalty

A token present in the input but matched to nothing scores at full penalty
(near-zero credit). A token present only on the candidate side — a middle
name the input simply didn't provide — costs much less (15% of that
token's weight).

These aren't symmetric risks. An input name containing a word absent from
the candidate record is the more suspicious direction — it suggests a
different person. A candidate record having extra detail the input omitted
is common and expected: real input is very often just "first name, last
name" even when the watchlist entry carries a full name. "Mohammed
Al-Qahtani" still matches "Mohammed Saeed Al-Qahtani", just at a lower score
than an exact hit.

## "Abd-" and definite-article canonicalization

`LatinNormalizer` reduces every spelling of an "Abd-" compound (Abdulrahman,
Abd al-Rahman, Abdel Rahman, Abdurrahman, Abd Rahman) to one canonical form,
by recognizing a glue infix ("ul", "el", "al", "u", "i") between "abd" and
the root wherever it appears — its own word, attached to "abd", or attached
to the root. The same canonicalization runs on definite-article surnames
(Al-Qahtani / Alqahtani / El Qahtani → one form).

This is the single biggest source of spelling variation in Gulf and
Levantine Arabic names. My first pass only recognized "abd" as its own
token and missed the extremely common "Abdel Rahman" / "Abdul Aziz" style,
where the glue is attached to "abd" and the root is the next word — caught
by my own test suite, then fixed by recognizing a bare "abd + glue" fragment
as a signal to merge with the following word.

## A real bug: a popular phonetic bucket can starve out a real match

The screening pipeline narrows the full list down with a phonetic key
before running the expensive similarity comparison on each candidate —
necessary at scale, but it introduced a bug that had nothing to do with the
matching logic itself. One phonetic bucket (the "Mohamed"-pattern one,
unsurprisingly) can fill up entirely with unrelated entries once the list
is large enough, before the one candidate actually worth comparing ever
gets considered — the real match was in the list, it just never reached
scoring. This only showed up once I tested against a realistically sized
list (I imported the real ~19,500-entity OFAC list specifically to catch
this class of bug, alongside my own synthetic test data).

The fix: cap the candidate pool per phonetic key instead of globally, so a
rare, specific key always gets its own budget regardless of how swamped a
common one is. It's a partial fix, not a claim that starvation is now
impossible — a single key with more genuine matches than the cap allows
still drops the excess — but it closes the realistic case, and there's a
test that proves a rare key keeps its own budget even while a popular one
is deliberately swamped.

## Atomic list import: staging tables, one transaction spanning a stored procedure and a bulk copy

Importing a list does three things that have to land together or not at
all: replace an entity's rows, replace its aliases, and rebuild its search
tokens (which needs the matching engine itself — C# code, not T-SQL, so the
merge genuinely can't be one single stored procedure call). The import
bulk-loads into staging tables, then opens one transaction spanning a
stored-procedure call (the actual entity/alias merge) and a subsequent bulk
copy of freshly-tokenized rows, both against the same transaction — so the
API never sees a half-imported list. Staging itself deliberately sits
outside that transaction: it's a working area the API never reads, so
there's nothing there to protect.

## OFAC's real export format is messier than any schema doc suggests

OFAC's sanctions list service serves a flat, header-less CSV with no public
schema documentation for this exact flavor — I downloaded the real file and
reverse-engineered the column layout rather than assuming one. It's 12
comma-separated, quoted columns with no header row, where a missing value
is literally the string `-0-`, not an empty field. The format doesn't
distinguish "a company" from "any other non-individual entity" any more
precisely than a blank type column, and carries no structured
date-of-birth/nationality fields at all — those get a best-effort
regex extraction from free-text remarks for individuals, and nationality is
left unset for every OFAC-sourced record, since it isn't reliably present in
this format. Verified end to end against the live feed: 19,568 entities and
20,216 aliases, correctly isolated from the synthetic test data already in
the same database.

## Two data-access providers: SQL Server is the real one, PostgreSQL pays for the free demo

SQL Server/T-SQL is this project's real, fully-documented stack — the whole
point is demonstrating that. But there's no free, always-on, no-credit-card
way to host SQL Server for a public demo link, and PostgreSQL has one (Neon).
So there's a second, parallel PostgreSQL implementation behind the exact
same interfaces, used only by the hosted demo — raw SQL and Dapper on both
sides, no EF Core on either, no TVPs on the PostgreSQL side (array
parameters instead), native binary `COPY` instead of `SqlBulkCopy`. Anyone
cloning this repo and running it locally gets the real SQL Server path by
default; the PostgreSQL path exists purely so the live link stays free to
run.
