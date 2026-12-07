using Microsoft.AspNetCore.Mvc;
using ShmApi.Models;
using ShmApi.Services;

namespace ShmApi.Controllers.Support;

[ApiController]
[Route("api/support")]
public class ShmSupportController : ControllerBase
{
    private readonly IStorageService _storage;
    private readonly ILogger<ShmSupportController> _logger;

    public ShmSupportController(IStorageService storage, ILogger<ShmSupportController> logger)
    {
        _storage = storage;
        _logger = logger;
    }

    [HttpPost("chat")]
    public async Task<ActionResult<ChatResponse>> Chat([FromBody] object request)
    {
        return Ok(new ChatResponse { Answer = "I'm here to help! Please let me know what you need assistance with regarding your order or our products." });
    }

    [HttpPost("tickets")]
    public async Task<ActionResult<TicketResponse>> CreateTicket([FromBody] object request)
    {
        var tickets = await _storage.GetSupportTicketsAsync();
        var ticket = new SupportTicket
        {
            Id = $"t-{Guid.NewGuid().ToString("N").Substring(0, 10)}",
            CreatedAt = DateTime.UtcNow,
            Status = "open"
        };
        tickets.Add(ticket);
        await _storage.SaveSupportTicketsAsync(tickets);

        return Ok(new TicketResponse { TicketId = ticket.Id, AdminEmailStatus = "not_configured" });
    }
}

public class ChatResponse
{
    public string Answer { get; set; } = string.Empty;
}

public class TicketResponse
{
    public string TicketId { get; set; } = string.Empty;
    public string AdminEmailStatus { get; set; } = string.Empty;
}