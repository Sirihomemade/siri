using System.Net.Mail;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShmApi.Models;
using ShmApi.Services;

namespace ShmApi.Controllers;

[ApiController]
public sealed class ShmStoreController(IStorageService storage) : ControllerBase
{
    [HttpGet("api/storefront/announcement")]
    [AllowAnonymous]
    public async Task<ActionResult<StorefrontAnnouncement>> GetAnnouncement()
    {
        return Ok(await storage.GetStorefrontAnnouncementAsync());
    }

    [HttpPatch("api/crm/storefront/announcement")]
    [Authorize(Policy = "Administrators")]
    public async Task<ActionResult<StorefrontAnnouncement>> UpdateAnnouncement(
        [FromBody] StorefrontAnnouncement request)
    {
        request.Height = Math.Clamp(request.Height, 24, 120);
        request.FontSize = Math.Clamp(request.FontSize, 8, 30);
        request.SpeedSeconds = Math.Clamp(request.SpeedSeconds, 8, 120);
        foreach (var item in request.Items)
        {
            item.Id = string.IsNullOrWhiteSpace(item.Id)
                ? $"announcement-{Guid.NewGuid():N}"
                : item.Id;
        }
        await storage.SaveStorefrontAnnouncementAsync(request);
        return Ok(request);
    }

    [HttpGet("api/storefront/footer-settings")]
    [AllowAnonymous]
    public async Task<ActionResult<StorefrontFooterSettings>> GetFooterSettings()
    {
        return Ok(await storage.GetStorefrontFooterSettingsAsync());
    }

    [HttpPatch("api/crm/storefront/footer-settings")]
    [Authorize(Policy = "Administrators")]
    public async Task<ActionResult<StorefrontFooterSettings>> UpdateFooterSettings(
        [FromBody] StorefrontFooterSettings request)
    {
        if (request.SocialLinks is null ||
            request.SocialLinks.Count > 12 ||
            request.SocialLinks.Any(link => link is null))
        {
            return BadRequest(new { error = "Add no more than 12 social profile links." });
        }

        var newsletterEmail = request.NewsletterEmail?.Trim() ?? string.Empty;
        if (!string.IsNullOrEmpty(newsletterEmail) &&
            (!MailAddress.TryCreate(newsletterEmail, out var address) ||
             !string.Equals(address.Address, newsletterEmail, StringComparison.OrdinalIgnoreCase)))
        {
            return BadRequest(new { error = "Enter a valid newsletter contact email." });
        }

        var allowedPlatforms = new HashSet<string>(
            ["Facebook", "Instagram", "YouTube", "Pinterest", "WhatsApp", "TikTok", "Other"],
            StringComparer.OrdinalIgnoreCase);
        foreach (var link in request.SocialLinks)
        {
            link.Platform = link.Platform?.Trim() ?? string.Empty;
            link.Url = link.Url?.Trim() ?? string.Empty;
            link.Id = string.IsNullOrWhiteSpace(link.Id)
                ? $"social-{Guid.NewGuid():N}"
                : link.Id.Trim();
            if (link.Id.Length > 100 ||
                !allowedPlatforms.Contains(link.Platform) ||
                link.Url.Length > 2048 ||
                !Uri.TryCreate(link.Url, UriKind.Absolute, out var uri) ||
                uri.Scheme != Uri.UriSchemeHttps ||
                string.IsNullOrWhiteSpace(uri.Host))
            {
                return BadRequest(new { error = "Choose a supported social platform and enter its valid HTTPS profile URL." });
            }

            link.Platform = allowedPlatforms.First(platform =>
                string.Equals(platform, link.Platform, StringComparison.OrdinalIgnoreCase));
        }

        request.NewsletterEmail = newsletterEmail;
        await storage.SaveStorefrontFooterSettingsAsync(request);
        return Ok(request);
    }

    [HttpGet("api/orders/all")]
    [Authorize(Policy = "Administrators")]
    public async Task<ActionResult<List<Order>>> GetAllOrders()
    {
        return Ok(await storage.GetOrdersAsync());
    }

    [HttpGet("api/orders")]
    public async Task<ActionResult<List<Order>>> FindOrders(
        [FromQuery] string? email,
        [FromQuery(Name = "id")] string? identifier)
    {
        if (string.IsNullOrWhiteSpace(email) && string.IsNullOrWhiteSpace(identifier))
        {
            return Ok(new List<Order>());
        }

        var orders = await storage.GetOrdersAsync();
        if (!string.IsNullOrWhiteSpace(email))
        {
            orders = orders.Where(order =>
                string.Equals(order.Email, email.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        }
        if (!string.IsNullOrWhiteSpace(identifier))
        {
            orders = orders.Where(order =>
                order.Id.Contains(identifier.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        }
        return Ok(orders);
    }

    [HttpPatch("api/orders/{id}")]
    [Authorize(Policy = "Administrators")]
    public async Task<ActionResult<Order>> UpdateOrder(
        string id,
        [FromBody] UpdateOrderStatusRequest request)
    {
        var orders = await storage.GetOrdersAsync();
        var order = orders.FirstOrDefault(item =>
            string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase));
        if (order is null)
        {
            return NotFound(new { error = "Order not found." });
        }

        if (!string.IsNullOrWhiteSpace(request.Status))
        {
            order.Status = request.Status.Trim();
            order.TrackingHistory ??= new List<TrackingEvent>();
            order.TrackingHistory.Add(new TrackingEvent
            {
                Status = order.Status,
                Description = "Order status updated.",
                OccurredAt = DateTime.UtcNow
            });
        }
        if (!string.IsNullOrWhiteSpace(request.Address))
        {
            order.Address = request.Address.Trim();
        }

        await storage.SaveOrdersAsync(orders);
        return Ok(order);
    }

    [HttpPost("api/orders/{id}/shiprocket")]
    [Authorize(Policy = "Administrators")]
    public async Task<ActionResult<Order>> RequestShipment(
        string id)
    {
        var orders = await storage.GetOrdersAsync();
        var order = orders.FirstOrDefault(item =>
            string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase));
        if (order is null)
        {
            return NotFound(new { error = "Order not found." });
        }

        order.PickupRequested = true;
        order.ShiprocketStatus = "Pickup requested";
        order.TrackingHistory ??= new List<TrackingEvent>();
        order.TrackingHistory.Add(new TrackingEvent
        {
            Status = "Pickup requested",
            Description = "Courier pickup requested.",
            OccurredAt = DateTime.UtcNow
        });
        await storage.SaveOrdersAsync(orders);
        return Ok(order);
    }

    [HttpPost("api/orders/{id}/tracking/refresh")]
    public async Task<ActionResult<Order>> RefreshTracking(
        string id,
        [FromQuery] string? email)
    {
        var orders = await storage.GetOrdersAsync();
        var order = orders.FirstOrDefault(item =>
            string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase) &&
            (string.IsNullOrWhiteSpace(email) ||
             string.Equals(item.Email, email.Trim(), StringComparison.OrdinalIgnoreCase)));
        if (order is null)
        {
            return NotFound(new { error = "Order not found." });
        }

        order.TrackingHistory ??= new List<TrackingEvent>();
        if (order.TrackingHistory.Count == 0)
        {
            order.TrackingHistory.Add(new TrackingEvent
            {
                Status = order.Status,
                Description = "Tracking refreshed.",
                OccurredAt = DateTime.UtcNow
            });
        }
        await storage.SaveOrdersAsync(orders);
        return Ok(order);
    }

    [HttpGet("api/customers")]
    [Authorize(Policy = "Administrators")]
    public async Task<ActionResult<List<Customer>>> GetCustomers()
    {
        var customers = await storage.GetCustomersAsync();
        return Ok(customers.Select(customer => new
        {
            customer.Id,
            customer.Name,
            customer.Email,
            customer.Phone,
            customer.Address,
            customer.Role,
            customer.CreatedAt
        }).ToList());
    }

    [HttpPost("api/product-searches")]
    public async Task<ActionResult<object>> RecordProductSearch(
        [FromBody] ProductSearchRequest request)
    {
        var query = request.Query?.Trim();
        if (string.IsNullOrWhiteSpace(query))
        {
            return BadRequest(new { error = "Search query is required." });
        }

        var searches = await storage.GetProductSearchesAsync();
        searches.Add(new ProductSearch
        {
            ProductId = query,
            ProductName = query,
            SearchDate = DateTime.UtcNow.ToString("O"),
            VisitorHash = string.IsNullOrWhiteSpace(request.VisitorId)
                ? "anonymous"
                : request.VisitorId.Trim(),
            SearchTerm = query,
            SearchCount = 1,
            LastSearchedAt = DateTime.UtcNow.ToString("O")
        });
        await storage.SaveProductSearchesAsync(searches);
        return Ok(new { recorded = true });
    }
}

public sealed class UpdateOrderStatusRequest
{
    public string Status { get; set; } = string.Empty;
    public string? Address { get; set; }
}

public sealed class ProductSearchRequest
{
    public string? Query { get; set; }
    public string? VisitorId { get; set; }
}
