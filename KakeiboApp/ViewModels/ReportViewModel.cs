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

public class MonthlyRow
{
    public string Label   { get; set; } = "";
    public int    Income  { get; set; }
    public int    Expense { get; set; }
    public int    Balance => Income - Expense;
    public bool   HasData => Income > 0 || Expense > 0;
}

public class CategoryBreakdownItem
{
    public string Name       { get; set; } = "";
    public string Color      { get; set; } = "";
    public int    Amount     { get; set; }
    public double Ratio      { get; set; }
    public string RatioLabel => $"{Ratio:0.#}%";
}

public partial class ReportViewModel : ObservableObject
{
    private readonly DatabaseService _db;

    [ObservableProperty] private int _year  = DateTime.Now.Year;
    [ObservableProperty] private int _month = DateTime.Now.Month;

    [ObservableProperty] private int _totalIncome;
    [ObservableProperty] private int _totalExpense;
    [ObservableProperty] private int _totalBalance;

    [ObservableProperty] private ISeries[] _lineSeries = [];
    [ObservableProperty] private Axis[]    _lineXAxes  = [];
    [ObservableProperty] private ISeries[] _barSeries  = [];
    [ObservableProperty] private Axis[]    _barXAxes   = [];

    [ObservableProperty] private ObservableCollection<MonthlyRow>             _monthlyRows     = [];
    [ObservableProperty] private ObservableCollection<CategoryBreakdownItem>  _monthlyExpenses = [];
    [ObservableProperty] private ObservableCollection<CategoryBreakdownItem>  _monthlyIncomes  = [];
    [ObservableProperty] private ObservableCollection<CategoryBreakdownItem>  _annualExpenses  = [];
    [ObservableProperty] private ObservableCollection<CategoryBreakdownItem>  _annualIncomes   = [];

    [ObservableProperty] private int _monthlyExpenseTotal;
    [ObservableProperty] private int _monthlyIncomeTotal;

    private static readonly string[] MonthLabels =
        ["1月","2月","3月","4月","5月","6月","7月","8月","9月","10月","11月","12月"];

    public ReportViewModel(DatabaseService db) => _db = db;

    public void Load()
    {
        LoadAnnual();
        LoadMonthlyCategory();
    }

    private void LoadAnnual()
    {
        var summary = _db.GetAnnualSummary(Year);

        TotalIncome  = summary.Sum(s => s.Income);
        TotalExpense = summary.Sum(s => s.Expense);
        TotalBalance = TotalIncome - TotalExpense;

        var incomes  = new double[12];
        var expenses = new double[12];
        var balances = new double[12];
        var rows     = new MonthlyRow[12];

        for (var i = 0; i < 12; i++)
        {
            var ym  = $"{Year}-{(i + 1):D2}";
            var row = summary.FirstOrDefault(s => s.YearMonth == ym);
            incomes[i]  = row?.Income  ?? 0;
            expenses[i] = row?.Expense ?? 0;
            balances[i] = (row?.Income ?? 0) - (row?.Expense ?? 0);
            rows[i] = new MonthlyRow
            {
                Label   = MonthLabels[i],
                Income  = row?.Income  ?? 0,
                Expense = row?.Expense ?? 0,
            };
        }

        MonthlyRows = new ObservableCollection<MonthlyRow>(rows);

        var greenPaint = new SolidColorPaint(SKColor.Parse("#22C55E"));
        var redPaint   = new SolidColorPaint(SKColor.Parse("#EF4444"));
        var bluePaint  = new SolidColorPaint(SKColor.Parse("#3B82F6"));

        LineSeries = [
            new LineSeries<double> { Name = "収入", Values = incomes,  Stroke = greenPaint, GeometryStroke = greenPaint, Fill = null },
            new LineSeries<double> { Name = "支出", Values = expenses, Stroke = redPaint,   GeometryStroke = redPaint,   Fill = null },
            new LineSeries<double> { Name = "収支", Values = balances, Stroke = bluePaint,  GeometryStroke = bluePaint,  Fill = null, LineSmoothness = 0 },
        ];

        BarSeries = [
            new ColumnSeries<double> { Name = "収入", Values = incomes,  Fill = greenPaint },
            new ColumnSeries<double> { Name = "支出", Values = expenses, Fill = redPaint   },
        ];

        LineXAxes = [new Axis { Labels = MonthLabels, TextSize = 11 }];
        BarXAxes  = [new Axis { Labels = MonthLabels, TextSize = 11 }];

        // 年間カテゴリ集計
        AnnualExpenses = BuildBreakdown(_db.GetAnnualCategorySummary(Year, "expense"));
        AnnualIncomes  = BuildBreakdown(_db.GetAnnualCategorySummary(Year, "income"));
    }

    private void LoadMonthlyCategory()
    {
        var expenses = _db.GetCategorySummaryByType(Year, Month, "expense");
        var incomes  = _db.GetCategorySummaryByType(Year, Month, "income");

        MonthlyExpenseTotal = expenses.Sum(c => c.Total);
        MonthlyIncomeTotal  = incomes.Sum(c => c.Total);

        MonthlyExpenses = BuildBreakdown(expenses);
        MonthlyIncomes  = BuildBreakdown(incomes);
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
    partial void OnMonthChanged(int value) => LoadMonthlyCategory();

    [RelayCommand] private void PrevYear()  => Year--;
    [RelayCommand] private void NextYear()  => Year++;

    [RelayCommand]
    private void PrevMonth()
    {
        if (Month == 1)
        {
            SetYearMonth(Year - 1, 12);
        }
        else
        {
            Month--;
        }
    }

    [RelayCommand]
    private void NextMonth()
    {
        if (Month == 12)
        {
            SetYearMonth(Year + 1, 1);
        }
        else
        {
            Month++;
        }
    }

    // 年またぎ時に Year と Month を同時に更新し、DB問い合わせを1回だけ実行する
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
