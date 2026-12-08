namespace SanctionScreen.Application.Abstractions;

/// <summary>One entity's biographical attribute row (every field optional, as in the database).</summary>
public sealed record CandidateAttribute(DateOnly? DateOfBirth, string? Nationality);

/// <summary>
/// Every alias name and every attribute row for one candidate entity — what
/// the screening pipeline needs beyond the bare candidate record returned by
/// <see cref="ICandidateLookupRepository"/>: the matching engine scores the
/// input against the primary name AND every alias (the best-matching
/// spelling is often an alias, not the primary name), and the optional
/// secondary-signal boost needs a candidate's attributes to compare against
/// the request's own date-of-birth/nationality fields.
/// </summary>
public sealed record CandidateDetail(IReadOnlyList<string> AliasNames, IReadOnlyList<CandidateAttribute> Attributes);

/// <summary>
/// Batch-fetches alias/attribute detail for a set of candidate entities (one
/// round trip for the whole candidate pool, not one per entity) — see
/// <c>usp_GetCandidateDetails</c>.
/// </summary>
public interface ICandidateDetailRepository
{
    Task<IReadOnlyDictionary<long, CandidateDetail>> GetDetailsAsync(
        IEnumerable<long> entityIds, CancellationToken cancellationToken = default);
}
