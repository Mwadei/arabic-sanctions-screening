using Dapper;
using Npgsql;
using SanctionScreen.Application.Abstractions;

namespace SanctionScreen.Infrastructure.Postgres.Repositories;

/// <summary>
/// Given the entity ids the phonetic-key lookup already found, fetches every
/// alias name and every attribute row for those entities. PostgreSQL has no
/// table-valued-parameter equivalent of SQL Server's <c>dbo.EntityIdList</c>
/// (see docs/DECISIONS.md "No TVPs" entry), so the entity id set is passed as
/// a plain <c>bigint[]</c> array parameter and matched with
/// <c>= ANY(@EntityIds)</c> instead — two queries over one connection rather
/// than one <c>usp_GetCandidateDetails</c> call's two result sets (see
/// <c>EntityRepository</c>'s doc comment for why this project accepts that
/// trade-off on the PostgreSQL path).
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
        long[] distinctIds = entityIds.Distinct().ToArray();

        var result = new Dictionary<long, (List<string> Aliases, List<CandidateAttribute> Attributes)>();
        foreach (long id in distinctIds)
        {
            result[id] = (new List<string>(), new List<CandidateAttribute>());
        }

        if (distinctIds.Length == 0)
        {
            return ToCandidateDetails(result);
        }

        await using var connection = new NpgsqlConnection(_connectionString);

        var aliasRows = await connection.QueryAsync<AliasRow>(new CommandDefinition(
            """
            SELECT entity_id AS "EntityId", alias_name AS "AliasName"
            FROM entity_alias
            WHERE entity_id = ANY(@EntityIds)
            ORDER BY entity_id, id
            """,
            new { EntityIds = distinctIds },
            cancellationToken: cancellationToken));
        foreach (AliasRow row in aliasRows)
        {
            result[row.EntityId].Aliases.Add(row.AliasName);
        }

        var attributeRows = await connection.QueryAsync<AttributeRow>(new CommandDefinition(
            """
            SELECT entity_id AS "EntityId", date_of_birth AS "DateOfBirth", nationality AS "Nationality"
            FROM entity_attribute
            WHERE entity_id = ANY(@EntityIds)
            ORDER BY entity_id, id
            """,
            new { EntityIds = distinctIds },
            cancellationToken: cancellationToken));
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
