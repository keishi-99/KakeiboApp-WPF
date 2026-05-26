using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KakeiboApp.Models;
using KakeiboApp.Services;
using System.Collections.ObjectModel;

namespace KakeiboApp.ViewModels;

public class CategoryBreakdownItem
{
    public string Name       { get; set; } = "";
    public string Color      { get; set; } = "";
    public int    Amount     { get; set; }
    public double Ratio      { get; set; }
    public string RatioLabel => $"{Ratio:0.#}%";
}

public partial class CategoryAnalysisViewModel : ObservableObject
{
    private readonly DatabaseService _db;

    [ObservableProperty] private int _year  = DateTime.Now.Year;
    [ObservableProperty] private int _month = DateTime.Now.Month;

    [ObservableProperty] private ObservableCollection<CategoryBreakdownItem> _monthlyExpenses = [];
    [ObservableProperty] private ObservableCollection<CategoryBreakdownItem> _monthlyIncomes  = [];
    [ObservableProperty] private ObservableCollection<CategoryBreakdownItem> _annualExpenses  = [];
    [ObservableProperty] private ObservableCollection<CategoryBreakdownItem> _annualIncomes   = [];

    public CategoryAnalysisViewModel(DatabaseService db) => _db = db;

    public void Load()
    {
        LoadMonthly();
        LoadAnnual();
    }

    private void LoadMonthly()
    {
        var expenses = _db.GetCategorySummaryByType(Year, Month, "expense");
        var incomes  = _db.GetCategorySummaryByType(Year, Month, "income");
        MonthlyExpenses = BuildBreakdown(expenses);
        MonthlyIncomes  = BuildBreakdown(incomes);
    }

    private void LoadAnnual()
    {
        AnnualExpenses = BuildBreakdown(_db.GetAnnualCategorySummary(Year, "expense"));
        AnnualIncomes  = BuildBreakdown(_db.GetAnnualCategorySummary(Year, "income"));
    }

    private static ObservableCollection<CategoryBreakdownItem> BuildBreakdown(List<CategorySummary> items)
    {
        var total = items.Sum(c => c.Total);
        return new ObservableCollection<CategoryBreakdownItem>(
            items.Select(c => new CategoryBreakdownItem
            {
                Name   = c.Name,
                Color  = c.Color,
                Amount = c.Total,
                Ratio  = total > 0 ? Math.Round(c.Total * 100.0 / total, 1) : 0,
            })
        );
    }

    partial void OnYearChanged(int value)  => Load();
    partial void OnMonthChanged(int value) => LoadMonthly();

    [RelayCommand] private void PrevYear() => Year--;
    [RelayCommand] private void NextYear() => Year++;

    [RelayCommand]
    private void PrevMonth()
    {
        if (Month == 1) SetYearMonth(Year - 1, 12);
        else Month--;
    }

    [RelayCommand]
    private void NextMonth()
    {
        if (Month == 12) SetYearMonth(Year + 1, 1);
        else Month++;
    }

    private void SetYearMonth(int year, int month)
    {
#pragma warning disable MVVMTK0034
        _year  = year;
        _month = month;
#pragma warning restore MVVMTK0034
        OnPropertyChanged(nameof(Year));
        OnPropertyChanged(nameof(Month));
        Load();
    }
}
