using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;
using SanctionScreen.Application.Abstractions;

namespace SanctionScreen.Infrastructure.Repositories;

/// <summary>Thin Dapper wrapper around <c>usp_GetEntityDetail</c>: core entity fields plus all of its aliases and attributes, for <c>GET /api/v1/entities/{id}</c>.</summary>
public sealed class EntityRepository : IEntityRepository
{
    private readonly string _connectionString;

    public EntityRepository(string connectionString)
    {
        _connectionString = connectionString;
    }

    public async Task<EntityDetail?> GetByIdAsync(long id, CancellationToken cancellationToken = default)
    {
        await using var connection = new SqlConnection(_connectionString);
        using SqlMapper.GridReader grid = await connection.QueryMultipleAsync(new CommandDefinition(
            "dbo.usp_GetEntityDetail",
            new { EntityId = id },
            commandType: CommandType.StoredProcedure,
            cancellationToken: cancellationToken));

        EntityCoreRow? core = await grid.ReadSingleOrDefaultAsync<EntityCoreRow>();
        if (core is null)
        {
            // Still need to drain the remaining result sets before the
            // connection closes, even though there is nothing to do with them.
            await grid.ReadAsync<EntityAliasDetail>();
            await grid.ReadAsync<AttributeRow>();
            return null;
        }

        // EntityAliasDetail has no DateOnly fields, so Dapper's record
        // constructor-matching binds it directly without issue.
        var aliases = (await grid.ReadAsync<EntityAliasDetail>()).ToList();

        // EntityAttributeDetail does carry a DateOnly? field, which Dapper's
        // constructor-matching path cannot bind from a SQL DATE column (the
        // same documented issue CandidateEntity works around — see that
        // class's doc comment) — read into a plain mutable row type instead
        // and map to the record afterward.
        var attributes = (await grid.ReadAsync<AttributeRow>())
            .Select(row => new EntityAttributeDetail(row.DateOfBirth, row.Nationality, row.PlaceOfBirth))
            .ToList();

        return new EntityDetail(
            core.Id, core.SourceList, core.SourceId, core.EntityType, core.PrimaryName,
            core.Programs, core.Remarks, core.ListedDate, core.UpdatedDate,
            aliases, attributes);
    }

    /// <summary>
    /// Plain mutable class, not a positional record, for the same reason
    /// <c>CandidateEntity</c> is one: Dapper's property-setter materialization
    /// path handles the DATE-&gt;DateOnly conversion that its constructor-matching
    /// path does not (see that class's doc comment).
    /// </summary>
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
