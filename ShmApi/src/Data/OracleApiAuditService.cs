using System.Data;
using System.Globalization;
using Oracle.ManagedDataAccess.Client;
using Oracle.ManagedDataAccess.Types;

namespace ShmApi.Data;

public sealed class OracleApiAuditService(IConfiguration configuration) : IApiAuditStore
{
    public string Name => "Oracle";

    public async Task<long> BeginAsync(
        string provider,
        string method,
        string route,
        CancellationToken cancellationToken,
        ApiAuditPayload? requestPayload = null)
    {
        SqlApiAuditService.Validate(provider, method, route);
        const string sql = """
            INSERT INTO INTEGRATION_API_CALLS
                (PROVIDER_KEY, HTTP_METHOD, UPSTREAM_ROUTE, STARTED_AT)
            VALUES
                (:provider, :method, :route, SYSTIMESTAMP)
            RETURNING API_CALL_ID INTO :apiCallId
            """;

        try
        {
            await using var connection = new OracleConnection(
                OracleConnectionStringFactory.Build(configuration));
            await connection.OpenAsync(cancellationToken);
            await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
            await using var command = new OracleCommand(sql, connection)
            {
                BindByName = true,
                Transaction = (OracleTransaction)transaction
            };
            command.Parameters.Add("provider", OracleDbType.Varchar2, 32).Value = provider;
            command.Parameters.Add("method", OracleDbType.Varchar2, 10).Value = method;
            command.Parameters.Add("route", OracleDbType.NVarchar2, 512).Value = route;
            var apiCallId = command.Parameters.Add("apiCallId", OracleDbType.Int64);
            apiCallId.Direction = ParameterDirection.Output;

            await command.ExecuteNonQueryAsync(cancellationToken);
            var id = apiCallId.Value is OracleDecimal oracleDecimal
                ? oracleDecimal.ToInt64()
                : Convert.ToInt64(apiCallId.Value, CultureInfo.InvariantCulture);

            if (requestPayload is not null)
            {
                const string payloadSql = """
                    INSERT INTO INTEGRATION_API_PAYLOADS
                        (API_CALL_ID, REQUEST_CONTENT_TYPE, REQUEST_BODY, REQUEST_BODY_OMITTED)
                    VALUES
                        (:apiCallId, :contentType, :body, :bodyOmitted)
                    """;
                await using var payloadCommand = new OracleCommand(payloadSql, connection)
                {
                    BindByName = true,
                    Transaction = (OracleTransaction)transaction
                };
                payloadCommand.Parameters.Add("apiCallId", OracleDbType.Int64).Value = id;
                AddPayloadParameters(payloadCommand, requestPayload);
                await payloadCommand.ExecuteNonQueryAsync(cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
            return id;
        }
        catch (Exception exception) when (IsDatabaseException(exception))
        {
            throw new ApiAuditException(
                $"Could not begin the {provider} Oracle API audit record.",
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
            UPDATE INTEGRATION_API_CALLS
            SET STATUS_CODE = :statusCode,
                ERROR_CODE = :errorCode,
                DURATION_MILLISECONDS = :duration,
                COMPLETED_AT = SYSTIMESTAMP
            WHERE API_CALL_ID = :apiCallId
            """;

        try
        {
            await using var connection = new OracleConnection(
                OracleConnectionStringFactory.Build(configuration));
            await connection.OpenAsync(cancellationToken);
            await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
            await using var command = new OracleCommand(sql, connection)
            {
                BindByName = true,
                Transaction = (OracleTransaction)transaction
            };
            command.Parameters.Add("statusCode", OracleDbType.Int32).Value =
                (object?)statusCode ?? DBNull.Value;
            command.Parameters.Add("errorCode", OracleDbType.NVarchar2, 64).Value =
                (object?)errorCode ?? DBNull.Value;
            command.Parameters.Add("duration", OracleDbType.Int64).Value = durationMilliseconds;
            command.Parameters.Add("apiCallId", OracleDbType.Int64).Value = apiCallId;

            if (await command.ExecuteNonQueryAsync(cancellationToken) != 1)
            {
                throw new InvalidOperationException("The Oracle API audit record was not found.");
            }

            if (responsePayload is not null && statusCode.HasValue)
            {
                const string payloadSql = """
                    UPDATE INTEGRATION_API_PAYLOADS
                    SET RESPONSE_CONTENT_TYPE = :contentType,
                        RESPONSE_BODY = :body,
                        RESPONSE_BODY_OMITTED = :bodyOmitted
                    WHERE API_CALL_ID = :apiCallId
                    """;
                await using var payloadCommand = new OracleCommand(payloadSql, connection)
                {
                    BindByName = true,
                    Transaction = (OracleTransaction)transaction
                };
                payloadCommand.Parameters.Add("apiCallId", OracleDbType.Int64).Value = apiCallId;
                AddPayloadParameters(payloadCommand, responsePayload);
                if (await payloadCommand.ExecuteNonQueryAsync(cancellationToken) != 1)
                {
                    throw new InvalidOperationException("The Oracle API payload record was not found.");
                }
            }

            await transaction.CommitAsync(cancellationToken);
        }
        catch (Exception exception) when (IsDatabaseException(exception))
        {
            throw new ApiAuditException(
                $"Could not update the {provider} Oracle API audit record.",
                exception);
        }
    }

    private static bool IsDatabaseException(Exception exception) =>
        exception is OracleException or InvalidOperationException or ArgumentException;

    private static void AddPayloadParameters(
        OracleCommand command,
        ApiAuditPayload payload)
    {
        command.Parameters.Add("contentType", OracleDbType.NVarchar2, 256).Value =
            (object?)payload.ContentType ?? DBNull.Value;
        command.Parameters.Add("body", OracleDbType.Clob).Value =
            (object?)payload.Body ?? DBNull.Value;
        command.Parameters.Add("bodyOmitted", OracleDbType.Char, 1).Value =
            payload.BodyOmitted ? "Y" : "N";
    }
}
