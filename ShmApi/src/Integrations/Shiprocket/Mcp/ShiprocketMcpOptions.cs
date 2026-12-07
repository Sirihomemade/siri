namespace ShmApi.Integrations.Shiprocket.Mcp;

public sealed class ShiprocketMcpOptions
{
    public bool Enabled { get; set; }
    public string? OAuthIssuer { get; set; }
    public string? TokenEncryptionKey { get; set; }
    public string? RedisHost { get; set; }
    public int RedisPort { get; set; } = 6379;
    public string? RedisPassword { get; set; }
    public bool RedisTls { get; set; }
}
