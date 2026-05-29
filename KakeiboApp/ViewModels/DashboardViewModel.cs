using CommunityToolkit.Mvvm.ComponentModel;
using KakeiboApp.Models;
using KakeiboApp.Services;
using LiveChartsCore;
using LiveChartsCore.Defaults;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using SkiaSharp;
using System.Collections.ObjectModel;

namespace KakeiboApp.ViewModels;

public partial class DashboardViewModel : ObservableObject {
    private readonly DatabaseService _db;

    [ObservableProperty] private int _currentIncome;
    [ObservableProperty] private int _currentExpense;
    [ObservableProperty] private int _balance;
    [ObservableProperty] private int _budgetAmount;
    [ObservableProperty] private double _budgetRatio;
    [ObservableProperty] private bool _hasBudget;
    [ObservableProperty] private ObservableCollection<Transaction> _recentTransactions = [];

    // 棒グラフ
    [ObservableProperty] private ISeries[] _barSeries = [];
    [ObservableProperty] private Axis[] _barXAxes = [];

    // 円グラフ
    [ObservableProperty] private ISeries[] _pieSeries = [];

    public DashboardViewModel(DatabaseService db) => _db = db;

    public void Load() {
        var now = DateTime.Now;
        var year = now.Year;
        var month = now.Month;

        _db.ApplyRecurring(year, month);

        var monthly = _db.GetMonthlySummary(6);
        var category = _db.GetCategorySummary(year, month);
        var budgets = _db.GetBudgets(year, month);
        var recent = _db.GetRecentTransactions(10);

        var ym = $"{year}-{month:D2}";
        var cur = monthly.FirstOrDefault(m => m.YearMonth == ym);
        CurrentIncome = cur?.Income ?? 0;
        CurrentExpense = cur?.Expense ?? 0;
        Balance = CurrentIncome - CurrentExpense;

        var overall = budgets.FirstOrDefault(b => b.CategoryId == null);
        HasBudget = overall != null;
        BudgetAmount = overall?.Amount ?? 0;
        BudgetRatio = HasBudget && BudgetAmount > 0
            ? Math.Min(100, CurrentExpense * 100.0 / BudgetAmount)
            : 0;

        // 棒グラフ
        var labels = monthly.Select(m => m.YearMonth.Replace("-", "/")).ToArray();
        var incomes = monthly.Select(m => (double)m.Income).ToArray();
        var expenses = monthly.Select(m => (double)m.Expense).ToArray();

        BarSeries = [
            new ColumnSeries<double>
            {
                Name   = "収入",
                Values = incomes,
                Fill   = new SolidColorPaint(SKColor.Parse("#22C55E")),
            },
            new ColumnSeries<double>
            {
                Name   = "支出",
                Values = expenses,
                Fill   = new SolidColorPaint(SKColor.Parse("#EF4444")),
            },
        ];
        var axisPaint = new SolidColorPaint(SKColor.Parse(
            ThemeService.IsDarkMode ? "#94A3B8" : "#334155"
        ));

        BarXAxes = [new Axis { Labels = labels, TextSize = 11, LabelsPaint = axisPaint }];

        // 円グラフ
        PieSeries = category.Select(c => (ISeries)new PieSeries<ObservableValue> {
            Name = c.Name,
            Values = [new ObservableValue(c.Total)],
            Fill = new SolidColorPaint(!string.IsNullOrEmpty(c.Color) && SKColor.TryParse(c.Color, out var color) ? color : SKColors.Gray),
        }).ToArray();

        RecentTransactions = new ObservableCollection<Transaction>(recent);
    }
}
