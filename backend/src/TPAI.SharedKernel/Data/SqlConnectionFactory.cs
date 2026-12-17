using Microsoft.Data.SqlClient;

namespace TPAI.SharedKernel.Data;

public sealed class SqlConnectionFactory(string connectionString)
{
    public string ConnectionString => connectionString;

    public SqlConnection CreateConnection() => new(connectionString);

    public async Task<SqlConnection> OpenConnectionAsync(CancellationToken cancellationToken = default)
    {
        var connection = CreateConnection();
        try
        {
            await connection.OpenAsync(cancellationToken);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }
}
