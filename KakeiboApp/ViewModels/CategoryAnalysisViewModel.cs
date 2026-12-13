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

// カテゴリ比較のコンボボックス用。支出と収入に同名のカテゴリがあっても区別できるよう、種別を付けて表示する
public class CategoryOption
{
    public Category Category { get; set; } = new();
    public string   Label    => $"{Category.Name}（{(Category.Type == "income" ? "収入" : "支出")}）";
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

    // ===== カテゴリ別比較（選んだカテゴリを月単位・年単位で比べる） =====
    [ObservableProperty] private List<CategoryOption>  _categoryOptions       = [];
    [ObservableProperty] private CategoryOption?       _selectedCategoryOption;
    [ObservableProperty] private string                _monthlyComparisonTitle  = "";
    [ObservableProperty] private string                _yearlyComparisonTitle   = "";
    [ObservableProperty] private ISeries[]             _categoryMonthlySeries   = [];
    [ObservableProperty] private ICartesianAxis[]      _categoryMonthlyXAxes    = CreateMonthAxis();
    [ObservableProperty] private ISeries[]             _categoryYearlySeries    = [];
    [ObservableProperty] private ICartesianAxis[]      _categoryYearlyXAxes     = [];
    // コンボボックスの選択肢を入れ替える間は、選択変更による再計算を止める
    private bool _isLoadingCategoryOptions;

    public int Year  => CurrentDate.Year;
    public int Month => CurrentDate.Month;

    public CategoryAnalysisViewModel(DatabaseService db) => _db = db;

    public void Load()
    {
        LoadMonthly();
        LoadAnnual();
        LoadCategoryOptions();
        LoadCategoryComparison();
    }

    // カテゴリ一覧を読み直す（前回の選択は、同じカテゴリがあれば引き継ぐ。なければ先頭を選ぶ）
    private void LoadCategoryOptions()
    {
        var previousId = SelectedCategoryOption?.Category.Id;
        var options = _db.GetCategories()
            .OrderBy(c => c.Type == "income" ? 1 : 0)
            .ThenBy(c => c.SortOrder)
            .Select(c => new CategoryOption { Category = c })
            .ToList();

        _isLoadingCategoryOptions = true;
        CategoryOptions = options;
        SelectedCategoryOption = options.FirstOrDefault(o => o.Category.Id == previousId) ?? options.FirstOrDefault();
        _isLoadingCategoryOptions = false;
    }

    // 選んだカテゴリについて、月別（前年との比較）と年別のグラフを作る
    private void LoadCategoryComparison()
    {
        if (SelectedCategoryOption is null)
        {
            CategoryMonthlySeries = [];
            CategoryYearlySeries  = [];
            MonthlyComparisonTitle = "";
            YearlyComparisonTitle  = "";
            return;
        }

        var category = SelectedCategoryOption.Category;
        SKColor.TryParse(category.Color, out var parsed);
        var categoryColor = parsed != default ? parsed : SKColors.Gray;

        // 月単位: 選択中の年と前年を、月ごとに並べる（取引のない月は 0）
        var thisYear = ToMonthlyArray(_db.GetCategoryMonthlyTotals(Year, category.Id));
        var lastYear = ToMonthlyArray(_db.GetCategoryMonthlyTotals(Year - 1, category.Id));
        MonthlyComparisonTitle = $"{category.Name} 月別比較（{Year - 1}年と{Year}年）";
        CategoryMonthlySeries =
        [
            new ColumnSeries<double> { Name = $"{Year - 1}年", Values = lastYear, Fill = new SolidColorPaint(SKColor.Parse("#94A3B8")) },
            new ColumnSeries<double> { Name = $"{Year}年",     Values = thisYear, Fill = new SolidColorPaint(categoryColor) },
        ];
        CategoryMonthlyXAxes = CreateMonthAxis();

        // 年単位: データのある最初の年から最後の年まで、年ごとの合計を並べる（間の年は 0）
        var yearly = _db.GetCategoryYearlyTotals(category.Id);
        YearlyComparisonTitle = $"{category.Name} 年別比較";
        if (yearly.Count == 0)
        {
            CategoryYearlySeries = [];
            CategoryYearlyXAxes  = [];
            return;
        }
        var firstYear = yearly.Keys.Min();
        var lastYearWithData = yearly.Keys.Max();
        var years = Enumerable.Range(firstYear, lastYearWithData - firstYear + 1).ToArray();
        CategoryYearlySeries =
        [
            new ColumnSeries<double>
            {
                Name        = category.Name,
                Values      = years.Select(y => yearly.TryGetValue(y, out var total) ? (double)total : 0).ToArray(),
                Fill        = new SolidColorPaint(categoryColor),
                MaxBarWidth = 60,
            },
        ];
        CategoryYearlyXAxes = [new Axis { Labels = years.Select(y => $"{y}年").ToArray(), TextSize = 11 }];
    }

    // 月ごとの合計（キー: 1〜12）を、1〜12月の配列にする（取引のない月は 0）
    private static double[] ToMonthlyArray(Dictionary<int, int> totals)
    {
        var values = new double[12];
        foreach (var (month, total) in totals)
        {
            if (month >= 1 && month <= 12)
                values[month - 1] = total;
        }
        return values;
    }

    partial void OnSelectedCategoryOptionChanged(CategoryOption? value)
    {
        if (_isLoadingCategoryOptions) return;
        LoadCategoryComparison();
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
