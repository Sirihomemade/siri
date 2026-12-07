using System.Net;
using System.Net.Sockets;
using System.Text.Json;

namespace ShmApi.Integrations.Shiprocket.Mcp;

public sealed class McpClientMetadataResolver
{
    private const int MaxBytes = 64 * 1024;
    private const int MaxRedirects = 10;

    public async Task<(string[] RedirectUris, string Name)?> ResolveAsync(string clientId, CancellationToken ct)
    {
        if (!Uri.TryCreate(clientId, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
            !string.IsNullOrEmpty(uri.UserInfo) || uri.Port != 443) return null;
        try
        {
            var addresses = await Dns.GetHostAddressesAsync(uri.DnsSafeHost, ct);
            if (addresses.Length == 0 || addresses.Any(address => !IsPublic(address))) return null;
            using var handler = new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                ConnectTimeout = TimeSpan.FromSeconds(5),
                ConnectCallback = async (context, cancellationToken) =>
                {
                    Exception? last = null;
                    foreach (var address in addresses)
                    {
                        var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
                        try
                        {
                            await socket.ConnectAsync(new IPEndPoint(address, context.DnsEndPoint.Port), cancellationToken);
                            return new NetworkStream(socket, ownsSocket: true);
                        }
                        catch (Exception exception)
                        {
                            socket.Dispose();
                            last = exception;
                        }
                    }
                    throw new HttpRequestException("Could not connect to the validated client metadata host.", last);
                }
            };
            using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(5) };
            using var response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > MaxBytes) return null;
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var buffer = new MemoryStream();
            var chunk = new byte[8192];
            while (true)
            {
                var count = await stream.ReadAsync(chunk, ct);
                if (count == 0) break;
                if (buffer.Length + count > MaxBytes) return null;
                await buffer.WriteAsync(chunk.AsMemory(0, count), ct);
            }
            using var json = JsonDocument.Parse(buffer.ToArray());
            var root = json.RootElement;
            if (!root.TryGetProperty("client_id", out var docClientId) || docClientId.ValueKind != JsonValueKind.String || docClientId.GetString() != clientId ||
                !root.TryGetProperty("redirect_uris", out var redirects) || redirects.ValueKind != JsonValueKind.Array ||
                redirects.GetArrayLength() is 0 or > MaxRedirects) return null;
            var redirectUris = new List<string>();
            foreach (var entry in redirects.EnumerateArray())
            {
                if (entry.ValueKind != JsonValueKind.String || entry.GetString() is not { } redirect) return null;
                redirectUris.Add(redirect);
            }
            var name = root.TryGetProperty("client_name", out var clientName) && clientName.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(clientName.GetString())
                ? clientName.GetString()!.Trim()[..Math.Min(clientName.GetString()!.Trim().Length, 100)]
                : uri.Host;
            return (redirectUris.ToArray(), name);
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or JsonException or SocketException or TaskCanceledException)
        {
            return null;
        }
    }

    private static bool IsPublic(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (IPAddress.IsLoopback(address) || address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any) ||
            address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || address.IsIPv6Multicast) return false;
        var bytes = address.GetAddressBytes();
        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            return bytes[0] is not (0 or 10 or 127 or >= 224) &&
                !(bytes[0] == 100 && bytes[1] is >= 64 and <= 127) &&
                !(bytes[0] == 169 && bytes[1] == 254) &&
                !(bytes[0] == 172 && bytes[1] is >= 16 and <= 31) &&
                !(bytes[0] == 192 && bytes[1] == 168) &&
                !(bytes[0] == 192 && bytes[1] == 0) &&
                !(bytes[0] == 192 && bytes[1] == 0 && bytes[2] == 2) &&
                !(bytes[0] == 198 && bytes[1] is 18 or 19) &&
                !(bytes[0] == 198 && bytes[1] == 51 && bytes[2] == 100) &&
                !(bytes[0] == 203 && bytes[1] == 0 && bytes[2] == 113);
        }
        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            var first = bytes[0];
            return !(first == 0xfc || first == 0xfd || (first == 0x20 && bytes[1] == 0x01 && bytes[2] == 0x0d && bytes[3] == 0xb8) ||
                (first == 0x00 && bytes[1] == 0x64 && bytes[2] == 0xff && bytes[3] == 0x9b));
        }
        return false;
    }
}
