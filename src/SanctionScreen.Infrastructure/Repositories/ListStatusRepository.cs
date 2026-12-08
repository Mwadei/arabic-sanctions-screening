using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;
using SanctionScreen.Application.Abstractions;

namespace SanctionScreen.Infrastructure.Repositories;

/// <summary>Thin Dapper wrapper around <c>usp_GetListStatus</c>: the latest import run per source list, for <c>GET /api/v1/lists/status</c>.</summary>
public sealed class ListStatusRepository : IListStatusRepository
{
    private readonly string _connectionString;

    public ListStatusRepository(string connectionString)
    {
        _connectionString = connectionString;
    }

    public async Task<IReadOnlyList<ListStatusEntry>> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = new SqlConnection(_connectionString);
        var rows = await connection.QueryAsync<ListStatusEntry>(new CommandDefinition(
            "dbo.usp_GetListStatus",
            commandType: CommandType.StoredProcedure,
            cancellationToken: cancellationToken));

        return rows.ToList();
    }
}
