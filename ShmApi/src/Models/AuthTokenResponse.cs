namespace ShmApi.Models;

/// <summary>Contains a bearer token issued after Google sign-in.</summary>
public sealed record AuthTokenResponse(string AccessToken, DateTimeOffset ExpiresAt);
