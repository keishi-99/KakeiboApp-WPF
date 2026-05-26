namespace KakeiboApp.Models;

public class RecurringTransaction
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public int Amount { get; set; }
    public string Type { get; set; } = "expense";
    public int CategoryId { get; set; }
    public int DayOfMonth { get; set; }
    public int IsActive { get; set; } = 1;
    public string? Memo { get; set; }
    public string CategoryName { get; set; } = "";
    public string CategoryColor { get; set; } = "";
}
