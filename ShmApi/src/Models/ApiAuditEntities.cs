namespace Shm.Infrastructure.Database.Entities;

public sealed class RazorpayApiCategory
{
    public string CategoryKey { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public ICollection<RazorpayApiCall> Calls { get; set; } = new List<RazorpayApiCall>();
}

public sealed class RazorpayApiCall
{
    public long ApiCallId { get; set; }
    public string CategoryKey { get; set; } = string.Empty;
    public string HttpMethod { get; set; } = string.Empty;
    public string UpstreamRoute { get; set; } = string.Empty;
    public DateTime StartedAtUtc { get; set; }
    public DateTime? CompletedAtUtc { get; set; }
    public short? HttpStatusCode { get; set; }
    public long? DurationMilliseconds { get; set; }
    public string? ErrorCode { get; set; }
    public RazorpayApiCategory Category { get; set; } = null!;
}

public sealed class ShiprocketApiCategory
{
    public string CategoryKey { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public ICollection<ShiprocketApiCall> Calls { get; set; } = new List<ShiprocketApiCall>();
}

public sealed class ShiprocketApiCall
{
    public long ApiCallId { get; set; }
    public string CategoryKey { get; set; } = string.Empty;
    public string OperationName { get; set; } = string.Empty;
    public string HttpMethod { get; set; } = string.Empty;
    public string UpstreamRoute { get; set; } = string.Empty;
    public DateTime StartedAtUtc { get; set; }
    public DateTime? CompletedAtUtc { get; set; }
    public short? HttpStatusCode { get; set; }
    public long? DurationMilliseconds { get; set; }
    public string? ErrorCode { get; set; }
    public ShiprocketApiCategory Category { get; set; } = null!;
}
