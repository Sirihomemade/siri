namespace ShmApi.Models;

public sealed class StorefrontFooterSettings
{
    public string NewsletterEmail { get; set; } = string.Empty;
    public List<StorefrontSocialLink> SocialLinks { get; set; } = [];
}

public sealed class StorefrontSocialLink
{
    public string Id { get; set; } = string.Empty;
    public string Platform { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
}
