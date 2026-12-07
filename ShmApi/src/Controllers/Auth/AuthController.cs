using System.Collections.Concurrent;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Net.Mail;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ShmApi.Dtos;
using ShmApi.Models;
using ShmApi.Services;

namespace ShmApi.Controllers.Auth;

[ApiController]
[Route("api/auth")]
public sealed class AuthController : ControllerBase
{
    private readonly IConfiguration _configuration;
    private readonly ITokenService _tokenService;
    private readonly IStorageService _storage;
    private readonly IPasswordResetEmailSender _passwordResetEmailSender;
    private readonly ILogger<AuthController> _logger;

    public AuthController(
        IConfiguration configuration,
        ITokenService tokenService,
        IStorageService storage,
        IPasswordResetEmailSender passwordResetEmailSender,
        ILogger<AuthController> logger)
    {
        _configuration = configuration;
        _tokenService = tokenService;
        _storage = storage;
        _passwordResetEmailSender = passwordResetEmailSender;
        _logger = logger;
    }

    [HttpGet("google/start")]
    [ProducesResponseType(StatusCodes.Status302Found)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public IActionResult Google()
    {
        if (!_configuration.GetValue<bool>("Authentication:Google:Enabled"))
        {
            return Problem(
                title: "Google OAuth is not configured.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        var properties = new AuthenticationProperties
        {
            RedirectUri = Url.ActionLink(nameof(GoogleCallback))
        };
        return Challenge(properties, GoogleDefaults.AuthenticationScheme);
    }

    [HttpGet("google/callback")]
    [ProducesResponseType<AuthTokenResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AuthTokenResponse>> GoogleCallback(
        CancellationToken cancellationToken)
    {
        var externalLogin = await HttpContext.AuthenticateAsync("External");
        if (!externalLogin.Succeeded || externalLogin.Principal is null)
        {
            return Unauthorized();
        }

        var subject = externalLogin.Principal.FindFirstValue(ClaimTypes.NameIdentifier);
        var email = externalLogin.Principal.FindFirstValue(ClaimTypes.Email);
        if (string.IsNullOrWhiteSpace(subject) || string.IsNullOrWhiteSpace(email))
        {
            return Unauthorized();
        }

        await HttpContext.SignOutAsync("External");
        var token = _tokenService.CreateToken(subject, email);
        return Ok(token);
    }

    [HttpGet("google/config")]
    public ActionResult<GoogleConfigResponse> GetGoogleConfig()
    {
        var clientId = _configuration["GOOGLE_CLIENT_ID"];
        var clientSecret = _configuration["GOOGLE_CLIENT_SECRET"];
        return Ok(new GoogleConfigResponse
        {
            Configured = !string.IsNullOrEmpty(clientId) && !string.IsNullOrEmpty(clientSecret)
        });
    }

    [HttpGet("google")]
    public ActionResult GoogleLogin()
    {
        var clientId = _configuration["GOOGLE_CLIENT_ID"];
        if (string.IsNullOrEmpty(clientId))
        {
            return StatusCode(503, new { error = "Google sign-in is not configured." });
        }

        var redirectUri = $"{_configuration["APP_BASE_URL"] ?? "http://localhost:5173"}/auth/google/callback";
        var scope = "openid email profile";
        var googleAuthUrl = $"https://accounts.google.com/o/oauth2/v2/auth?client_id={clientId}&redirect_uri={Uri.EscapeDataString(redirectUri)}&response_type=code&scope={Uri.EscapeDataString(scope)}&access_type=offline&prompt=consent";
        return Redirect(googleAuthUrl);
    }

    [HttpPost("google/exchange")]
    public ActionResult<GoogleExchangeResponse> GoogleExchange([FromBody] object request) =>
        StatusCode(503, new { error = "Google sign-in exchange is not implemented." });

    [HttpPost("register")]
    public async Task<ActionResult> Register([FromBody] RegisterRequest request)
    {
        var normalizedFirstName = request.FirstName.Trim();
        var normalizedLastName = request.LastName.Trim();
        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var normalizedPhone = request.Phone.Trim();
        var normalizedPassword = request.Password;
        var normalizedConfirmation = request.ConfirmPassword;

        if (string.IsNullOrEmpty(normalizedFirstName) || normalizedFirstName.Length > 80 ||
            string.IsNullOrEmpty(normalizedLastName) || normalizedLastName.Length > 80 ||
            normalizedEmail.Length > 320 || !IsValidEmail(normalizedEmail) ||
            normalizedPhone.Length > 64 || CountDigits(normalizedPhone) is < 7 or > 15 ||
            normalizedPassword.Length < 8 || normalizedPassword.Length > 128 ||
            normalizedPassword != normalizedConfirmation)
        {
            return BadRequest(new { error = "Enter your first and last name, a valid email and phone number, and matching passwords of at least 8 characters." });
        }

        var customers = await _storage.GetCustomersAsync();
        if (customers.Any(customer => customer.Email == normalizedEmail))
        {
            return Conflict(new { error = "An account with that email already exists." });
        }

        var adminEmail = _configuration["ADMIN_EMAIL"]?.Trim().ToLowerInvariant() ?? string.Empty;
        var adminSetupKey = _configuration["ADMIN_SETUP_KEY"];
        var role = !string.IsNullOrEmpty(adminSetupKey) &&
            adminEmail == normalizedEmail &&
            request.AdminSetupKey == adminSetupKey
            ? "admin"
            : "customer";
        var customer = new Models.Customer
        {
            Id = $"c-{Guid.NewGuid():N}"[..12],
            Name = $"{normalizedFirstName} {normalizedLastName}",
            Email = normalizedEmail,
            Phone = normalizedPhone,
            PasswordHash = HashPassword(normalizedPassword),
            Role = role,
            CreatedAt = DateTime.UtcNow
        };

        customers.Add(customer);
        await _storage.SaveCustomersAsync(customers);

        return StatusCode(201, new AuthResponse
        {
            Customer = ToCustomerDto(customer),
            Token = CreateSession(customer.Email, customer.Id, role)
        });
    }

    [HttpPost("login")]
    public async Task<ActionResult> Login([FromBody] LoginRequest request)
    {
        if (request.Password.Length > 128)
        {
            return Unauthorized(new { error = "Username/email or password is incorrect." });
        }

        var identifier = !string.IsNullOrWhiteSpace(request.Username)
            ? request.Username.Trim()
            : (request.Email ?? string.Empty).Trim();
        var adminEmail = _configuration["ADMIN_EMAIL"]?.Trim().ToLowerInvariant() ?? string.Empty;
        var customers = await _storage.GetCustomersAsync();
        var customer = customers.FirstOrDefault(item =>
            string.Equals(item.Email, identifier, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(item.Username, identifier, StringComparison.OrdinalIgnoreCase));

        if (customer is null || !VerifyPassword(request.Password, customer.PasswordHash))
        {
            return Unauthorized(new { error = "Username/email or password is incorrect." });
        }

        var adminSetupKey = _configuration["ADMIN_SETUP_KEY"];
        if (!string.IsNullOrEmpty(adminSetupKey) &&
            adminEmail == customer.Email &&
            request.AdminSetupKey == adminSetupKey &&
            customer.Role != "admin")
        {
            customer.Role = "admin";
            await _storage.SaveCustomersAsync(customers);
        }

        return Ok(new AuthResponse
        {
            Customer = ToCustomerDto(customer),
            Token = CreateSession(customer.Email, customer.Id, customer.Role)
        });
    }

    [HttpPost("forgot-password")]
    [EnableRateLimiting("PasswordReset")]
    public async Task<ActionResult> ForgotPassword(
        [FromBody] ForgotPasswordRequest request,
        CancellationToken cancellationToken)
    {
        if (!_passwordResetEmailSender.IsConfigured)
        {
            return StatusCode(
                StatusCodes.Status503ServiceUnavailable,
                new { error = "Password reset email is not configured. Please contact support." });
        }

        var email = request.Email.Trim().ToLowerInvariant();
        if (email.Length > 320 || !IsValidEmail(email))
        {
            return Accepted(new { message = "If an account exists for that email, a reset link is on its way." });
        }

        var customers = await _storage.GetCustomersAsync();
        var customer = customers.FirstOrDefault(item =>
            string.Equals(item.Email, email, StringComparison.OrdinalIgnoreCase));
        if (customer is null)
        {
            return Accepted(new { message = "If an account exists for that email, a reset link is on its way." });
        }

        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
        customer.PasswordResetTokenHash = HashPasswordResetToken(token);
        customer.PasswordResetExpiresAt = DateTime.UtcNow.AddMinutes(30);
        await _storage.SaveCustomersAsync(customers);

        try
        {
            await _passwordResetEmailSender.SendAsync(
                customer.Email,
                _passwordResetEmailSender.CreateResetUrl(token),
                cancellationToken);
        }
        catch (SmtpException exception)
        {
            _logger.LogError(
                exception,
                "Could not send a password reset email for customer {CustomerId}.",
                customer.Id);
        }

        return Accepted(new { message = "If an account exists for that email, a reset link is on its way." });
    }

    [HttpPost("reset-password")]
    [EnableRateLimiting("PasswordReset")]
    public async Task<ActionResult> ResetPassword(
        [FromBody] ResetPasswordRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Token) ||
            request.Token.Length > 128 ||
            request.Password.Length < 8 ||
            request.Password.Length > 128 ||
            request.Password != request.ConfirmPassword)
        {
            return BadRequest(new { error = "Enter a valid reset link and matching passwords of at least 8 characters." });
        }

        var tokenHash = HashPasswordResetToken(request.Token);
        var customers = await _storage.GetCustomersAsync();
        var customer = customers.FirstOrDefault(item =>
            item.PasswordResetTokenHash is not null &&
            item.PasswordResetExpiresAt > DateTime.UtcNow &&
            CryptographicOperations.FixedTimeEquals(
                Encoding.ASCII.GetBytes(item.PasswordResetTokenHash),
                Encoding.ASCII.GetBytes(tokenHash)));
        if (customer is null)
        {
            return BadRequest(new { error = "This password reset link is invalid or has expired. Request a new one." });
        }

        customer.PasswordHash = HashPassword(request.Password);
        customer.PasswordResetTokenHash = null;
        customer.PasswordResetExpiresAt = null;
        await _storage.SaveCustomersAsync(customers);
        SessionStore.RemoveSessionsForUser(customer.Id);

        return Ok(new { message = "Your password has been updated. Sign in with your new password." });
    }

    [HttpGet("me")]
    public async Task<ActionResult> GetMe()
    {
        var token = GetBearerToken();
        if (string.IsNullOrEmpty(token))
        {
            return Unauthorized(new { error = "Sign in to continue." });
        }

        var session = SessionStore.GetSession(token);
        if (session is null || session.ExpiresAt <= DateTime.UtcNow)
        {
            SessionStore.RemoveSession(token);
            return Unauthorized(new { error = "Sign in to continue." });
        }

        var customers = await _storage.GetCustomersAsync();
        var customer = customers.FirstOrDefault(item => item.Email == session.Email);
        return customer is null
            ? Unauthorized(new { error = "Sign in to continue." })
            : Ok(ToCustomerDto(customer));
    }

    [HttpPost("logout")]
    public ActionResult Logout()
    {
        var token = GetBearerToken();
        if (!string.IsNullOrEmpty(token))
        {
            SessionStore.RemoveSession(token);
        }

        return NoContent();
    }

    [Authorize(Policy = "Administrators")]
    [HttpPatch("admin/username")]
    public async Task<ActionResult<CustomerDto>> UpdateAdminUsername(
        [FromBody] UpdateAdminUsernameRequest request)
    {
        var adminId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(adminId))
        {
            return Unauthorized();
        }

        var username = (request.Username ?? string.Empty).Trim().ToLowerInvariant();
        if (!IsValidUsername(username))
        {
            return BadRequest(new { error = "Username must be 3-32 letters, numbers, dots, underscores, or hyphens." });
        }

        var customers = await _storage.GetCustomersAsync();
        var admin = customers.FirstOrDefault(customer =>
            customer.Id == adminId && customer.Role == "admin");
        if (admin is null)
        {
            return Unauthorized();
        }

        if (customers.Any(customer =>
                customer.Id != admin.Id &&
                string.Equals(customer.Username, username, StringComparison.OrdinalIgnoreCase)))
        {
            return Conflict(new { error = "An account with that username already exists." });
        }

        admin.Username = username;
        await _storage.SaveCustomersAsync(customers);
        return Ok(ToCustomerDto(admin));
    }

    [HttpPost("admin/bootstrap")]
    public async Task<ActionResult> BootstrapAdmin([FromBody] BootstrapAdminRequest request)
    {
        var bootstrapKey = _configuration["ADMIN_BOOTSTRAP_KEY"];
        if (string.IsNullOrEmpty(bootstrapKey))
        {
            return StatusCode(503, new { error = "CRM administrator setup is not configured." });
        }

        if (request.BootstrapKey != bootstrapKey)
        {
            return Forbid();
        }

        var customers = await _storage.GetCustomersAsync();
        if (customers.Any(customer => customer.Role == "admin"))
        {
            return Conflict(new { error = "A CRM administrator has already been created." });
        }

        var email = (request.Email ?? string.Empty).Trim().ToLowerInvariant();
        var username = (request.Username ?? string.Empty).Trim().ToLowerInvariant();
        var password = request.Password;
        if (!IsValidEmail(email) || !IsValidUsername(username) ||
            password.Length < 12 || password.Length > 128 ||
            password != request.ConfirmPassword)
        {
            return BadRequest(new { error = "Enter a valid admin username and email, and matching passwords of 12-128 characters." });
        }

        if (customers.Any(customer =>
                string.Equals(customer.Email, email, StringComparison.OrdinalIgnoreCase)))
        {
            return Conflict(new { error = "An account with that email already exists." });
        }

        if (customers.Any(customer =>
                string.Equals(customer.Username, username, StringComparison.OrdinalIgnoreCase)))
        {
            return Conflict(new { error = "An account with that username already exists." });
        }

        var admin = new Models.Customer
        {
            Id = $"a-{Guid.NewGuid():N}"[..18],
            Name = string.IsNullOrEmpty(request.Name) ? email : request.Name.Trim(),
            Username = username,
            Email = email,
            PasswordHash = HashPassword(password),
            Role = "admin",
            CreatedAt = DateTime.UtcNow
        };
        customers.Add(admin);
        await _storage.SaveCustomersAsync(customers);

        return StatusCode(201, new AuthResponse
        {
            Customer = ToCustomerDto(admin),
            Token = CreateSession(admin.Email, admin.Id, admin.Role)
        });
    }

    private string? GetBearerToken()
    {
        var authorization = Request.Headers.Authorization.ToString();
        return authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? authorization["Bearer ".Length..].Trim()
            : null;
    }

    private static CustomerDto ToCustomerDto(Models.Customer customer) => new()
    {
        Id = customer.Id,
        Name = customer.Name,
        Username = customer.Username,
        Email = customer.Email,
        Phone = customer.Phone,
        Address = customer.Address,
        Role = customer.Role,
        CreatedAt = customer.CreatedAt
    };

    private static string CreateSession(string email, string userId, string role)
    {
        var token = Guid.NewGuid().ToString("N");
        SessionStore.SetSession(token, email, userId, role);
        return token;
    }

    private static string HashPassword(string password)
    {
        var salt = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        var hash = Rfc2898DeriveBytes.Pbkdf2(
            password,
            Encoding.UTF8.GetBytes(salt),
            64000,
            HashAlgorithmName.SHA1,
            64);
        return $"{salt}:{Convert.ToHexString(hash).ToLowerInvariant()}";
    }

    private static string HashPasswordResetToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

    private static bool VerifyPassword(string password, string? passwordHash)
    {
        if (string.IsNullOrEmpty(passwordHash))
        {
            return false;
        }

        var parts = passwordHash.Split(':');
        if (parts.Length != 2)
        {
            return false;
        }

        byte[] expected;
        try
        {
            expected = Convert.FromHexString(parts[1]);
        }
        catch (FormatException)
        {
            return false;
        }

        var actual = Rfc2898DeriveBytes.Pbkdf2(
            password,
            Encoding.UTF8.GetBytes(parts[0]),
            64000,
            HashAlgorithmName.SHA1,
            64);
        return expected.Length == actual.Length &&
            CryptographicOperations.FixedTimeEquals(expected, actual);
    }

    private static bool IsValidEmail(string email)
    {
        try
        {
            return new System.Net.Mail.MailAddress(email).Address == email;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static bool IsValidUsername(string username) =>
        username.Length is >= 3 and <= 32 &&
        char.IsAsciiLetterOrDigit(username[0]) &&
        char.IsAsciiLetterOrDigit(username[^1]) &&
        username.All(character =>
            char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-');

    private static int CountDigits(string phone) => phone.Count(char.IsDigit);
}

public class GoogleConfigResponse
{
    public bool Configured { get; set; }
}

public class GoogleExchangeResponse
{
    public CustomerDto Customer { get; set; } = new();
    public string Token { get; set; } = string.Empty;
}

public static class SessionStore
{
    private static readonly ConcurrentDictionary<string, SessionData> Sessions = new();

    public static void SetSession(string token, string email, string userId, string role) =>
        Sessions[token] = new SessionData
        {
            Email = email,
            UserId = userId,
            Role = role,
            ExpiresAt = DateTime.UtcNow.AddHours(8)
        };

    public static SessionData? GetSession(string token) =>
        Sessions.TryGetValue(token, out var session) ? session : null;

    public static void RemoveSession(string token) => Sessions.TryRemove(token, out _);

    public static void RemoveSessionsForUser(string userId)
    {
        foreach (var session in Sessions)
        {
            if (session.Value.UserId == userId)
            {
                Sessions.TryRemove(session.Key, out _);
            }
        }
    }
}

public class SessionData
{
    public string Email { get; set; } = string.Empty;
    public string UserId { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }
}
