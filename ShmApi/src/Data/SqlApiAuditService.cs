using Microsoft.Data.SqlClient;

namespace ShmApi.Data;

public sealed class SqlApiAuditService(IConfiguration configuration) : IApiAuditStore
{
    public string Name => "Azure SQL";

    public async Task<long> BeginAsync(
        string provider,
        string method,
        string route,
        CancellationToken cancellationToken,
        ApiAuditPayload? requestPayload = null)
    {
        Validate(provider, method, route);
        var connectionString = GetConnectionString(provider);
        const string sql = """
            INSERT INTO dbo.IntegrationApiCalls (ProviderKey, HttpMethod, UpstreamRoute, StartedAt)
            OUTPUT INSERTED.ApiCallId
            VALUES (@provider, @method, @route, @startedAt);
            """;

        try
        {
            await using var connection = new SqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken);
            await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
            await using var command = new SqlCommand(sql, connection, (SqlTransaction)transaction);
            command.Parameters.AddWithValue("@provider", provider);
            command.Parameters.AddWithValue("@method", method);
            command.Parameters.AddWithValue("@route", route);
            command.Parameters.AddWithValue("@startedAt", DateTimeOffset.UtcNow);
            var result = await command.ExecuteScalarAsync(cancellationToken);
            if (result is null or DBNull)
            {
                throw new InvalidOperationException("The API audit record was not created.");
            }

            var apiCallId = Convert.ToInt64(result, System.Globalization.CultureInfo.InvariantCulture);
            if (requestPayload is not null)
            {
                const string payloadSql = """
                    INSERT INTO dbo.IntegrationApiPayloads
                        (ApiCallId, RequestContentType, RequestBody, RequestBodyOmitted)
                    VALUES
                        (@apiCallId, @contentType, @body, @bodyOmitted);
                    """;
                await using var payloadCommand = new SqlCommand(
                    payloadSql, connection, (SqlTransaction)transaction);
                payloadCommand.Parameters.Add("@apiCallId", System.Data.SqlDbType.BigInt).Value =
                    apiCallId;
                AddPayloadParameters(payloadCommand, requestPayload);
                await payloadCommand.ExecuteNonQueryAsync(cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
            return apiCallId;
        }
        catch (Exception exception) when (IsDatabaseException(exception))
        {
            throw new ApiAuditException(
                $"Could not begin the {provider} API audit record.",
                exception);
        }
    }

    public Task CompleteAsync(
        string provider,
        long apiCallId,
        int statusCode,
        long durationMilliseconds,
        CancellationToken cancellationToken,
        ApiAuditPayload? responsePayload = null) =>
        UpdateAsync(
            provider,
            apiCallId,
            statusCode,
            null,
            durationMilliseconds,
            cancellationToken,
            responsePayload);

    public Task FailAsync(
        string provider,
        long apiCallId,
        string errorCode,
        long durationMilliseconds,
        CancellationToken cancellationToken) =>
        UpdateAsync(
            provider,
            apiCallId,
            null,
            errorCode,
            durationMilliseconds,
            cancellationToken,
            null);

    private async Task UpdateAsync(
        string provider,
        long apiCallId,
        int? statusCode,
        string? errorCode,
        long durationMilliseconds,
        CancellationToken cancellationToken,
        ApiAuditPayload? responsePayload)
    {
        const string sql = """
            UPDATE dbo.IntegrationApiCalls
            SET StatusCode = @statusCode,
                ErrorCode = @errorCode,
                DurationMilliseconds = @duration,
                CompletedAt = @completedAt
            WHERE ApiCallId = @apiCallId;
            """;

        try
        {
            await using var connection = new SqlConnection(GetConnectionString(provider));
            await connection.OpenAsync(cancellationToken);
            await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
            await using var command = new SqlCommand(sql, connection, (SqlTransaction)transaction);
            command.Parameters.AddWithValue("@statusCode", (object?)statusCode ?? DBNull.Value);
            command.Parameters.AddWithValue("@errorCode", (object?)errorCode ?? DBNull.Value);
            command.Parameters.AddWithValue("@duration", durationMilliseconds);
            command.Parameters.AddWithValue("@completedAt", DateTimeOffset.UtcNow);
            command.Parameters.AddWithValue("@apiCallId", apiCallId);
            if (await command.ExecuteNonQueryAsync(cancellationToken) != 1)
            {
                throw new InvalidOperationException("The API audit record was not found.");
            }

            if (responsePayload is not null && statusCode.HasValue)
            {
                const string payloadSql = """
                    UPDATE dbo.IntegrationApiPayloads
                    SET ResponseContentType = @contentType,
                        ResponseBody = @body,
                        ResponseBodyOmitted = @bodyOmitted
                    WHERE ApiCallId = @apiCallId;
                    """;
                await using var payloadCommand = new SqlCommand(
                    payloadSql, connection, (SqlTransaction)transaction);
                payloadCommand.Parameters.Add("@apiCallId", System.Data.SqlDbType.BigInt).Value =
                    apiCallId;
                AddPayloadParameters(payloadCommand, responsePayload);
                if (await payloadCommand.ExecuteNonQueryAsync(cancellationToken) != 1)
                {
                    throw new InvalidOperationException("The API payload record was not found.");
                }
            }

            await transaction.CommitAsync(cancellationToken);
        }
        catch (Exception exception) when (IsDatabaseException(exception))
        {
            throw new ApiAuditException("Could not complete the API audit record.", exception);
        }
    }

    private string GetConnectionString(string provider)
    {
        var configuredConnection = provider switch
        {
            "Razorpay" => FirstConfigured(
                configuration.GetConnectionString("RazorpayDatabase"),
                configuration["RAZORPAY_SQL_CONNECTION_STRING"],
                configuration.GetConnectionString("ShiprocketDatabase"),
                configuration["SHIPROCKET_SQL_CONNECTION_STRING"],
                configuration.GetConnectionString("DefaultConnection")),
            "Shiprocket" => FirstConfigured(
                configuration.GetConnectionString("ShiprocketDatabase"),
                configuration["SHIPROCKET_SQL_CONNECTION_STRING"],
                configuration.GetConnectionString("DefaultConnection")),
            _ => null
        };

        return configuredConnection ??
            throw new ApiAuditException(
                $"Configure the {provider} audit SQL connection string before forwarding API requests.");
    }

    internal static void Validate(string provider, string method, string route)
    {
        if (provider is not ("Razorpay" or "Shiprocket") ||
            string.IsNullOrWhiteSpace(method) ||
            method.Length > 10 ||
            string.IsNullOrWhiteSpace(route) ||
            route.Length > 512 ||
            route.Contains('?') ||
            route.Contains('#'))
        {
            throw new ArgumentException("The API audit metadata is invalid.");
        }
    }

    private static string? FirstConfigured(params string?[] values) =>
        values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

    private static void AddPayloadParameters(
        SqlCommand command,
        ApiAuditPayload payload)
    {
        command.Parameters.Add("@contentType", System.Data.SqlDbType.NVarChar, 256).Value =
            (object?)payload.ContentType ?? DBNull.Value;
        command.Parameters.Add("@body", System.Data.SqlDbType.NVarChar, -1).Value =
            (object?)payload.Body ?? DBNull.Value;
        command.Parameters.Add("@bodyOmitted", System.Data.SqlDbType.Bit).Value =
            payload.BodyOmitted;
    }

    private static bool IsDatabaseException(Exception exception) =>
        exception is SqlException or InvalidOperationException or ArgumentException;
}
