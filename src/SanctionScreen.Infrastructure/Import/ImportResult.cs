namespace SanctionScreen.Infrastructure.Import;

/// <summary>Outcome of one <see cref="ListImporter.ImportAsync"/> call.</summary>
public sealed record ImportResult(long ImportRunId, string SourceList, int EntityCount, int AliasCount, int TokenCount);
