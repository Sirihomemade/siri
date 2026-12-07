using Microsoft.AspNetCore.Mvc;
using ShmApi.Services;

namespace ShmApi.Controllers.Razorpay;

[ApiController]
[NonController]
[Route("api/razorpay")]
public sealed class ShmRazorpayGatewayController : ShmRazorpayControllerBase
{
    public ShmRazorpayGatewayController(
        IRazorpayGatewayService gateway,
        IRazorpayAuditService audit)
        : base(gateway, audit, "api")
    {
    }

    /// <summary>Forwards a Razorpay REST API request to the fixed Razorpay API host.</summary>
    [AcceptVerbs("GET", "POST", "PUT", "PATCH", "DELETE")]
    [Route("{**route}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public Task<IActionResult> Proxy(
        [FromRoute] string route,
        CancellationToken cancellationToken) =>
        ForwardAsync(new HttpMethod(Request.Method), route, useOAuthHost: false, cancellationToken);
}
