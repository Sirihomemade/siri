using Microsoft.AspNetCore.Mvc;
using ShmApi.Data;
using ShmApi.Services;

namespace ShmApi.Controllers.Shiprocket;

[ApiController]
[Route("v1/external")]
public sealed class ShmShiprocketChannelsController : ShmShiprocketController
{
    public ShmShiprocketChannelsController(IShiprocketService shiprocket, IApiAuditService audit) : base(shiprocket, audit) { }

    /// <summary>Get Integrated Channel Details</summary>
    [HttpGet("channels")]
    public Task<IActionResult> GetIntegratedChannelDetails(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Get, "channels", cancellationToken);

    /// <summary>Create Custom Channel</summary>
    [HttpPost("channels")]
    public Task<IActionResult> CreateCustomChannel(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Post, "channels", cancellationToken);

}
