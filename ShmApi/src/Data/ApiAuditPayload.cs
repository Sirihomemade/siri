using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;

namespace ShmApi.Data;

public sealed record ApiAuditPayload(
    string? ContentType,
    string? Body,
    bool BodyOmitted);

public static class ApiAuditPayloadCapture
{
    public const int MaximumBodyBytes = 1024 * 1024;
    private const string RedactedValue = "[REDACTED]";

    public static async Task<ApiAuditPayload> CaptureRequestAsync(
        HttpRequest request,
        CancellationToken cancellationToken)
    {
        var contentType = request.ContentType;
        if (request.ContentLength == 0)
        {
            return new ApiAuditPayload(contentType, null, false);
        }

        if (!IsTextualContentType(contentType))
        {
            return new ApiAuditPayload(
                contentType,
                null,
                request.ContentLength is > 0 ||
                request.Headers.ContainsKey("Transfer-Encoding") ||
                (request.ContentLength is null && !string.IsNullOrWhiteSpace(contentType)));
        }

        if (request.ContentLength is > MaximumBodyBytes)
        {
            return new ApiAuditPayload(contentType, null, true);
        }

        request.EnableBuffering();
        var body = request.Body;
        var originalPosition = body.CanSeek ? body.Position : 0;
        await using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        var total = 0;
        try
        {
            while (true)
            {
                var read = await body.ReadAsync(chunk.AsMemory(), cancellationToken);
                if (read == 0)
                {
                    break;
                }

                total += read;
                if (total > MaximumBodyBytes)
                {
                    return new ApiAuditPayload(contentType, null, true);
                }

                await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken);
            }
        }
        finally
        {
            if (body.CanSeek)
            {
                body.Position = originalPosition;
            }
        }

        return CreatePayload(contentType, buffer.ToArray());
    }

    public static async Task<ApiAuditPayload> CaptureResponseAsync(
        HttpContent? content,
        CancellationToken cancellationToken)
    {
        if (content is null)
        {
            return new ApiAuditPayload(null, null, false);
        }

        var contentType = content.Headers.ContentType?.ToString();
        var contentLength = content.Headers.ContentLength;
        if (contentLength == 0)
        {
            return new ApiAuditPayload(contentType, null, false);
        }

        if (!IsTextualContentType(contentType))
        {
            return new ApiAuditPayload(
                contentType,
                null,
                contentLength is > 0 || (contentLength is null && contentType is not null));
        }

        if (contentLength is null or > MaximumBodyBytes)
        {
            return new ApiAuditPayload(contentType, null, true);
        }

        var body = await content.ReadAsByteArrayAsync(cancellationToken);
        if (body.Length > MaximumBodyBytes)
        {
            return new ApiAuditPayload(contentType, null, true);
        }

        return CreatePayload(contentType, body);
    }

    private static ApiAuditPayload CreatePayload(string? contentType, byte[] body)
    {
        if (body.Length == 0)
        {
            return new ApiAuditPayload(contentType, null, false);
        }

        string text;
        try
        {
            text = new UTF8Encoding(false, true).GetString(body);
        }
        catch (DecoderFallbackException)
        {
            return new ApiAuditPayload(contentType, null, true);
        }

        if (IsJsonContentType(contentType))
        {
            try
            {
                var json = JsonNode.Parse(text);
                if (json is null)
                {
                    return new ApiAuditPayload(contentType, null, true);
                }

                RedactSensitiveValues(json);
                text = json.ToJsonString();
            }
            catch (JsonException)
            {
                return new ApiAuditPayload(contentType, null, true);
            }
        }

        return new ApiAuditPayload(contentType, text, false);
    }

    private static bool IsTextualContentType(string? contentType)
    {
        var mediaType = GetMediaType(contentType);
        return mediaType.StartsWith("text/", StringComparison.OrdinalIgnoreCase) ||
            IsJsonMediaType(mediaType);
    }

    private static bool IsJsonContentType(string? contentType) =>
        IsJsonMediaType(GetMediaType(contentType));

    private static bool IsJsonMediaType(string mediaType) =>
        mediaType.Equals("application/json", StringComparison.OrdinalIgnoreCase) ||
        mediaType.Equals("text/json", StringComparison.OrdinalIgnoreCase) ||
        mediaType.EndsWith("+json", StringComparison.OrdinalIgnoreCase);

    private static string GetMediaType(string? contentType) =>
        contentType?.Split(';', 2)[0].Trim() ?? string.Empty;

    private static void RedactSensitiveValues(JsonNode node)
    {
        if (node is JsonObject jsonObject)
        {
            foreach (var property in jsonObject.ToArray())
            {
                if (IsSensitiveKey(property.Key))
                {
                    jsonObject[property.Key] = RedactedValue;
                }
                else if (property.Value is not null)
                {
                    RedactSensitiveValues(property.Value);
                }
            }
        }
        else if (node is JsonArray jsonArray)
        {
            foreach (var item in jsonArray)
            {
                if (item is not null)
                {
                    RedactSensitiveValues(item);
                }
            }
        }
    }

    private static bool IsSensitiveKey(string key)
    {
        var normalized = key.Replace("-", string.Empty, StringComparison.Ordinal)
            .Replace("_", string.Empty, StringComparison.Ordinal)
            .ToLowerInvariant();
        return normalized.Contains("password", StringComparison.Ordinal) ||
            normalized.Contains("token", StringComparison.Ordinal) ||
            normalized.Contains("secret", StringComparison.Ordinal) ||
            normalized.Contains("authorization", StringComparison.Ordinal) ||
            normalized.Contains("apikey", StringComparison.Ordinal) ||
            normalized.Contains("accountnumber", StringComparison.Ordinal) ||
            normalized.Contains("bankifsc", StringComparison.Ordinal) ||
            normalized.Contains("beneficiaryname", StringComparison.Ordinal) ||
            normalized is "documents" or "document" or "attachment" or "file";
    }
}
