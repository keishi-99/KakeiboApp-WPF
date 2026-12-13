using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KakeiboApp.Models;
using KakeiboApp.Services;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using SkiaSharp;
using System.Collections.ObjectModel;

namespace KakeiboApp.ViewModels;

public class MonthlyRow {
    public string Label { get; set; } = "";
    public int Income { get; set; }
    public int Expense { get; set; }
    public int Balance => Income - Expense;
    public bool HasData => Income > 0 || Expense > 0;
}

public partial class ReportViewModel : ObservableObject {
    private readonly DatabaseService _db;

    [ObservableProperty] private int _year = DateTime.Now.Year;

    [ObservableProperty] private int _totalIncome;
    [ObservableProperty] private int _totalExpense;
    [ObservableProperty] private int _totalBalance;

    [ObservableProperty] private ISeries[] _lineSeries = [];
    [ObservableProperty] private Axis[] _lineXAxes = [];
    [ObservableProperty] private ISeries[] _barSeries = [];
    [ObservableProperty] private Axis[] _barXAxes = [];

    [ObservableProperty] private ObservableCollection<MonthlyRow> _monthlyRows = [];

    private static readonly string[] MonthLabels =
        ["1月", "2月", "3月", "4月", "5月", "6月", "7月", "8月", "9月", "10月", "11月", "12月"];

    // ===== 比較グラフ（前年比・予算と実績・固定費と変動費） =====
    [ObservableProperty] private ISeries[] _comparisonSeries = [];
    [ObservableProperty] private Axis[] _comparisonXAxes = [];
    [ObservableProperty] private ISeries[] _budgetSeries = [];
    [ObservableProperty] private Axis[] _budgetXAxes = [];
    [ObservableProperty] private ISeries[] _fixedVariableSeries = [];
    [ObservableProperty] private Axis[] _fixedVariableXAxes = [];

    public ReportViewModel(DatabaseService db) => _db = db;

    public void Load() {
        var summary = _db.GetAnnualSummary(Year);

        TotalIncome = summary.Sum(s => s.Income);
        TotalExpense = summary.Sum(s => s.Expense);
        TotalBalance = TotalIncome - TotalExpense;

        LoadComparisonCharts(summary);

        var incomes = new double[12];
        var expenses = new double[12];
        var balances = new double[12];
        var rows = new MonthlyRow[12];

        for (var i = 0; i < 12; i++) {
            var ym = $"{Year}-{(i + 1):D2}";
            var row = summary.FirstOrDefault(s => s.YearMonth == ym);
            incomes[i] = row?.Income ?? 0;
            expenses[i] = row?.Expense ?? 0;
            balances[i] = (row?.Income ?? 0) - (row?.Expense ?? 0);
            rows[i] = new MonthlyRow {
                Label = MonthLabels[i],
                Income = row?.Income ?? 0,
                Expense = row?.Expense ?? 0,
            };
        }

        MonthlyRows = new ObservableCollection<MonthlyRow>(rows);

        var greenPaint = new SolidColorPaint(SKColor.Parse("#22C55E"));
        var redPaint = new SolidColorPaint(SKColor.Parse("#EF4444"));
        var bluePaint = new SolidColorPaint(SKColor.Parse("#3B82F6"));

        LineSeries = [
            new LineSeries<double> { Name = "収入", Values = incomes,  Stroke = greenPaint, GeometryStroke = greenPaint, Fill = null },
            new LineSeries<double> { Name = "支出", Values = expenses, Stroke = redPaint,   GeometryStroke = redPaint,   Fill = null },
            new LineSeries<double> { Name = "収支", Values = balances, Stroke = bluePaint,  GeometryStroke = bluePaint,  Fill = null, LineSmoothness = 0 },
        ];

        BarSeries = [
            new ColumnSeries<double> { Name = "収入", Values = incomes,  Fill = greenPaint },
            new ColumnSeries<double> { Name = "支出", Values = expenses, Fill = redPaint   },
        ];

        var axisPaint = new SolidColorPaint(SKColor.Parse(
            ThemeService.IsDarkMode ? "#94A3B8" : "#334155"
        ));

        LineXAxes = [new Axis { Labels = MonthLabels, TextSize = 11, LabelsPaint = axisPaint }];
        BarXAxes = [new Axis { Labels = MonthLabels, TextSize = 11, LabelsPaint = axisPaint }];
    }

    // 前年比・予算と実績・固定費と変動費の3つのグラフを作る
    private void LoadComparisonCharts(List<MonthlySummary> summary) {
        var expenses = ToMonthlyValues(summary, s => s.Expense);

        // 支出の前年比較（前年にデータがない月は 0）
        var lastYearExpenses = ToMonthlyValues(_db.GetAnnualSummary(Year - 1), s => s.Expense);
        ComparisonSeries = [
            new ColumnSeries<double> { Name = $"{Year - 1}年", Values = lastYearExpenses, Fill = CreatePaint("#94A3B8") },
            new ColumnSeries<double> { Name = $"{Year}年",     Values = expenses,         Fill = CreatePaint("#EF4444") },
        ];
        ComparisonXAxes = CreateMonthAxes();

        // 予算と実績（月間合計予算が未設定の月は null にして、棒を出さない）
        var budgets = _db.GetAnnualOverallBudgets(Year);
        var budgetValues = new double?[12];
        for (var i = 0; i < 12; i++) {
            budgetValues[i] = budgets.TryGetValue(i + 1, out var amount) && amount > 0 ? amount : null;
        }
        BudgetSeries = [
            new ColumnSeries<double?> { Name = "予算", Values = budgetValues, Fill = CreatePaint("#3B82F6") },
            new ColumnSeries<double>  { Name = "実績", Values = expenses,     Fill = CreatePaint("#EF4444") },
        ];
        BudgetXAxes = CreateMonthAxes();

        // 固定費と変動費（固定費から自動登録された取引を固定費、それ以外を変動費として積み上げる）
        var fixedCosts = new double[12];
        var variableCosts = new double[12];
        foreach (var (month, fixedCost, variableCost) in _db.GetAnnualFixedVariable(Year)) {
            if (month is < 1 or > 12) continue;
            fixedCosts[month - 1] = fixedCost;
            variableCosts[month - 1] = variableCost;
        }
        FixedVariableSeries = [
            new StackedColumnSeries<double> { Name = "固定費", Values = fixedCosts,    Fill = CreatePaint("#8B5CF6") },
            new StackedColumnSeries<double> { Name = "変動費", Values = variableCosts, Fill = CreatePaint("#F59E0B") },
        ];
        FixedVariableXAxes = CreateMonthAxes();
    }

    // 月次サマリーを 1〜12月の配列にする（データのない月は 0）
    private static double[] ToMonthlyValues(List<MonthlySummary> list, Func<MonthlySummary, int> pick) {
        var values = new double[12];
        foreach (var s in list) {
            if (s.YearMonth.Length >= 7 && int.TryParse(s.YearMonth.AsSpan(5, 2), out var month) && month is >= 1 and <= 12) {
                values[month - 1] = pick(s);
            }
        }
        return values;
    }

    // 同じ SolidColorPaint を複数の系列や軸で共有すると、描画が崩れることがあるため、使うたびに新しく作る
    private static SolidColorPaint CreatePaint(string hex) => new(SKColor.Parse(hex));

    // 横軸（1〜12月）。ラベルの色はテーマ（ダーク/ライト）に合わせる
    private static Axis[] CreateMonthAxes() => [new Axis {
        Labels = MonthLabels,
        TextSize = 11,
        LabelsPaint = CreatePaint(ThemeService.IsDarkMode ? "#94A3B8" : "#334155"),
    }];

    partial void OnYearChanged(int value) => Load();

    [RelayCommand] private void PrevYear() => Year--;
    [RelayCommand] private void NextYear() => Year++;
}
