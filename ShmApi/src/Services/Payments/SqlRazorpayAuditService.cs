using Microsoft.Data.SqlClient;

namespace ShmApi.Services;

public sealed class SqlRazorpayAuditService : IRazorpayAuditService
{
    private readonly string? _connectionString;
    private readonly ILogger<SqlRazorpayAuditService> _logger;

    public SqlRazorpayAuditService(
        IConfiguration configuration,
        ILogger<SqlRazorpayAuditService> logger)
    {
        _connectionString = configuration.GetConnectionString("ApplicationDatabase")
            ?? configuration.GetConnectionString("RazorpayDatabase")
            ?? configuration.GetConnectionString("ShiprocketDatabase")
            ?? configuration["RAZORPAY_SQL_CONNECTION_STRING"]
            ?? configuration["SHIPROCKET_SQL_CONNECTION_STRING"];
        _logger = logger;
    }

    public async Task<long> BeginCallAsync(
        string categoryKey,
        string method,
        string route,
        CancellationToken cancellationToken)
    {
        const string sql = """
            INSERT INTO dbo.RazorpayApiCalls
                (CategoryKey, HttpMethod, UpstreamRoute)
            OUTPUT INSERTED.ApiCallId
            VALUES
                (@CategoryKey, @HttpMethod, @UpstreamRoute);
            """;

        try
        {
            await using var connection = new SqlConnection(GetConnectionString());
            await connection.OpenAsync(cancellationToken);
            await using var command = new SqlCommand(sql, connection);
            command.Parameters.AddWithValue("@CategoryKey", categoryKey);
            command.Parameters.AddWithValue("@HttpMethod", method);
            command.Parameters.AddWithValue("@UpstreamRoute", route);
            return Convert.ToInt64(
                await command.ExecuteScalarAsync(cancellationToken),
                System.Globalization.CultureInfo.InvariantCulture);
        }
        catch (SqlException exception)
        {
            _logger.LogError(exception, "Could not create Razorpay API audit record.");
            throw new RazorpayDatabaseException(
                "Razorpay SQL Server persistence is unavailable or its schema is not installed.", exception);
        }
    }

    public Task CompleteCallAsync(
        long apiCallId,
        int statusCode,
        long durationMilliseconds,
        CancellationToken cancellationToken) =>
        UpdateCallAsync(apiCallId, statusCode, durationMilliseconds, null, cancellationToken);

    public Task FailCallAsync(
        long apiCallId,
        string errorCode,
        long durationMilliseconds,
        CancellationToken cancellationToken) =>
        UpdateCallAsync(apiCallId, null, durationMilliseconds, errorCode, cancellationToken);

    private async Task UpdateCallAsync(
        long apiCallId,
        int? statusCode,
        long durationMilliseconds,
        string? errorCode,
        CancellationToken cancellationToken)
    {
        const string sql = """
            UPDATE dbo.RazorpayApiCalls
            SET CompletedAtUtc = SYSUTCDATETIME(),
                HttpStatusCode = @HttpStatusCode,
                DurationMilliseconds = @DurationMilliseconds,
                ErrorCode = @ErrorCode
            WHERE ApiCallId = @ApiCallId;
            """;

        try
        {
            await using var connection = new SqlConnection(GetConnectionString());
            await connection.OpenAsync(cancellationToken);
            await using var command = new SqlCommand(sql, connection);
            command.Parameters.AddWithValue("@ApiCallId", apiCallId);
            command.Parameters.AddWithValue("@HttpStatusCode", (object?)statusCode ?? DBNull.Value);
            command.Parameters.AddWithValue("@DurationMilliseconds", durationMilliseconds);
            command.Parameters.AddWithValue("@ErrorCode", (object?)errorCode ?? DBNull.Value);
            if (await command.ExecuteNonQueryAsync(cancellationToken) != 1)
            {
                throw new RazorpayDatabaseException(
                    $"Razorpay API audit record {apiCallId} was not found.");
            }
        }
        catch (SqlException exception)
        {
            _logger.LogError(exception, "Could not complete Razorpay API audit record {ApiCallId}.", apiCallId);
            throw new RazorpayDatabaseException(
                "Razorpay SQL Server persistence failed while completing an API audit record.", exception);
        }
    }

    private string GetConnectionString()
    {
        if (string.IsNullOrWhiteSpace(_connectionString))
        {
            throw new RazorpayDatabaseException(
                "Set ConnectionStrings:RazorpayDatabase or RAZORPAY_SQL_CONNECTION_STRING.");
        }

        return _connectionString;
    }
}
