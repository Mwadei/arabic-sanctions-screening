using Dapper;
using Npgsql;
using SanctionScreen.Application.Abstractions;

namespace SanctionScreen.Infrastructure.Postgres.Repositories;

/// <summary>The most recent import run per source list, backing <c>GET /api/v1/lists/status</c> — same <c>ROW_NUMBER() OVER (PARTITION BY ...)</c> shape as <c>usp_GetListStatus</c>, issued as a plain parameterized query rather than a stored procedure (see <c>EntityRepository</c>'s doc comment for why this project's PostgreSQL path only wraps the genuinely multi-step queries in functions).</summary>
public sealed class ListStatusRepository : IListStatusRepository
{
    private readonly string _connectionString;

    public ListStatusRepository(string connectionString)
    {
        _connectionString = connectionString;
    }

    public async Task<IReadOnlyList<ListStatusEntry>> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        var rows = await connection.QueryAsync<ListStatusEntry>(new CommandDefinition(
            """
            SELECT source_list AS "SourceList", status AS "Status", record_count AS "RecordCount",
                   started_at_utc AS "StartedAtUtc", finished_at_utc AS "FinishedAtUtc"
            FROM (
                SELECT
                    source_list, status, record_count, started_at_utc, finished_at_utc,
                    ROW_NUMBER() OVER (PARTITION BY source_list ORDER BY started_at_utc DESC) AS row_num
                FROM list_import_run
            ) AS ranked
            WHERE row_num = 1
            ORDER BY source_list;
            """,
            cancellationToken: cancellationToken));

        return rows.ToList();
    }
}
