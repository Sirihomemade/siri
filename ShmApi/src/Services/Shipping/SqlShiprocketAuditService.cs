using Microsoft.Data.SqlClient;

namespace ShmApi.Services;

public sealed class SqlShiprocketAuditService : IShiprocketAuditService
{
    private readonly string? _connectionString;
    private readonly ILogger<SqlShiprocketAuditService> _logger;

    public SqlShiprocketAuditService(
        IConfiguration configuration,
        ILogger<SqlShiprocketAuditService> logger)
    {
        _connectionString = configuration.GetConnectionString("ApplicationDatabase")
            ?? configuration.GetConnectionString("ShiprocketDatabase")
            ?? configuration["SHIPROCKET_SQL_CONNECTION_STRING"];
        _logger = logger;
    }

    public async Task<long> BeginCallAsync(
        string categoryKey,
        string operationName,
        string method,
        string route,
        CancellationToken cancellationToken)
    {
        var connectionString = GetConnectionString();
        const string sql = """
            INSERT INTO dbo.ShiprocketApiCalls
                (CategoryKey, OperationName, HttpMethod, UpstreamRoute)
            OUTPUT INSERTED.ApiCallId
            VALUES
                (@CategoryKey, @OperationName, @HttpMethod, @UpstreamRoute);
            """;

        try
        {
            await using var connection = new SqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken);
            await using var command = new SqlCommand(sql, connection);
            command.Parameters.AddWithValue("@CategoryKey", categoryKey);
            command.Parameters.AddWithValue("@OperationName", operationName);
            command.Parameters.AddWithValue("@HttpMethod", method);
            command.Parameters.AddWithValue("@UpstreamRoute", route);
            return Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken),
                System.Globalization.CultureInfo.InvariantCulture);
        }
        catch (SqlException exception)
        {
            _logger.LogError(exception, "Could not create Shiprocket API audit record.");
            throw new ShiprocketDatabaseException(
                "Shiprocket SQL Server persistence is unavailable or its schema is not installed.", exception);
        }
    }

    public Task CompleteCallAsync(
        long apiCallId,
        int statusCode,
        long durationMilliseconds,
        CancellationToken cancellationToken) =>
        UpdateCallAsync(
            apiCallId,
            statusCode,
            durationMilliseconds,
            errorCode: null,
            cancellationToken);

    public Task FailCallAsync(
        long apiCallId,
        string errorCode,
        long durationMilliseconds,
        CancellationToken cancellationToken) =>
        UpdateCallAsync(
            apiCallId,
            statusCode: null,
            durationMilliseconds,
            errorCode,
            cancellationToken);

    private async Task UpdateCallAsync(
        long apiCallId,
        int? statusCode,
        long durationMilliseconds,
        string? errorCode,
        CancellationToken cancellationToken)
    {
        var connectionString = GetConnectionString();
        const string sql = """
            UPDATE dbo.ShiprocketApiCalls
            SET CompletedAtUtc = SYSUTCDATETIME(),
                HttpStatusCode = @HttpStatusCode,
                DurationMilliseconds = @DurationMilliseconds,
                ErrorCode = @ErrorCode
            WHERE ApiCallId = @ApiCallId;
            """;

        try
        {
            await using var connection = new SqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken);
            await using var command = new SqlCommand(sql, connection);
            command.Parameters.AddWithValue("@ApiCallId", apiCallId);
            command.Parameters.AddWithValue("@HttpStatusCode", (object?)statusCode ?? DBNull.Value);
            command.Parameters.AddWithValue("@DurationMilliseconds", durationMilliseconds);
            command.Parameters.AddWithValue("@ErrorCode", (object?)errorCode ?? DBNull.Value);
            var affectedRows = await command.ExecuteNonQueryAsync(cancellationToken);
            if (affectedRows != 1)
            {
                throw new ShiprocketDatabaseException(
                    $"Shiprocket API audit record {apiCallId} was not found.");
            }
        }
        catch (SqlException exception)
        {
            _logger.LogError(exception, "Could not complete Shiprocket API audit record {ApiCallId}.", apiCallId);
            throw new ShiprocketDatabaseException(
                "Shiprocket SQL Server persistence failed while completing an API audit record.", exception);
        }
    }

    private string GetConnectionString()
    {
        if (string.IsNullOrWhiteSpace(_connectionString))
        {
            throw new ShiprocketDatabaseException(
                "Set ConnectionStrings:ShiprocketDatabase or SHIPROCKET_SQL_CONNECTION_STRING.");
        }

        return _connectionString;
    }
}
