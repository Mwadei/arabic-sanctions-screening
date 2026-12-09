using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;

namespace SanctionScreen.Api.HealthChecks;

/// <summary>
/// Backs <c>GET /health</c>'s database component when <c>Database:Provider</c>
/// is <c>Postgres</c> — opens a connection and runs <c>SELECT 1</c>, exactly
/// like <see cref="SqlServerHealthCheck"/> does for the default SQL Server
/// path. See <c>Program.cs</c> for how the two are selected between: the
/// health check registration itself resolves <c>Database:Provider</c> lazily
/// (at the point something actually asks DI for the registered <c>IHealthCheck</c>),
/// the same timing discipline every other provider-switched registration in
/// this project already follows — see docs/DECISIONS.md.
/// </summary>
public sealed class PostgresHealthCheck : IHealthCheck
{
    private readonly string _connectionString;

    public PostgresHealthCheck(string connectionString)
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
            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.OpenAsync(cancellationToken);

            await using var command = new NpgsqlCommand("SELECT 1", connection);
            await command.ExecuteScalarAsync(cancellationToken);

            return HealthCheckResult.Healthy("Database reachable.");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("Database unreachable.", ex);
        }
    }
}
