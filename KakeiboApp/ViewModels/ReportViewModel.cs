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
    [ObservableProperty] private ISeries[] _cumulativeSeries = [];
    [ObservableProperty] private Axis[] _cumulativeXAxes = [];

    [ObservableProperty] private ObservableCollection<MonthlyRow> _monthlyRows = [];

    private static readonly string[] MonthLabels =
        ["1月", "2月", "3月", "4月", "5月", "6月", "7月", "8月", "9月", "10月", "11月", "12月"];

    public ReportViewModel(DatabaseService db) => _db = db;

    public void Load() {
        var summary = _db.GetAnnualSummary(Year);

        TotalIncome = summary.Sum(s => s.Income);
        TotalExpense = summary.Sum(s => s.Expense);
        TotalBalance = TotalIncome - TotalExpense;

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

        // 同じ SolidColorPaint を線（Stroke）と塗り（Fill）で共有すると、折れ線が面として塗りつぶされて表示される
        // （折れ線の始点と終点が直線で結ばれる）ため、使うたびに別のインスタンスを作る
        const string green = "#22C55E";
        const string red   = "#EF4444";
        const string blue  = "#3B82F6";
        static SolidColorPaint NewPaint(string hex) => new(SKColor.Parse(hex));

        LineSeries = [
            new LineSeries<double> { Name = "収入", Values = incomes,  Stroke = NewPaint(green), GeometryStroke = NewPaint(green), Fill = null },
            new LineSeries<double> { Name = "支出", Values = expenses, Stroke = NewPaint(red),   GeometryStroke = NewPaint(red),   Fill = null },
            new LineSeries<double> { Name = "収支", Values = balances, Stroke = NewPaint(blue),  GeometryStroke = NewPaint(blue),  Fill = null, LineSmoothness = 0 },
        ];

        BarSeries = [
            new ColumnSeries<double> { Name = "収入", Values = incomes,  Fill = NewPaint(green) },
            new ColumnSeries<double> { Name = "支出", Values = expenses, Fill = NewPaint(red)   },
        ];

        var axisPaint = new SolidColorPaint(SKColor.Parse(
            ThemeService.IsDarkMode ? "#94A3B8" : "#334155"
        ));

        LineXAxes = [new Axis { Labels = MonthLabels, TextSize = 11, LabelsPaint = axisPaint }];
        BarXAxes = [new Axis { Labels = MonthLabels, TextSize = 11, LabelsPaint = axisPaint }];

        // 累計収支（1月からの収支の積み上げ）。データのある最後の月より後は null にして、線を途中で止める
        // （当年の未来の月まで、同じ値の水平線が伸びるのを防ぐため）
        var lastDataIndex = Array.FindLastIndex(rows, r => r.HasData);
        var cumulative = new double?[12];
        double running = 0;
        for (var i = 0; i <= lastDataIndex; i++) {
            running += balances[i];
            cumulative[i] = running;
        }

        // 折れ線が面として塗られる不具合を避けるため、色の描画設定は系列ごとに新しく作る
        var cumulativePaint = new SolidColorPaint(SKColor.Parse("#3B82F6"));
        var cumulativeGeometryPaint = new SolidColorPaint(SKColor.Parse("#3B82F6"));
        CumulativeSeries = [
            new LineSeries<double?> { Name = "累計収支", Values = cumulative, Stroke = cumulativePaint, GeometryStroke = cumulativeGeometryPaint, Fill = null, LineSmoothness = 0 },
        ];
        CumulativeXAxes = [new Axis {
            Labels = MonthLabels,
            TextSize = 11,
            LabelsPaint = new SolidColorPaint(SKColor.Parse(ThemeService.IsDarkMode ? "#94A3B8" : "#334155")),
        }];
    }

    partial void OnYearChanged(int value) => Load();

    [RelayCommand] private void PrevYear() => Year--;
    [RelayCommand] private void NextYear() => Year++;
}
