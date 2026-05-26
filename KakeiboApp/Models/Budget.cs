namespace KakeiboApp.Models;

public class Budget
{
    public int Id { get; set; }
    public int Year { get; set; }
    public int Month { get; set; }
    public int? CategoryId { get; set; }
    public int Amount { get; set; }
}
