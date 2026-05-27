namespace KakeiboApp.Models;

public class Category
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Type { get; set; } = "expense";
    public string Color { get; set; } = "#EF4444";
    public int IsDefault { get; set; }
    public int SortOrder { get; set; }
}
