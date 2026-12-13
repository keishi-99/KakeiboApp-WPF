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

// 年比較で「比べる年」を選ぶチェックボックス用
public partial class ComparisonYearOption : ObservableObject {
    public int Year { get; init; }
    [ObservableProperty] private bool _isSelected;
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

    // ===== 比較グラフ（年比較・予算と実績・固定費と変動費） =====
    // 支出の年比較で比べる年（チェックボックスで複数選べる）
    [ObservableProperty] private List<ComparisonYearOption> _comparisonYearOptions = [];
    // 選んだ年を覚えておき、年の一覧を読み直しても、選択を引き継ぐ
    private readonly HashSet<int> _selectedComparisonYears = [];
    private bool _isComparisonYearSelectionInitialized;
    // 年比較の系列の色（古い年から順に使う。最新の年だけ赤にする）
    private static readonly string[] ComparisonYearColors = ["#94A3B8", "#60A5FA", "#34D399", "#FBBF24", "#F472B6", "#A78BFA"];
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

    // 年比較・予算と実績・固定費と変動費の3つのグラフを作る
    private void LoadComparisonCharts(List<MonthlySummary> summary) {
        var expenses = ToMonthlyValues(summary, s => s.Expense);

        // 支出の年比較（チェックした年を重ねて表示）
        LoadComparisonYearOptions();
        LoadExpenseYearComparison();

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

    // 比べる年の一覧を読み直す（初回は、選んでいる年とその前年を選んでおく）
    private void LoadComparisonYearOptions() {
        if (!_isComparisonYearSelectionInitialized) {
            _selectedComparisonYears.Add(Year);
            _selectedComparisonYears.Add(Year - 1);
            _isComparisonYearSelectionInitialized = true;
        }

        var options = _db.GetExpenseYears()
            .Select(y => new ComparisonYearOption { Year = y, IsSelected = _selectedComparisonYears.Contains(y) })
            .ToList();
        // IsSelected を設定した後に購読するので、一覧の作成中は、変更通知で再計算されない
        foreach (var option in options) {
            option.PropertyChanged += OnComparisonYearOptionChanged;
        }
        ComparisonYearOptions = options;
    }

    // チェックボックスが切り替わったら、選択を覚えて、年比較のグラフだけ作り直す
    private void OnComparisonYearOptionChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) {
        if (e.PropertyName != nameof(ComparisonYearOption.IsSelected) || sender is not ComparisonYearOption option) return;
        if (option.IsSelected) {
            _selectedComparisonYears.Add(option.Year);
        } else {
            _selectedComparisonYears.Remove(option.Year);
        }
        LoadExpenseYearComparison();
    }

    // チェックした年の支出を、月ごとに並べた棒グラフを作る（データのない月は 0）
    private void LoadExpenseYearComparison() {
        var years = ComparisonYearOptions.Where(o => o.IsSelected).Select(o => o.Year).OrderBy(y => y).ToList();
        ComparisonSeries = years.Select((year, index) => {
            // 最新の年は赤、それ以前の年は色の一覧から順に使う
            var color = index == years.Count - 1 ? "#EF4444" : ComparisonYearColors[index % ComparisonYearColors.Length];
            return (ISeries)new ColumnSeries<double> {
                Name = $"{year}年",
                Values = ToMonthlyValues(_db.GetAnnualSummary(year), s => s.Expense),
                Fill = CreatePaint(color),
            };
        }).ToArray();
        ComparisonXAxes = CreateMonthAxes();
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
