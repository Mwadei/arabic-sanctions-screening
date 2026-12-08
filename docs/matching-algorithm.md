# The matching algorithm

A deeper engineering walkthrough of `SanctionScreen.Matching` — the one
project in this solution with zero external dependencies and zero database
or network I/O of any kind. Everything below is implemented in
`src/SanctionScreen.Matching/`, with the mandatory Arabic test cases living
in `tests/SanctionScreen.Matching.Tests/` (122 tests). See
[`docs/DECISIONS.md`](DECISIONS.md) for the full reasoning behind every
design choice summarized here.

## Why a hand-written pipeline instead of a fuzzy-matching library

Real Arabic-to-Latin name transliteration is driven by convention and
dialect, not a fixed algorithm. The same unwritten short vowel (fatha, damma,
kasra) becomes "a", "e", or nothing at all depending on the name and the
country — a purely algorithmic transliterator cannot reconstruct that, which
is exactly why real organizations that screen names (OFAC's own SDN list
included) maintain curated "also known as" alias lists rather than relying on
an algorithm. A generic fuzzy-matching library compounds the problem: it
treats characters as either equal or not, so "Mohamed" vs "Muhammad" scores
only "fairly similar" rather than "the same name." Pulling in such a library
would also undercut the entire point of this project, which is the
hand-written pipeline itself — see `docs/DECISIONS.md`'s "No fuzzy-matching
NuGet packages" entry.

## The pipeline, stage by stage

```
Input name
  -> ArabicNormalizer (Arabic script only)
  -> ArabicTransliterator (Arabic script only)
  -> LatinNormalizer (always, either directly or on each transliteration candidate)
  -> PhoneticKeyGenerator (candidate lookup only — never read by the scorer)
  -> TokenAligner + JaroWinkler
  -> Scorer
  -> MatchExplainer
```

`NormalizedNameBuilder.Build` is the real entry point that decides which path
a raw name takes: `ArabicScript.ContainsArabicText` checks for Arabic script
and routes accordingly. Latin-script input skips straight to
`LatinNormalizer`.

### 1. `ArabicNormalizer` — clean up the Arabic text itself

Strips every diacritic (tashkeel) that carries no information once removed —
fatha, damma, kasra, sukun, shadda, the tanwin forms, and a handful of rarer
Qur'anic-style marks — plus the tatweel elongation character. Unifies letter
variants that Arabic writers use interchangeably for personal names: أ/إ/آ/ٱ
all become ا, ة becomes ه, ى becomes ي, ؤ becomes و, ئ becomes ي. Converts
both Arabic-Indic and Extended Arabic-Indic digit forms to plain Latin
digits, and — critically for the "abd" family of names — joins a standalone
"عبد" token onto whatever word follows it, so "عبدالرحمن" (one word) and
"عبد الرحمن" (two words, space-separated) normalize to the exact same text
before transliteration ever sees them.

### 2. `ArabicTransliterator` — curated lexicon first, generic fallback second

This is the stage that actually produces "Muhammad" / "Mohammed" / "Mohamed"
/ "Mohamad" from محمد, and it works in a deliberate two-layer order (see
`TransliterationTable.cs`):

1. **`TransliterationTable.CommonWords`** — a curated dictionary of roughly
   40 of the most frequently seen Arabic given names, family-name elements,
   and "abd-" compounds, each mapped to the handful of Latin spellings they
   actually appear under in real documents. `محمد` maps directly to
   `["muhammad", "mohammed", "mohamed", "mohamad"]`; `عبدالرحمن` maps to
   `["abdulrahman", "abdalrahman", "abdelrahman", "abdurrahman"]`. This
   lexicon is where the engine's accuracy on common names comes from, and it
   is checked first.
2. **Generic letter-by-letter fallback** (`GenericLetterTransliteration`) —
   used only for words not in the curated lexicon, mapping each Arabic letter
   to its primary Latin option via `TransliterationTable.LetterOptions`, with
   a second pass using each letter's secondary option for a small set of
   genuinely ambiguous letters (`TransliterationTable.AmbiguousLetters`) when
   one is present in the word. This path cannot recover an unwritten short
   vowel, so its accuracy is necessarily lower than the curated path — a
   known, documented limitation rather than an oversight.

"Abd-" compounds not in the curated lexicon and definite-article ("ال-")
prefixes are each handled recursively: the root after the prefix is
transliterated on its own, then the prefix is reattached (with both a glued
and a hyphenated form offered for "ال-", matching how `LatinNormalizer`
canonicalizes definite articles downstream).

### 3. `LatinNormalizer` — the stage every name passes through

Whether a name started in Arabic (as a transliteration candidate) or was
typed directly in Latin script, every token passes through the same
cleanup: lowercase, strip punctuation (treating `-` and `'` as word
separators), fold `ou`/`oo` to `u`, `ee` to `i`, `ph` to `f`, and collapse
doubled letters (`Mohammad` -> `mohamad`, which is exactly why that alias
normalizes identically to `Mohamed`/`Muhammad`). Two structural rules matter
most for Arabic names specifically:

- **"Abd-" canonicalization** — every spelling of an "Abd-" compound
  (`Abdulrahman`, `Abd al-Rahman`, `Abdel Rahman`, `Abdurrahman`, `Abd
  Rahman`) collapses to one canonical token: `"abd"` plus the root, with any
  recognized glue infix (`ul`, `el`, `al`, `u`, `i`) stripped out regardless
  of whether it was its own word, attached to "abd", or attached to the
  root. This single rule is the biggest source of spelling variation in Gulf
  and Levantine Arabic names, called out explicitly by this project's brief.
- **Definite-article handling** — `Al-Qahtani`, `Alqahtani`, and
  `El Qahtani` all canonicalize to `"alqahtani"`.
- **Connector words** — `bin`, `ibn`, `bint`, `abu`, `ben` are recognized and
  tagged as low-weight connectors, always kept (never silently dropped the
  way a naive "drop short words" heuristic might).

### 4. `PhoneticKeyGenerator` — candidate lookup only, never the final score

A Soundex/Metaphone-inspired key: keeps the first letter of a word literal
(the classic Soundex "anchor" convention — and its classic limitation, since
`Qasim` and `Kasim` end up in different buckets even though `q`/`k` are a
documented merge group downstream), then for every remaining letter merges
well-known Arabic-transliteration consonant confusions (`q`/`k`/`g`,
`kh`/`h`, `dh`/`z`/`d`, `th`/`s`/`t`), drops vowels and consecutive duplicate
codes, and truncates to 5 characters total. This key exists purely to shrink
a large candidate pool (`usp_GetCandidatesByPhoneticKeys` in the database
layer) before the expensive per-candidate scoring runs — `Scorer` never
reads it, by design, so the key's known lossiness can never corrupt an
actual match decision, only the candidate pool that gets scored in the first
place.

### 5. `TokenAligner` + `JaroWinkler` — pairing tokens, then scoring the pairing

`TokenAligner` does not assume positional order between an input name and a
candidate name (`"Mohammed Al-Qahtani"` vs `"Al-Qahtani Mohammed"` must align
the same way), and tolerates a token missing on either side (a middle name
present in one record but not the other). It scores every possible
(input token, candidate token) pair — trying every spelling variant on both
sides and keeping the best-scoring combination per pair — then greedily
accepts matches from highest similarity to lowest, skipping any token already
claimed by a higher-scoring pair. This is a well-known, simple approximation
of optimal bipartite matching (the Hungarian algorithm would be the "exact"
alternative), deliberately chosen because real person and company names have
very few tokens (2-5), where a greedy approach and an optimal one will
essentially always agree — documented in `docs/DECISIONS.md` as a scope
decision, not an oversight.

The pairwise similarity itself comes from `JaroWinkler.Similarity` — the
standard, published Jaro-Winkler algorithm (match window, transposition
count, common-prefix bonus up to 4 characters scaled by 0.1) with exactly
one change: character equality is tested against a small, fixed set of
vowel-confusability pairs — **a↔e, e↔i, o↔u** — in addition to true equality.
These pairs are applied directly between the two specific strings being
compared, never as a transitive equivalence class, so a direct 'a' vs 'i'
mismatch is never silently accepted just because both separately pair with
'e' (`JaroWinklerTests.DoesNotTransitivelyEquateUnrelatedVowels` asserts
exactly this). Without this change, vowel-only spelling differences like
"Mohamed" vs "Muhammad" (once doubled letters collapse) or "Khaled" vs
"Khalid" scored only around 0.75-0.83 in manual calculation — below the
default 0.85 match threshold for some of the mandatory test cases — which is
precisely backwards for a project whose premise is that this variation
should be recognized as the same name.

### 6. `Scorer` — turning an alignment into one number

```
score = (sum of matched-pair similarity * weight, plus a partial credit
         for unmatched input tokens, minus a penalty for unmatched
         candidate tokens) / (total weight of the input name's tokens)
```

Three weight tiers (`ScoringOptions`):

| Token kind | Weight | Example |
|---|---:|---|
| Default (treated as surname-like) | **1.0** | Al-Qahtani, Al-Rashidi |
| Common given name (`ScoringOptions.CommonGivenNames`) | **0.6** | Mohamed, Ahmed, Ali, Fatima, ... |
| Connector word | **0.25** | bin, ibn, bint, abu, ben |

`CommonGivenNames` is a small, hand-picked, hard-coded set (documented as a
placeholder for real corpus-frequency weighting once a real imported list
exists to compute it from — not yet replaced).

Unmatched tokens are penalized **asymmetrically**, which is the single most
important scoring decision in the whole pipeline:

- A token present in the **input** but matched to nothing loses its entire
  weight (`UnmatchedInputPenalty = 1.0`) — the input containing something the
  candidate record can't account for is the more suspicious direction for a
  screening tool.
- A token present only in the **candidate** record (e.g. a middle name the
  caller didn't type) only costs a small flat deduction
  (`UnmatchedCandidatePenalty = 0.15`) — real screening input is very often
  just "first name, last name" even when the watchlist entry carries a full
  name, so this is common and expected rather than suspicious.

An optional `SecondarySignalBoost` (default `0.03` per matching signal) can
nudge the final score up slightly when the caller supplies a date of birth
or nationality that matches the candidate's recorded attributes — a small,
capped addition, not a replacement for name similarity.

### 7. `MatchExplainer` — never just a number

Every scored result carries a full, structured explanation: one entry per
matched token pair (the winning spelling on each side, their similarity, and
which rule produced the match — `"abd-prefix canonicalization"`,
`"definite article handling"`, `"arabic transliteration"`, `"exact match"`,
`"fuzzy match (jaro-winkler)"`, or `"connector word"`), plus one entry for
every token left unmatched on either side. This is the exact shape returned
by the API's screening endpoints — see the main `README.md`'s API reference.

## Worked examples (real, reproducible output)

These are actual outputs of `NameMatchEngine.Match`, run directly against the
compiled library — not hand-calculated or estimated.

**1. Alias match, via the vowel-fuzzed Jaro-Winkler**

```
Input:     "Mohamad Al Rashidi"
Candidate: "Mohammed Al-Rashidi"   (SYN-001's first alias)
Score: 1.0   IsMatch: true

  'mohamad' <-> 'mohamed'   similarity=1.0   rule=fuzzy match (jaro-winkler)
  'alrashidi' <-> 'alrashidi'  similarity=1.0   rule=definite article handling
```

`mohamad` and `mohamed` differ only in their fourth letter ('a' vs 'e') —
exactly the vowel-confusability pair this project's Jaro-Winkler treats as
equal, which is why the per-token similarity reads a clean 1.0 rather than
something in the 0.8-0.9 range a stock implementation would produce.

**2. "Abd-" compound and definite-article canonicalization together**

```
Input:     "Abdul Rahman Al-Qahtani"
Candidate: "عبدالرحمن القحطاني"   (SYN-003's Arabic-script primary name)
Score: 1.0   IsMatch: true

  'abdrahman' <-> 'abdrahman'   similarity=1.0   rule=abd-prefix canonicalization
  'alqahtani' <-> 'alqahtani'   similarity=1.0   rule=definite article handling
```

Both sides canonicalize down to the same two tokens before any similarity
scoring happens at all — "Abdul Rahman" and "عبدالرحمن" (which the curated
lexicon transliterates to `abdulrahman`/`abdalrahman`/`abdelrahman`/
`abdurrahman`) both reduce to `"abdrahman"` once `LatinNormalizer` strips
the glue infix, and "Al-Qahtani"/"القحطاني" both reduce to `"alqahtani"`.
This is also the pipeline's worst case for literal letter-for-letter
comparison: scoring the same input directly against the raw Arabic-derived
*generic-fallback* transliteration of a surname not in the curated lexicon
produces a noticeably lower per-token similarity (observed 0.86 for one such
pair in this project's own testing) — the curated-lexicon path is what
recovers the full 1.0 here.

**3. A missing middle name — the asymmetric-penalty case**

```
Input:     "Mohammed Al-Qahtani"
Candidate: "Mohammed Saeed Al-Qahtani"
Score: 0.9438   IsMatch: true (threshold 0.85)

  'mohamed' <-> 'mohamed'    similarity=1.0   rule=exact match
  'alqahtani' <-> 'alqahtani'  similarity=1.0   rule=definite article handling
  ''  <-> 'said'              similarity=0.0   rule=unmatched (candidate only)
```

The input omits the middle name "Saeed" entirely, but the score only drops
to 0.9438 rather than being penalized heavily, because an unmatched
candidate-only token costs just 15% of its weight — this is the documented
"missing middle name" behavior from `docs/DECISIONS.md`, and it still clears
the default 0.85 threshold. Reversing the direction (an input token the
candidate record has nothing to match) costs the full weight of that token
instead, by design — see the Scorer section above.

**4. Below threshold — an unrelated name**

```
Input:     "John Smith"
Candidate: "محمد الرشيدي"
Score: 0.5726   IsMatch: false (threshold 0.85)
```

Shown for contrast: a genuinely unrelated name still produces some residual
similarity (both names are two tokens of comparable length, and
Jaro-Winkler never returns exactly zero for any two non-empty strings with
at least one shared character), but it sits well clear of the match
threshold — the pipeline doesn't manufacture false confidence just because
two names happen to have the same number of tokens.

## See also

- [`docs/DECISIONS.md`](DECISIONS.md) — every design decision summarized
  above, with its full reasoning and trade-offs.
- [`tests/SanctionScreen.Matching.Tests/`](../tests/SanctionScreen.Matching.Tests/)
  — the 122 tests (including every mandatory Arabic test case) this pipeline
  is built against.
- The main [`README.md`](../README.md) — how this engine fits into the full
  API and database stack.
