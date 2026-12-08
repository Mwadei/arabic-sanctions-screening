using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace SanctionScreen.Api.HealthChecks;

/// <summary>
/// Backs <c>GET /health</c>'s database component: opens a connection and
/// runs <c>SELECT 1</c>. Lives in the Api project (not Infrastructure) purely
/// because <c>IHealthCheck</c> itself is an ASP.NET Core type that a plain
/// class library shouldn't need to reference — <c>Microsoft.Data.SqlClient</c>
/// is already available here transitively via Infrastructure, so no new
/// package is needed either way.
/// </summary>
public sealed class SqlServerHealthCheck : IHealthCheck
{
    private readonly string _connectionString;

    public SqlServerHealthCheck(string connectionString)
    {
        _connectionString = connectionString;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(_connectionString))
        {
            return HealthCheckResult.Unhealthy("No database connection string is configured.");
        }

        try
        {
            await using var connection = new SqlConnection(_connectionString);
            await connection.OpenAsync(cancellationToken);

            await using var command = new SqlCommand("SELECT 1", connection);
            await command.ExecuteScalarAsync(cancellationToken);

            return HealthCheckResult.Healthy("Database reachable.");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("Database unreachable.", ex);
        }
    }
}
