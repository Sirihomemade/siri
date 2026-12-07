using System.Net;
using System.Net.Mail;

namespace ShmApi.Services;

public interface IPasswordResetEmailSender
{
    bool IsConfigured { get; }
    string CreateResetUrl(string token);
    Task SendAsync(string recipient, string resetUrl, CancellationToken cancellationToken);
}

public sealed class SmtpPasswordResetEmailSender(IConfiguration configuration) : IPasswordResetEmailSender
{
    private string? Host => configuration["PasswordReset:Smtp:Host"];
    private string? FromEmail => configuration["PasswordReset:Smtp:FromEmail"];
    private string? BaseUrl => configuration["PasswordReset:BaseUrl"];

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(Host) &&
        !string.IsNullOrWhiteSpace(FromEmail) &&
        Uri.TryCreate(BaseUrl, UriKind.Absolute, out var baseUri) &&
        (baseUri.Scheme == Uri.UriSchemeHttps ||
         baseUri.Scheme == Uri.UriSchemeHttp && baseUri.IsLoopback);

    public string CreateResetUrl(string token)
    {
        if (!IsConfigured || !Uri.TryCreate(BaseUrl, UriKind.Absolute, out var baseUri))
        {
            throw new InvalidOperationException("Password reset email settings are incomplete.");
        }

        var applicationRoot = new Uri(baseUri.AbsoluteUri.TrimEnd('/') + "/", UriKind.Absolute);
        var resetUrl = new Uri(
            applicationRoot,
            $"account#resetToken={Uri.EscapeDataString(token)}");
        return resetUrl.AbsoluteUri;
    }

    public async Task SendAsync(string recipient, string resetUrl, CancellationToken cancellationToken)
    {
        if (!IsConfigured || !Uri.TryCreate(BaseUrl, UriKind.Absolute, out _))
        {
            throw new InvalidOperationException("Password reset email settings are incomplete.");
        }

        var fromName = configuration["PasswordReset:Smtp:FromName"] ?? "Siri's Home Mades";
        var port = configuration.GetValue<int?>("PasswordReset:Smtp:Port") ?? 587;
        var enableSsl = configuration.GetValue("PasswordReset:Smtp:EnableSsl", true);
        var username = configuration["PasswordReset:Smtp:Username"];
        var password = configuration["PasswordReset:Smtp:Password"];
        using var message = new MailMessage
        {
            From = new MailAddress(FromEmail!, fromName),
            Subject = "Reset your Siri's Home Mades password",
            Body = $"Use this secure link to choose a new password. It expires in 30 minutes.\n\n{resetUrl}\n\nIf you did not request this, you can ignore this email."
        };
        message.To.Add(new MailAddress(recipient));

        using var client = new SmtpClient(Host!, port)
        {
            EnableSsl = enableSsl,
            UseDefaultCredentials = false
        };
        if (!string.IsNullOrWhiteSpace(username))
        {
            client.Credentials = new NetworkCredential(username, password);
        }

        await client.SendMailAsync(message, cancellationToken);
    }
}
