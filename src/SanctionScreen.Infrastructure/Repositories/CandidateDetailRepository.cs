using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;
using SanctionScreen.Application.Abstractions;

namespace SanctionScreen.Infrastructure.Repositories;

/// <summary>
/// Thin Dapper wrapper around <c>usp_GetCandidateDetails</c>: given the
/// entity ids the phonetic-key lookup already found, fetches every alias
/// name and every attribute row for those entities in a single round trip
/// (one <c>dbo.EntityIdList</c> table-valued parameter, two result sets).
/// </summary>
public sealed class CandidateDetailRepository : ICandidateDetailRepository
{
    private readonly string _connectionString;

    public CandidateDetailRepository(string connectionString)
    {
        _connectionString = connectionString;
    }

    public async Task<IReadOnlyDictionary<long, CandidateDetail>> GetDetailsAsync(
        IEnumerable<long> entityIds, CancellationToken cancellationToken = default)
    {
        var table = new DataTable();
        table.Columns.Add("EntityId", typeof(long));
        var distinctIds = entityIds.Distinct().ToList();
        foreach (long id in distinctIds)
        {
            table.Rows.Add(id);
        }

        var result = new Dictionary<long, (List<string> Aliases, List<CandidateAttribute> Attributes)>();
        foreach (long id in distinctIds)
        {
            result[id] = (new List<string>(), new List<CandidateAttribute>());
        }

        if (distinctIds.Count == 0)
        {
            return ToCandidateDetails(result);
        }

        var parameters = new DynamicParameters();
        parameters.Add("EntityIds", table.AsTableValuedParameter("dbo.EntityIdList"));

        await using var connection = new SqlConnection(_connectionString);
        using SqlMapper.GridReader grid = await connection.QueryMultipleAsync(new CommandDefinition(
            "dbo.usp_GetCandidateDetails",
            parameters,
            commandType: CommandType.StoredProcedure,
            cancellationToken: cancellationToken));

        var aliasRows = await grid.ReadAsync<AliasRow>();
        foreach (AliasRow row in aliasRows)
        {
            result[row.EntityId].Aliases.Add(row.AliasName);
        }

        // Plain mutable row type, not a tuple/record bound through Dapper's
        // constructor-matching path: that path does not convert a SQL DATE
        // column into a DateOnly? property correctly (see CandidateEntity's
        // doc comment for the same issue, found and fixed in Phase 3) — the
        // property-setter path a plain settable class uses does.
        var attributeRows = await grid.ReadAsync<AttributeRow>();
        foreach (AttributeRow row in attributeRows)
        {
            result[row.EntityId].Attributes.Add(new CandidateAttribute(row.DateOfBirth, row.Nationality));
        }

        return ToCandidateDetails(result);
    }

    private static Dictionary<long, CandidateDetail> ToCandidateDetails(
        Dictionary<long, (List<string> Aliases, List<CandidateAttribute> Attributes)> raw)
    {
        return raw.ToDictionary(kvp => kvp.Key, kvp => new CandidateDetail(kvp.Value.Aliases, kvp.Value.Attributes));
    }

    private sealed class AliasRow
    {
        public long EntityId { get; set; }
        public string AliasName { get; set; } = string.Empty;
    }

    private sealed class AttributeRow
    {
        public long EntityId { get; set; }
        public DateOnly? DateOfBirth { get; set; }
        public string? Nationality { get; set; }
    }
}
