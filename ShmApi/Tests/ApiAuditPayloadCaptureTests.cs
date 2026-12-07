using System.Text;
using Microsoft.AspNetCore.Http;
using ShmApi.Data;
using Xunit;

namespace ShmApi.Tests;

public sealed class ApiAuditPayloadCaptureTests
{
    [Fact]
    public async Task CaptureRequestRedactsSensitiveJsonAndRewindsRequestBody()
    {
        const string body = """
            {"order_id":"example","password":"secret-value","items":[{"access_token":"token-value"}]}
            """;
        var context = new DefaultHttpContext();
        context.Request.ContentType = "application/json";
        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
        context.Request.ContentLength = Encoding.UTF8.GetByteCount(body);

        var payload = await ApiAuditPayloadCapture.CaptureRequestAsync(
            context.Request,
            CancellationToken.None);

        Assert.False(payload.BodyOmitted);
        Assert.Contains("\"order_id\":\"example\"", payload.Body);
        Assert.Contains("[REDACTED]", payload.Body);
        Assert.DoesNotContain("secret-value", payload.Body);
        Assert.DoesNotContain("token-value", payload.Body);

        using var forwardedBody = new StreamReader(context.Request.Body, leaveOpen: true);
        Assert.Equal(body, await forwardedBody.ReadToEndAsync());
    }

    [Fact]
    public async Task CaptureResponseOmitsOversizedBodyWithoutConsumingIt()
    {
        var content = new ByteArrayContent(new byte[ApiAuditPayloadCapture.MaximumBodyBytes + 1]);
        content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(
            "application/json");

        var payload = await ApiAuditPayloadCapture.CaptureResponseAsync(
            content,
            CancellationToken.None);

        Assert.True(payload.BodyOmitted);
        Assert.Null(payload.Body);
        Assert.Equal(
            ApiAuditPayloadCapture.MaximumBodyBytes + 1,
            (await content.ReadAsByteArrayAsync()).Length);
    }

    [Fact]
    public async Task CaptureResponseRedactsSensitiveJsonAndRemainsReadable()
    {
        const string body = "{\"status\":\"ok\",\"access_token\":\"secret-value\"}";
        using var content = new StringContent(body, Encoding.UTF8, "application/json");

        var payload = await ApiAuditPayloadCapture.CaptureResponseAsync(
            content,
            CancellationToken.None);

        Assert.False(payload.BodyOmitted);
        Assert.Contains("\"status\":\"ok\"", payload.Body);
        Assert.DoesNotContain("secret-value", payload.Body);
        Assert.Equal(body, await content.ReadAsStringAsync());
    }
}
