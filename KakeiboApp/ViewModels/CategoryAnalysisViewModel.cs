using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KakeiboApp.Models;
using KakeiboApp.Services;
using LiveChartsCore;
using LiveChartsCore.Defaults;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using SkiaSharp;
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

    [ObservableProperty] private DateTime _currentDate = new(DateTime.Now.Year, DateTime.Now.Month, 1);

    [ObservableProperty] private ObservableCollection<CategoryBreakdownItem> _monthlyExpenses = [];
    [ObservableProperty] private ObservableCollection<CategoryBreakdownItem> _monthlyIncomes  = [];
    [ObservableProperty] private ObservableCollection<CategoryBreakdownItem> _annualExpenses  = [];
    [ObservableProperty] private ObservableCollection<CategoryBreakdownItem> _annualIncomes   = [];

    [ObservableProperty] private ISeries[] _expensePieSeries = [];
    [ObservableProperty] private ISeries[] _incomePieSeries  = [];

    public int Year  => CurrentDate.Year;
    public int Month => CurrentDate.Month;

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
        MonthlyExpenses  = BuildBreakdown(expenses);
        MonthlyIncomes   = BuildBreakdown(incomes);
        ExpensePieSeries = BuildPieSeries(expenses);
        IncomePieSeries  = BuildPieSeries(incomes);
    }

    private void LoadAnnual()
    {
        AnnualExpenses = BuildBreakdown(_db.GetAnnualCategorySummary(Year, "expense"));
        AnnualIncomes  = BuildBreakdown(_db.GetAnnualCategorySummary(Year, "income"));
    }

    private static ISeries[] BuildPieSeries(List<CategorySummary> items) =>
        items.Select(c => (ISeries)new PieSeries<ObservableValue>
        {
            Name   = c.Name,
            Values = [new ObservableValue(c.Total)],
            Fill   = new SolidColorPaint(!string.IsNullOrEmpty(c.Color) && SKColor.TryParse(c.Color, out var color) ? color : SKColors.Gray),
        }).ToArray();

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

    partial void OnCurrentDateChanged(DateTime value)
    {
        OnPropertyChanged(nameof(Year));
        OnPropertyChanged(nameof(Month));
        Load();
    }

    [RelayCommand] private void PrevYear()  => CurrentDate = CurrentDate.AddYears(-1);
    [RelayCommand] private void NextYear()  => CurrentDate = CurrentDate.AddYears(1);
    [RelayCommand] private void PrevMonth() => CurrentDate = CurrentDate.AddMonths(-1);
    [RelayCommand] private void NextMonth() => CurrentDate = CurrentDate.AddMonths(1);
}
