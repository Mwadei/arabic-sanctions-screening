using Dapper;
using Npgsql;
using SanctionScreen.Application.Abstractions;

namespace SanctionScreen.Infrastructure.Postgres.Repositories;

/// <summary>Records one screening call into <c>screening_audit</c>, returning the new row's id — the direct PostgreSQL equivalent of <c>usp_WriteScreeningAudit</c>, as a single parameterized <c>INSERT ... RETURNING id</c> rather than a stored procedure.</summary>
public sealed class ScreeningAuditRepository : IScreeningAuditRepository
{
    private readonly string _connectionString;

    public ScreeningAuditRepository(string connectionString)
    {
        _connectionString = connectionString;
    }

    public async Task<long> WriteAsync(
        string? queryName, double thresholdUsed, int resultCount, double? topScore, int durationMs,
        CancellationToken cancellationToken = default)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        return await connection.ExecuteScalarAsync<long>(new CommandDefinition(
            """
            INSERT INTO screening_audit (requested_at_utc, query_name, threshold_used, result_count, top_score, duration_ms)
            VALUES (now(), @QueryName, @ThresholdUsed, @ResultCount, @TopScore, @DurationMs)
            RETURNING id;
            """,
            new
            {
                QueryName = queryName,
                ThresholdUsed = thresholdUsed,
                ResultCount = resultCount,
                TopScore = topScore,
                DurationMs = durationMs,
            },
            cancellationToken: cancellationToken));
    }
}
