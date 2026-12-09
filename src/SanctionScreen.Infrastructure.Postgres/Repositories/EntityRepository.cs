using Dapper;
using Npgsql;
using SanctionScreen.Application.Abstractions;

namespace SanctionScreen.Infrastructure.Postgres.Repositories;

/// <summary>
/// Thin Dapper wrapper backing <c>GET /api/v1/entities/{id}</c>: core entity
/// fields plus all of its aliases and attributes. Three sequential queries
/// over one connection, rather than the SQL Server repository's single
/// <c>usp_GetEntityDetail</c> round trip (three result sets from one stored
/// procedure call, via Dapper's <c>QueryMultipleAsync</c>): PostgreSQL has no
/// multiple-result-set-from-one-call concept the way a SQL Server stored
/// procedure does, and this endpoint is not the hot path this project's own
/// benchmark/roadmap flags for round-trip-count optimization (screening is —
/// see README's Performance/Limitations sections) — see docs/DECISIONS.md
/// for why this simplification was an acceptable, deliberate trade-off here
/// rather than something worth a PostgreSQL function just to preserve an
/// exact round-trip count.
/// </summary>
public sealed class EntityRepository : IEntityRepository
{
    private readonly string _connectionString;

    public EntityRepository(string connectionString)
    {
        _connectionString = connectionString;
    }

    public async Task<EntityDetail?> GetByIdAsync(long id, CancellationToken cancellationToken = default)
    {
        await using var connection = new NpgsqlConnection(_connectionString);

        EntityCoreRow? core = await connection.QuerySingleOrDefaultAsync<EntityCoreRow>(new CommandDefinition(
            """
            SELECT id AS "Id", source_list AS "SourceList", source_id AS "SourceId", entity_type AS "EntityType",
                   primary_name AS "PrimaryName", programs AS "Programs", remarks AS "Remarks",
                   listed_date AS "ListedDate", updated_date AS "UpdatedDate"
            FROM sanctioned_entity
            WHERE id = @EntityId
            """,
            new { EntityId = id },
            cancellationToken: cancellationToken));

        if (core is null)
        {
            return null;
        }

        var aliases = (await connection.QueryAsync<EntityAliasDetail>(new CommandDefinition(
            """
            SELECT id AS "Id", alias_name AS "AliasName", alias_type AS "AliasType"
            FROM entity_alias
            WHERE entity_id = @EntityId
            ORDER BY id
            """,
            new { EntityId = id },
            cancellationToken: cancellationToken))).ToList();

        var attributes = (await connection.QueryAsync<AttributeRow>(new CommandDefinition(
            """
            SELECT date_of_birth AS "DateOfBirth", nationality AS "Nationality", place_of_birth AS "PlaceOfBirth"
            FROM entity_attribute
            WHERE entity_id = @EntityId
            ORDER BY id
            """,
            new { EntityId = id },
            cancellationToken: cancellationToken)))
            .Select(row => new EntityAttributeDetail(row.DateOfBirth, row.Nationality, row.PlaceOfBirth))
            .ToList();

        return new EntityDetail(
            core.Id, core.SourceList, core.SourceId, core.EntityType, core.PrimaryName,
            core.Programs, core.Remarks, core.ListedDate, core.UpdatedDate,
            aliases, attributes);
    }

    /// <summary>Plain mutable class — see <c>CandidateLookupRepository.CandidateRow</c>'s doc comment for why this shape is kept consistent with the SQL Server repositories.</summary>
    private sealed class EntityCoreRow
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

    private sealed class AttributeRow
    {
        public DateOnly? DateOfBirth { get; set; }
        public string? Nationality { get; set; }
        public string? PlaceOfBirth { get; set; }
    }
}
