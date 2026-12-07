namespace ShmApi.Models;

public class StorefrontAnnouncement
{
    public bool Enabled { get; set; } = true;
    public int Height { get; set; } = 46;
    public int SpeedSeconds { get; set; } = 42;
    public string BackgroundColor { get; set; } = "#173d21";
    public string TextColor { get; set; } = "#f8f2d8";
    public int FontSize { get; set; } = 11;
    public List<AnnouncementItem> Items { get; set; } =
    [
        new()
        {
            Id = "care",
            Text = "Traditional sweets & pickles, made with care",
            Image = "",
            Link = ""
        },
        new()
        {
            Id = "shipping",
            Text = "Free shipping over ₹999",
            Image = "",
            Link = ""
        },
        new()
        {
            Id = "homemade",
            Text = "Pure & Homemade",
            Image = "",
            Link = ""
        },
        new()
        {
            Id = "tradition",
            Text = "Taste the Tradition",
            Image = "",
            Link = ""
        }
    ];
}

public class AnnouncementItem
{
    public string Id { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
    public string Image { get; set; } = string.Empty;
    public string Link { get; set; } = string.Empty;
}
