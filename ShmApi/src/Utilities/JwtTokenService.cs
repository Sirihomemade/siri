using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using ShmApi.Models;
using ShmApi.Services;

namespace ShmApi.Utilities;

public sealed class JwtTokenService(IConfiguration configuration) : ITokenService
{
    public AuthTokenResponse CreateToken(string subject, string email)
    {
        var signingKey = configuration["Authentication:Jwt:SigningKey"];
        if (string.IsNullOrWhiteSpace(signingKey) || Encoding.UTF8.GetByteCount(signingKey) < 32)
        {
            throw new InvalidOperationException(
                "Authentication:Jwt:SigningKey must be configured with at least 32 bytes.");
        }

        var now = DateTimeOffset.UtcNow;
        var expiresAt = now.AddMinutes(60);
        var issuer = configuration["Authentication:Jwt:Issuer"] ?? "ShmApi";
        var audience = configuration["Authentication:Jwt:Audience"] ?? "ShmApi";
        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)),
            SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(
            issuer,
            audience,
            CreateClaims(subject, email),
            now.UtcDateTime,
            expiresAt.UtcDateTime,
            credentials);

        return new AuthTokenResponse(new JwtSecurityTokenHandler().WriteToken(token), expiresAt);
    }

    private IEnumerable<Claim> CreateClaims(string subject, string email)
    {
        yield return new Claim(JwtRegisteredClaimNames.Sub, subject);
        yield return new Claim(JwtRegisteredClaimNames.Email, email);

        var administratorEmails = configuration
            .GetSection("Authentication:AdminEmails")
            .Get<string[]>() ?? [];
        if (administratorEmails.Any(administratorEmail =>
                string.Equals(administratorEmail.Trim(), email, StringComparison.OrdinalIgnoreCase)))
        {
            yield return new Claim(ClaimTypes.Role, "Admin");
        }
    }
}
