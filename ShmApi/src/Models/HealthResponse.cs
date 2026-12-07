namespace ShmApi.Models;

/// <summary>Reports the API health status and observation time.</summary>
public sealed record HealthResponse(string Status, DateTimeOffset CheckedAt);
