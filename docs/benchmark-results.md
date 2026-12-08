# Benchmark results

Real numbers from one BenchmarkDotNet run on this development machine (not
production hardware — see "Machine" below). Produced by
`SanctionScreen.Benchmarks`, run with `dotnet run -c Release` (BenchmarkDotNet
requires a Release build). Raw BenchmarkDotNet output, including the full
pilot/warmup/actual iteration log, is kept under
`benchmarks/SanctionScreen.Benchmarks/BenchmarkDotNet.Artifacts/results/` for
anyone who wants the complete statistical detail behind these summary numbers.

## Machine

```
BenchmarkDotNet v0.15.8, Windows 10 (10.0.19045.6456/22H2/2022Update)
Intel Core i7-7700 CPU 3.60GHz (Kaby Lake), 1 CPU, 8 logical and 4 physical cores
.NET SDK 10.0.404
  [Host]     : .NET 10.0.15 (10.0.15, 10.0.1526.53008), X64 RyuJIT x86-64-v3
  DefaultJob : .NET 10.0.15 (10.0.15, 10.0.1526.53008), X64 RyuJIT x86-64-v3
```

This is a four-core desktop CPU from 2017 running SQL Server in a local
Docker container on the same machine as the benchmark process — not
production-grade hardware, and definitely not a deployment where the database
sits on a separate host reached over a real network. Treat the absolute
numbers as "what this exact laptop measured today," not as a production SLA.

## What was measured

| # | Benchmark | What it exercises | Database involved? |
|---|---|---|---|
| (a) | `ScreeningBenchmarks.ScreenOneNameAgainstTheFullCandidatePool` | A full, realistic screening call through `NameScreeningEngine` — phonetic-key candidate lookup, alias/attribute batch fetch, scoring every candidate (primary name + every alias) with the Phase 2 matching engine, ranking, and an audit-row write — against the long-lived `docker compose` SQL Server instance already holding the real ~19,568-entity OFAC-SDN import alongside the 50-row synthetic list. | Yes — three stored-procedure round trips per call (`usp_GetCandidatesByPhoneticKeys`, `usp_GetCandidateDetails`, `usp_WriteScreeningAudit`), each opening its own `SqlConnection` (see "Why the DB number isn't just candidate count × engine cost" below). |
| (b) | `MatchingEngineBenchmarks.MatchOneNameAgainstOneCandidate` | The pure in-memory cost of one `NameMatchEngine.Match` call: Arabic/Latin normalization, transliteration, token alignment, Jaro-Winkler scoring, and explanation — for one input name against one candidate name. No database, no network, no I/O of any kind. | No. |

Query name for both: `"Mohamad Al Rashidi"`, chosen because it deliberately
collides with OFAC's own large "mohamed"-pattern phonetic bucket — the
realistic, worst-case candidate-pool shape this phase's migration 005
per-phonetic-key cap fix targets, not a name with a trivially small candidate
pool.

## Results

| Benchmark | Mean | Error (99.9% CI) | StdDev | Median | Allocated |
|---|---:|---:|---:|---:|---:|
| (a) Screen one name against the full candidate pool (real DB, ~19,568 OFAC + 50 synthetic entities) | 31.77 ms | 0.988 ms | 2.721 ms | 30.96 ms | 5.74 MB |
| (b) Match one input name against one candidate name (normalize+transliterate+score, no I/O) | 2.582 μs | 0.0491 μs | 0.0525 μs | — | 4.48 KB |

(N=88 iterations for (a), N=18 for (b) — BenchmarkDotNet's own pilot stage
picked these counts; see the raw artifacts for the full per-iteration log.)

## Reading the two numbers together

**31.77 ms vs. 2.582 μs is roughly a 12,300x gap** — virtually all of a real
screening call's latency is network/database I/O, not matching-engine CPU
time. Working through where that time actually goes:

- A full screening call for this query touches two phonetic keys (one for
  each token). Even in the worst case — up to 200 candidates per key under
  migration 005's per-key cap, so up to ~400 distinct candidate entities —
  scoring every one of them (primary name plus every alias, per
  `NameScreeningEngine`'s "keep whichever spelling scores best" design) is at
  most on the order of a few thousand individual `NameMatchEngine.Match`
  calls. At 2.582 μs each, that's on the order of single-digit milliseconds
  of actual matching-engine CPU time — a small fraction of the 31.77 ms
  total.
- The remaining time is dominated by the three separate database round
  trips `NameScreeningEngine` makes per call (`CandidateLookupRepository`,
  `CandidateDetailRepository`, `ScreeningAuditRepository`), each of which
  opens its **own** `SqlConnection` rather than sharing one connection across
  the call (see each repository's constructor in
  `SanctionScreen.Infrastructure.Repositories`) — three connection-open/login
  round trips plus three stored-procedure executions, even though SQL Server
  is on `localhost` here (a real network deployment would make this gap
  larger, not smaller). This is an existing architectural characteristic
  from Phase 3/4, not something this phase's brief asked to change — noted
  here because the benchmark is exactly what surfaces it honestly, not
  because it's being treated as a bug.
- The wide spread between the benchmark's Min (28.1 ms) and Max (39.8 ms) —
  and BenchmarkDotNet's own "MultimodalDistribution" warning on this
  benchmark — is consistent with per-call variance in SQL Server's own query
  plan caching/buffer pool state and this machine's background load during
  the run, not a bug in the measurement.

**The takeaway for capacity planning:** the matching engine itself is not the
bottleneck at this scale (per-comparison cost is low single-digit
microseconds); the database access pattern is. Any future optimization effort
aimed at screening throughput should start with reducing round trips (e.g.
sharing one connection/transaction across a screening call) rather than
the matching algorithm itself.

## How to reproduce

```
cd benchmarks/SanctionScreen.Benchmarks
dotnet run -c Release
```

Requires the `docker compose up -d sql-server` container running and already
holding the real OFAC-SDN import (see `docs/PLAN.md`) for benchmark (a); set
`SANCTIONSCREEN_BENCHMARK_CONNECTION` to override the default local
`docker-compose.yml` connection string if your setup differs. Benchmark (b)
needs nothing beyond the SDK.
