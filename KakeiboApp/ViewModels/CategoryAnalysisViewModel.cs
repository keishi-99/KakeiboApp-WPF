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
using LiveChartsCore.Kernel.Sketches;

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

    // 月間グラフ
    [ObservableProperty] private ISeries[] _expensePieSeries = [];
    [ObservableProperty] private ISeries[] _incomePieSeries  = [];

    // 年間グラフ
    [ObservableProperty] private ISeries[]          _annualExpensePieSeries     = [];
    [ObservableProperty] private ISeries[]          _annualIncomePieSeries      = [];
    [ObservableProperty] private ISeries[]          _annualExpenseStackedSeries = [];
    [ObservableProperty] private ISeries[]          _annualIncomeStackedSeries  = [];
    // 棒グラフの横軸ラベル（支出・収入でチャートを共有すると Axis の内部状態が競合するため独立インスタンスにする）
    [ObservableProperty] private ICartesianAxis[]   _annualExpenseXAxis         = CreateMonthAxis();
    [ObservableProperty] private ICartesianAxis[]   _annualIncomeXAxis          = CreateMonthAxis();

    // 1月〜12月のラベルを持つ Axis インスタンスを生成する
    private static ICartesianAxis[] CreateMonthAxis() =>
    [
        new Axis
        {
            Labels   = ["1月","2月","3月","4月","5月","6月","7月","8月","9月","10月","11月","12月"],
            TextSize = 11,
        }
    ];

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
        var annualExpenses = _db.GetAnnualCategorySummary(Year, "expense");
        var annualIncomes  = _db.GetAnnualCategorySummary(Year, "income");
        AnnualExpenses          = BuildBreakdown(annualExpenses);
        AnnualIncomes           = BuildBreakdown(annualIncomes);
        AnnualExpensePieSeries  = BuildPieSeries(annualExpenses);
        AnnualIncomePieSeries   = BuildPieSeries(annualIncomes);
        AnnualExpenseStackedSeries = BuildAnnualStackedSeries(_db.GetAnnualMonthlyCategorySummary(Year, "expense"));
        AnnualIncomeStackedSeries  = BuildAnnualStackedSeries(_db.GetAnnualMonthlyCategorySummary(Year, "income"));
    }

    private static ISeries[] BuildPieSeries(List<CategorySummary> items) =>
        items.Select(c => (ISeries)new PieSeries<ObservableValue>
        {
            Name   = c.Name,
            Values = [new ObservableValue(c.Total)],
            Fill   = new SolidColorPaint(!string.IsNullOrEmpty(c.Color) && SKColor.TryParse(c.Color, out var color) ? color : SKColors.Gray),
        }).ToArray();

    // カテゴリ別月別データから積み上げ棒グラフ用シリーズを構築する
    private static ISeries[] BuildAnnualStackedSeries(List<(int month, string name, string color, int total)> items)
    {
        // カテゴリ名でグループ化し、各カテゴリの 1〜12 月分の値を配列にまとめる
        return items
            .GroupBy(x => x.name)
            .Select(g =>
            {
                var monthly = new double[12];
                foreach (var (month, _, _, total) in g)
                {
                    // DB から取得した月番号が 1〜12 の範囲外の場合は IndexOutOfRangeException を防ぐ
                    // 同名カテゴリが複数ある場合も正しく合算されるよう += を使う
                    if (month >= 1 && month <= 12)
                        monthly[month - 1] += total;
                }
                SKColor.TryParse(g.First().color, out var color);
                return (ISeries)new StackedColumnSeries<double>
                {
                    Name        = g.Key,
                    Values      = monthly,
                    Fill        = new SolidColorPaint(color != default ? color : SKColors.Gray),
                    MaxBarWidth = 40,
                };
            })
            .ToArray();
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
