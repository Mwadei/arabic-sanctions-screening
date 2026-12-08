using System.Data;
using Microsoft.Data.SqlClient;

namespace SanctionScreen.Infrastructure;

/// <summary>
/// Creates <see cref="SqlConnection"/>s from a single configured connection
/// string. A thin wrapper rather than nothing at all so every other class in
/// this project (migration runner, importer, repositories) depends on this
/// one small interface instead of reading configuration itself.
/// </summary>
public interface ISqlConnectionFactory
{
    IDbConnection CreateConnection();
}

public sealed class SqlConnectionFactory : ISqlConnectionFactory
{
    private readonly string _connectionString;

    public SqlConnectionFactory(string connectionString)
    {
        _connectionString = connectionString;
    }

    public IDbConnection CreateConnection() => new SqlConnection(_connectionString);
}
