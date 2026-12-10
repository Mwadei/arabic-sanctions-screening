using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;
using SanctionScreen.Application.Abstractions;

namespace SanctionScreen.Infrastructure.Repositories;

/// <summary>Thin Dapper wrapper around <c>usp_WriteScreeningAudit</c>; also implements <see cref="IScreeningAuditRepository"/> directly (the signature already matched exactly, so no adapter is needed).</summary>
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
        await using var connection = new SqlConnection(_connectionString);
        return await connection.ExecuteScalarAsync<long>(new CommandDefinition(
            "dbo.usp_WriteScreeningAudit",
            new
            {
                QueryName = queryName,
                ThresholdUsed = thresholdUsed,
                ResultCount = resultCount,
                TopScore = topScore,
                DurationMs = durationMs,
            },
            commandType: CommandType.StoredProcedure,
            cancellationToken: cancellationToken));
    }
}
