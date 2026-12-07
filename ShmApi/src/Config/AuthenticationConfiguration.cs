using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using ShmApi.Controllers.Auth;
using ShmApi.Services;
using ShmApi.Utilities;

namespace ShmApi.Config;

public static class AuthenticationConfiguration
{
    public static IServiceCollection AddShmAuthentication(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var issuer = configuration["Authentication:Jwt:Issuer"] ?? "ShmApi";
        var audience = configuration["Authentication:Jwt:Audience"] ?? "ShmApi";
        var signingKey = configuration["Authentication:Jwt:SigningKey"];

        var authentication = services
            .AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
                options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
            })
            .AddJwtBearer(options =>
            {
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = issuer,
                    ValidateAudience = true,
                    ValidAudience = audience,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = string.IsNullOrWhiteSpace(signingKey)
                        ? null
                        : new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)),
                    ClockSkew = TimeSpan.FromMinutes(1)
                };
                options.Events = new JwtBearerEvents
                {
                    OnMessageReceived = context =>
                    {
                        var authorization = context.Request.Headers.Authorization.ToString();
                        if (!authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                        {
                            return Task.CompletedTask;
                        }

                        var token = authorization["Bearer ".Length..].Trim();
                        var session = SessionStore.GetSession(token);
                        if (session is null)
                        {
                            return Task.CompletedTask;
                        }

                        if (session.ExpiresAt <= DateTime.UtcNow)
                        {
                            SessionStore.RemoveSession(token);
                            return Task.CompletedTask;
                        }

                        var claims = new[]
                        {
                            new Claim(ClaimTypes.NameIdentifier, session.UserId),
                            new Claim(ClaimTypes.Name, session.Email),
                            new Claim(ClaimTypes.Email, session.Email),
                            new Claim(ClaimTypes.Role, session.Role.Equals("admin", StringComparison.OrdinalIgnoreCase)
                                ? "Admin"
                                : session.Role)
                        };
                        context.Principal = new ClaimsPrincipal(
                            new ClaimsIdentity(claims, JwtBearerDefaults.AuthenticationScheme));
                        context.Success();
                        return Task.CompletedTask;
                    }
                };
            })
            .AddCookie("External");

        if (configuration.GetValue<bool>("Authentication:Google:Enabled"))
        {
            var clientId = configuration["Authentication:Google:ClientId"];
            var clientSecret = configuration["Authentication:Google:ClientSecret"];

            if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(clientSecret))
            {
                throw new InvalidOperationException(
                    "Google OAuth is enabled but its client ID or client secret is missing.");
            }

            authentication.AddGoogle(GoogleDefaults.AuthenticationScheme, options =>
            {
                options.ClientId = clientId;
                options.ClientSecret = clientSecret;
                options.SignInScheme = "External";
            });
        }

        services.AddScoped<ITokenService, JwtTokenService>();
        services.AddAuthorization(options =>
        {
            options.AddPolicy("Administrators", policy =>
                policy.RequireAuthenticatedUser().RequireRole("Admin"));
        });
        return services;
    }
}
