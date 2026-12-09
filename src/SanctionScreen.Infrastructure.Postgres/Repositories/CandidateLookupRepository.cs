using Dapper;
using Npgsql;
using SanctionScreen.Application.Abstractions;

namespace SanctionScreen.Infrastructure.Postgres.Repositories;

/// <summary>
/// Thin Dapper wrapper around the <c>get_candidates_by_phonetic_keys</c>
/// PostgreSQL function (see database/migrations-postgres/003_create_functions.sql):
/// passes the phonetic keys as a plain <c>text[]</c> parameter — PostgreSQL
/// has no table-valued-parameter equivalent, so there is no
/// <c>dbo.PhoneticKeyList</c>-style type to build here (see docs/DECISIONS.md
/// "No TVPs" entry) — and returns the candidate entities.
///
/// <paramref name="maxResults"/> on <see cref="GetCandidatesAsync"/> applies
/// PER requested phonetic key, not globally across all of them combined —
/// the PostgreSQL function bakes in the same fix SQL Server's migration 005
/// added after the fact (see that migration's comment, and
/// 003_create_functions.sql's own comment, for the full story), since this
/// is a brand-new schema with no previously-deployed Postgres database
/// carrying the old, buggy global-cap behavior to preserve compatibility
/// with.
/// </summary>
public sealed class CandidateLookupRepository : ICandidateLookupRepository
{
    private readonly string _connectionString;

    public CandidateLookupRepository(string connectionString)
    {
        _connectionString = connectionString;
    }

    public async Task<IReadOnlyList<CandidateMatch>> GetCandidatesAsync(
        IEnumerable<string> phoneticKeys, int maxResults = 200, CancellationToken cancellationToken = default)
    {
        string[] keys = phoneticKeys.Distinct().ToArray();

        await using var connection = new NpgsqlConnection(_connectionString);
        var rows = await connection.QueryAsync<CandidateRow>(new CommandDefinition(
            """SELECT * FROM get_candidates_by_phonetic_keys(@PhoneticKeys, @MaxResultsPerKey)""",
            new { PhoneticKeys = keys, MaxResultsPerKey = maxResults },
            cancellationToken: cancellationToken));

        return rows
            .Select(row => new CandidateMatch(
                row.Id, row.SourceList, row.SourceId, row.EntityType, row.PrimaryName,
                row.Programs, row.Remarks, row.ListedDate, row.UpdatedDate))
            .ToList();
    }

    /// <summary>
    /// One row returned by <c>get_candidates_by_phonetic_keys</c>. A plain
    /// mutable class with a parameterless constructor, not a positional
    /// record — kept consistent with
    /// <c>SanctionScreen.Infrastructure.Repositories.CandidateEntity</c>'s own
    /// documented reasoning (Dapper's property-setter materialization path is
    /// the one proven, by that class's own history, to bridge a SQL DATE-like
    /// column into a nullable <see cref="DateOnly"/> property without issue),
    /// even though Npgsql's native <see cref="DateOnly"/> mapping for
    /// PostgreSQL's <c>date</c> type means this class's own constructor-
    /// matching path may well not have the same failure mode — this wasn't
    /// re-verified independently given the zero cost of keeping the same
    /// proven-safe shape on both providers (see docs/DECISIONS.md).
    /// </summary>
    private sealed class CandidateRow
    {
        public long Id { get; set; }
        public string SourceList { get; set; } = string.Empty;
        public string SourceId { get; set; } = string.Empty;
        public string EntityType { get; set; } = string.Empty;
        public string PrimaryName { get; set; } = string.Empty;
        public string? Programs { get; set; }
        public string? Remarks { get; set; }
        public DateOnly? ListedDate { get; set; }
        public DateOnly? UpdatedDate { get; set; }
    }
}
