namespace ShmApi.Integrations.Shiprocket.Mcp;

public sealed class McpCredentialContext(IHttpContextAccessor accessor)
{
    public McpBearerCredential? StdioCredential { get; set; }
    public McpBearerCredential? Current => accessor.HttpContext?.Items[ShiprocketMcpEndpoints.CredentialItem] as McpBearerCredential ?? StdioCredential;
}
