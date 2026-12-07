namespace ShmApi.Integrations.Shiprocket;

public sealed class ShiprocketApiException(int statusCode, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}
