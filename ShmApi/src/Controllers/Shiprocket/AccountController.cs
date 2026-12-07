using Microsoft.AspNetCore.Mvc;
using ShmApi.Data;
using ShmApi.Services;

namespace ShmApi.Controllers.Shiprocket;

[ApiController]
[Route("v1/external")]
public sealed class ShmShiprocketAccountController : ShmShiprocketController
{
    public ShmShiprocketAccountController(IShiprocketService shiprocket, IApiAuditService audit) : base(shiprocket, audit) { }

    /// <summary>Get Account Details</summary>
    [HttpGet("account/details")]
    public Task<IActionResult> GetAccountDetails(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Get, "account/details", cancellationToken);

    /// <summary>Get Wallet Balance</summary>
    [HttpGet("account/details/wallet-balance")]
    public Task<IActionResult> GetWalletBalance(CancellationToken cancellationToken) =>
        ForwardAsync(HttpMethod.Get, "account/details/wallet-balance", cancellationToken);

}
