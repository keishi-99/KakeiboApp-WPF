using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KakeiboApp.Models;
using KakeiboApp.Services;
using System.Collections.ObjectModel;

namespace KakeiboApp.ViewModels;

public class CategoryBudgetItem : ObservableObject
{
    public Category Category { get; set; } = new();
    public int BudgetAmount  { get; set; }
    public int Actual        { get; set; }
    public double Ratio      => BudgetAmount > 0 ? Math.Min(1.0, (double)Actual / BudgetAmount) : 0;
    public bool HasBudget    => BudgetAmount > 0;

    private string _inputText = "";
    public string InputText
    {
        get => _inputText;
        set { _inputText = value; OnPropertyChanged(); }
    }
}

public partial class BudgetViewModel : ObservableObject
{
    private readonly DatabaseService _db;

    [ObservableProperty] private int _year  = DateTime.Now.Year;
    [ObservableProperty] private int _month = DateTime.Now.Month;

    [ObservableProperty] private string _overallInput = "";
    [ObservableProperty] private int    _overallBudgetAmount;
    [ObservableProperty] private int    _totalExpense;
    [ObservableProperty] private double _overallRatio;
    [ObservableProperty] private bool   _hasOverallBudget;

    [ObservableProperty] private ObservableCollection<CategoryBudgetItem> _categoryItems = [];

    public BudgetViewModel(DatabaseService db) => _db = db;

    public void Load()
    {
        var budgets  = _db.GetBudgets(Year, Month);
        var cats     = _db.GetCategories().Where(c => c.Type == "expense").ToList();
        var summary  = _db.GetCategorySummary(Year, Month);

        var overall  = budgets.FirstOrDefault(b => b.CategoryId == null);
        HasOverallBudget   = overall != null;
        OverallBudgetAmount = overall?.Amount ?? 0;
        OverallInput       = overall != null ? overall.Amount.ToString() : "";

        TotalExpense = summary.Sum(s => s.Total);
        OverallRatio = HasOverallBudget && OverallBudgetAmount > 0
            ? Math.Min(1.0, (double)TotalExpense / OverallBudgetAmount)
            : 0;

        var items = cats.Select(cat =>
        {
            var bud    = budgets.FirstOrDefault(b => b.CategoryId == cat.Id);
            var actual = summary.FirstOrDefault(s => s.CategoryId == cat.Id)?.Total ?? 0;
            return new CategoryBudgetItem
            {
                Category     = cat,
                BudgetAmount = bud?.Amount ?? 0,
                Actual       = actual,
                InputText    = bud != null ? bud.Amount.ToString() : "",
            };
        }).ToList();

        CategoryItems = new ObservableCollection<CategoryBudgetItem>(items);
    }

    partial void OnYearChanged(int value)  => Load();
    partial void OnMonthChanged(int value) => Load();

    [RelayCommand]
    private void PrevMonth()
    {
        if (Month == 1) { Year--; Month = 12; }
        else Month--;
    }

    [RelayCommand]
    private void NextMonth()
    {
        if (Month == 12) { Year++; Month = 1; }
        else Month++;
    }

    [RelayCommand]
    private void SaveOverall()
    {
        if (!int.TryParse(OverallInput, out var amount) || amount <= 0) return;
        _db.SetBudget(Year, Month, null, amount);
        Load();
    }

    [RelayCommand]
    private void SaveCategoryBudget(CategoryBudgetItem item)
    {
        if (!int.TryParse(item.InputText, out var amount) || amount <= 0) return;
        _db.SetBudget(Year, Month, item.Category.Id, amount);
        Load();
    }
}
