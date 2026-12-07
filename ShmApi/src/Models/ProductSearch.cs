namespace ShmApi.Models;

public class ProductSearch
{
    public string ProductId { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public string SearchDate { get; set; } = string.Empty;
    public string VisitorHash { get; set; } = string.Empty;
    public string SearchTerm { get; set; } = string.Empty;
    public int SearchCount { get; set; }
    public string LastSearchedAt { get; set; } = string.Empty;
}