namespace SanctionScreen.Application.Abstractions;

/// <summary>
/// One sanctions-list entity worth scoring against an input name — the
/// candidate pool returned by a phonetic-key lookup, before the matching
/// engine scores each one. Mirrors (but is independent of)
/// <c>SanctionScreen.Infrastructure.Repositories.CandidateEntity</c>:
/// Application cannot reference Infrastructure (Infrastructure already
/// references Application, so the dependency only goes one way — see
/// docs/DECISIONS.md), so this is Application's own copy of that shape.
/// <see cref="EntityType"/> is kept as the raw string from the database
/// (e.g. "Person") rather than parsed into <c>SanctionScreen.Domain.Entities.EntityKind</c>
/// here, matching the Infrastructure DTO's own documented reasoning for
/// avoiding enum-mapping assumptions at the Dapper boundary.
/// </summary>
public sealed record CandidateMatch(
    long Id,
    string SourceList,
    string SourceId,
    string EntityType,
    string PrimaryName,
    string? Programs,
    string? Remarks,
    DateOnly? ListedDate,
    DateOnly? UpdatedDate);

/// <summary>
/// Finds candidate entities worth scoring, via the phonetic-key index built
/// during list import (see <c>usp_GetCandidatesByPhoneticKeys</c>). A cheap
/// pre-filter only — never the final match decision.
/// </summary>
public interface ICandidateLookupRepository
{
    Task<IReadOnlyList<CandidateMatch>> GetCandidatesAsync(
        IEnumerable<string> phoneticKeys, int maxResults, CancellationToken cancellationToken = default);
}
