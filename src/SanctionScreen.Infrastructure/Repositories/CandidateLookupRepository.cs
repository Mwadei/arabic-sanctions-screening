using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;
using SanctionScreen.Application.Abstractions;

namespace SanctionScreen.Infrastructure.Repositories;

/// <summary>
/// Thin Dapper wrapper around <c>usp_GetCandidatesByPhoneticKeys</c>: builds
/// the <c>dbo.PhoneticKeyList</c> table-valued parameter from a set of
/// phonetic keys (typically produced by running an incoming query name
/// through <see cref="SanctionScreen.Matching.NormalizedNameBuilder"/> and
/// <see cref="SanctionScreen.Matching.PhoneticKeyGenerator"/>) and returns the
/// candidate entities. Also implements Phase 4's
/// <see cref="ICandidateLookupRepository"/> via an explicit interface member
/// (see <see cref="GetCandidatesForScreeningAsync"/>) rather than changing
/// <see cref="GetCandidatesAsync"/> itself, so <c>SanctionScreen.Infrastructure.Tests</c>'
/// existing Phase 3 calls (which expect the original <see cref="CandidateEntity"/>
/// return shape) keep working unmodified.
/// </summary>
/// <remarks>
/// <paramref name="maxResults"/> on <see cref="GetCandidatesAsync"/> is kept as
/// the public parameter name for source compatibility, but as of migration
/// 005 it is passed through to the stored procedure's renamed
/// <c>@MaxResultsPerKey</c> parameter: the cap now applies PER requested
/// phonetic key, not globally across all of them combined — see
/// 005_fix_candidate_lookup_per_key_cap.sql and docs/DECISIONS.md for why.
/// </remarks>
public sealed class CandidateLookupRepository : ICandidateLookupRepository
{
    private readonly string _connectionString;

    public CandidateLookupRepository(string connectionString)
    {
        _connectionString = connectionString;
    }

    public async Task<IReadOnlyList<CandidateEntity>> GetCandidatesAsync(
        IEnumerable<string> phoneticKeys, int maxResults = 200, CancellationToken cancellationToken = default)
    {
        var table = new DataTable();
        table.Columns.Add("PhoneticKey", typeof(string));
        foreach (string key in phoneticKeys.Distinct())
        {
            table.Rows.Add(key);
        }

        var parameters = new DynamicParameters();
        parameters.Add("PhoneticKeys", table.AsTableValuedParameter("dbo.PhoneticKeyList"));
        parameters.Add("MaxResultsPerKey", maxResults);

        await using var connection = new SqlConnection(_connectionString);
        var rows = await connection.QueryAsync<CandidateEntity>(new CommandDefinition(
            "dbo.usp_GetCandidatesByPhoneticKeys",
            parameters,
            commandType: CommandType.StoredProcedure,
            cancellationToken: cancellationToken));

        return rows.ToList();
    }

    /// <summary>Explicit <see cref="ICandidateLookupRepository"/> implementation: maps <see cref="CandidateEntity"/> rows into Application's own <see cref="CandidateMatch"/> DTO.</summary>
    async Task<IReadOnlyList<CandidateMatch>> ICandidateLookupRepository.GetCandidatesAsync(
        IEnumerable<string> phoneticKeys, int maxResults, CancellationToken cancellationToken)
    {
        IReadOnlyList<CandidateEntity> rows = await GetCandidatesAsync(phoneticKeys, maxResults, cancellationToken);
        return rows
            .Select(row => new CandidateMatch(
                row.Id, row.SourceList, row.SourceId, row.EntityType, row.PrimaryName,
                row.Programs, row.Remarks, row.ListedDate, row.UpdatedDate))
            .ToList();
    }
}
