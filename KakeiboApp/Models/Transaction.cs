namespace KakeiboApp.Models;

public class Transaction
{
    public int Id { get; set; }
    public string Date { get; set; } = "";
    public int Amount { get; set; }
    public string Type { get; set; } = "expense";
    public int CategoryId { get; set; }
    public string? Memo { get; set; }
    public int? RecurringId { get; set; }
    public string CreatedAt { get; set; } = "";
    public string CategoryName { get; set; } = "";
    public string CategoryColor { get; set; } = "";
    // 支払い方法（任意。未設定の場合は null）
    public int?   PaymentMethodId   { get; set; }
    public string? PaymentMethodName { get; set; }
}
