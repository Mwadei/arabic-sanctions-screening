using BenchmarkDotNet.Running;

// Runs both benchmark suites every invocation (no interactive menu, so this
// behaves predictably in a non-interactive shell): the pure in-memory
// matching engine cost, and a full screening call against the real,
// OFAC-scale database. Requires the docker-compose SQL Server container
// (docker compose up -d sql-server) to be running and already holding the
// real OFAC-SDN import for ScreeningBenchmarks — see docs/PLAN.md. Must be
// run in Release configuration (dotnet run -c Release), which BenchmarkDotNet
// itself enforces.
BenchmarkRunner.Run<SanctionScreen.Benchmarks.MatchingEngineBenchmarks>();
BenchmarkRunner.Run<SanctionScreen.Benchmarks.ScreeningBenchmarks>();
