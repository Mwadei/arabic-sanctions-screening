using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;

namespace SanctionScreen.Infrastructure.Repositories;

/// <summary>
/// Thin Dapper wrapper around <c>usp_GetCandidatesByPhoneticKeys</c>: builds
/// the <c>dbo.PhoneticKeyList</c> table-valued parameter from a set of
/// phonetic keys (typically produced by running an incoming query name
/// through <see cref="SanctionScreen.Matching.NormalizedNameBuilder"/> and
/// <see cref="SanctionScreen.Matching.PhoneticKeyGenerator"/>, which the
/// Phase 4 application layer will own) and returns the candidate entities.
/// </summary>
public sealed class CandidateLookupRepository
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
        parameters.Add("MaxResults", maxResults);

        await using var connection = new SqlConnection(_connectionString);
        var rows = await connection.QueryAsync<CandidateEntity>(new CommandDefinition(
            "dbo.usp_GetCandidatesByPhoneticKeys",
            parameters,
            commandType: CommandType.StoredProcedure,
            cancellationToken: cancellationToken));

        return rows.ToList();
    }
}
