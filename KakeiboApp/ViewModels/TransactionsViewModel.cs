using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KakeiboApp.Models;
using KakeiboApp.Services;
using Microsoft.Win32;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Text;

namespace KakeiboApp.ViewModels;

public partial class TransactionsViewModel : ObservableObject
{
    private readonly DatabaseService _db;
    private List<Transaction> _allTransactions = [];

    [ObservableProperty] private DateTime _selectedMonth = new(DateTime.Now.Year, DateTime.Now.Month, 1);

    public int Year  => SelectedMonth.Year;
    public int Month => SelectedMonth.Month;

    [ObservableProperty] private ObservableCollection<Transaction> _transactions = [];
    [ObservableProperty] private ObservableCollection<Category>    _filteredCategories = [];
    private List<Category> _allCategories = [];

    [ObservableProperty] private int _totalIncome;
    [ObservableProperty] private int _totalExpense;
    [ObservableProperty] private int _balance;

    // 検索・フィルタ
    [ObservableProperty] private string _searchText = "";
    [ObservableProperty] private string _filterType = "";

    // CSVインポートダイアログ用
    [ObservableProperty] private bool _showCsvDialog;
    public CsvImportViewModel CsvImport { get; }

    // EDYインポートダイアログ用
    [ObservableProperty] private bool _showEdyDialog;
    public EdyImportViewModel EdyImport { get; }

    // ダイアログ用
    [ObservableProperty] private bool          _showDialog;
    [ObservableProperty] private bool          _isEditing;
    [ObservableProperty] private int?          _editingId;
    [ObservableProperty] private DateTime?     _formDate          = DateTime.Now;
    [ObservableProperty] private string        _formAmount        = "";
    [ObservableProperty] private string        _formType          = "expense";
    [ObservableProperty] private Category?     _formCategory;
    [ObservableProperty] private string        _formMemo          = "";
    [ObservableProperty] private PaymentMethod? _formPaymentMethod;
    [ObservableProperty] private List<PaymentMethod> _allPaymentMethods = [];

    public TransactionsViewModel(DatabaseService db)
    {
        _db = db;
        CsvImport = new CsvImportViewModel(db);
        EdyImport = new EdyImportViewModel(db);
    }

    public void Load()
    {
        _allCategories = _db.GetCategories();
        // 先頭に「未設定」ダミーを挿入して ComboBox から null に戻せるようにする
        var pms = _db.GetPaymentMethods();
        pms.Insert(0, new PaymentMethod { Id = 0, Name = "未設定" });
        AllPaymentMethods  = pms;
        _allTransactions   = _db.GetTransactions(Year, Month);
        UpdateSummary();
        ApplyFilter();
        UpdateFilteredCategories();
    }

    private void UpdateSummary()
    {
        // サマリーは月全体の合計（フィルタに関わらず固定）
        TotalIncome  = _allTransactions.Where(t => t.Type == "income").Sum(t => t.Amount);
        TotalExpense = _allTransactions.Where(t => t.Type == "expense").Sum(t => t.Amount);
        Balance      = TotalIncome - TotalExpense;
    }

    private void ApplyFilter()
    {
        var filtered = _allTransactions.AsEnumerable();

        if (!string.IsNullOrWhiteSpace(SearchText))
        {
            var kw = SearchText.Trim();
            filtered = filtered.Where(t =>
                (t.Memo         != null && t.Memo.Contains(kw, StringComparison.OrdinalIgnoreCase)) ||
                (t.CategoryName?.Contains(kw, StringComparison.OrdinalIgnoreCase) == true));
        }

        if (!string.IsNullOrEmpty(FilterType))
            filtered = filtered.Where(t => t.Type == FilterType);

        Transactions = new ObservableCollection<Transaction>(filtered);
    }

    partial void OnSearchTextChanged(string value) => ApplyFilter();
    partial void OnFilterTypeChanged(string value) => ApplyFilter();
    partial void OnFormTypeChanged(string value) => UpdateFilteredCategories();

    partial void OnSelectedMonthChanged(DateTime value)
    {
        OnPropertyChanged(nameof(Year));
        OnPropertyChanged(nameof(Month));
        Load();
    }

    private void UpdateFilteredCategories()
    {
        FilteredCategories = new ObservableCollection<Category>(
            _allCategories.Where(c => c.Type == FormType));
        FormCategory = FilteredCategories.FirstOrDefault();
    }

    [RelayCommand]
    private void PrevMonth() => SelectedMonth = SelectedMonth.AddMonths(-1);

    [RelayCommand]
    private void NextMonth() => SelectedMonth = SelectedMonth.AddMonths(1);

    // 年単位の移動（月はそのまま、年だけ前後に動かす）
    [RelayCommand]
    private void PrevYear() => SelectedMonth = SelectedMonth.AddYears(-1);

    [RelayCommand]
    private void NextYear() => SelectedMonth = SelectedMonth.AddYears(1);

    [RelayCommand]
    private void SetFilterType(string type) => FilterType = type;

    [RelayCommand]
    private void OpenAdd()
    {
        EditingId           = null;
        IsEditing           = false;
        FormDate            = new DateTime(Year, Month, 1);
        FormAmount          = "";
        FormType            = "expense";
        FormMemo            = "";
        FormPaymentMethod   = null;
        UpdateFilteredCategories();
        ShowDialog = true;
    }

    [RelayCommand]
    private void OpenEdit(Transaction t)
    {
        EditingId           = t.Id;
        IsEditing           = true;
        FormDate            = DateTime.TryParseExact(t.Date, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var dt) ? dt : DateTime.Now;
        FormAmount          = t.Amount.ToString();
        FormType            = t.Type;
        FormMemo            = t.Memo ?? "";
        // PaymentMethodId が null の場合は Id=0「未設定」ダミーを選択して ComboBox に表示する
        FormPaymentMethod = AllPaymentMethods.FirstOrDefault(p => p.Id == (t.PaymentMethodId ?? 0));
        UpdateFilteredCategories();
        FormCategory = FilteredCategories.FirstOrDefault(c => c.Id == t.CategoryId);
        ShowDialog   = true;
    }

    [RelayCommand]
    private void SetType(string type)
    {
        FormType = type;
        UpdateFilteredCategories();
    }

    [RelayCommand]
    private void SaveTransaction()
    {
        if (!int.TryParse(FormAmount, out var amount) || amount <= 0) return;
        if (FormCategory == null) return;
        if (FormDate == null) return;

        var dateStr = FormDate.Value.ToString("yyyy-MM-dd");
        var memo = string.IsNullOrWhiteSpace(FormMemo) ? null : FormMemo.Trim();
        // Id=0 は「未設定」ダミーなので null として扱う
        var pmId = FormPaymentMethod is { Id: > 0 } pm ? pm.Id : (int?)null;
        if (IsEditing && EditingId.HasValue)
            _db.UpdateTransaction(EditingId.Value, dateStr, amount, FormType, FormCategory.Id, memo, pmId);
        else
            _db.CreateTransaction(dateStr, amount, FormType, FormCategory.Id, memo, pmId);

        ShowDialog = false;
        Load();
    }

    [RelayCommand]
    private void SaveAndContinueTransaction()
    {
        if (!int.TryParse(FormAmount, out var amount) || amount <= 0) return;
        if (FormCategory == null) return;
        if (FormDate == null) return;

        _db.CreateTransaction(
            FormDate.Value.ToString("yyyy-MM-dd"), amount, FormType, FormCategory.Id,
            string.IsNullOrWhiteSpace(FormMemo) ? null : FormMemo.Trim(),
            FormPaymentMethod is { Id: > 0 } pmSaC ? pmSaC.Id : (int?)null
        );

        // 金額とメモだけリセット。日付・種別・カテゴリは継続入力用に保持
        FormAmount = "";
        FormMemo   = "";
        Load();
    }

    [RelayCommand]
    private void CancelDialog() => ShowDialog = false;

    [RelayCommand]
    private void DeleteTransaction(Transaction t)
    {
        _db.DeleteTransaction(t.Id);
        Load();
    }

    [RelayCommand]
    private void ImportCsv()
    {
        var dlg = new OpenFileDialog
        {
            Filter     = "CSVファイル (*.csv)|*.csv",
            DefaultExt = ".csv",
        };
        if (dlg.ShowDialog() != true) return;
        CsvImport.LoadCategories();
        CsvImport.Load(dlg.FileName);
        ShowCsvDialog = true;
    }

    [RelayCommand]
    private void CancelCsvImport() => ShowCsvDialog = false;

    [RelayCommand]
    private void ImportEdy()
    {
        EdyImport.LoadCategories();
        EdyImport.PasteText = "";
        ShowEdyDialog = true;
    }

    [RelayCommand]
    private void CancelEdyImport() => ShowEdyDialog = false;

    [RelayCommand]
    private void ExecuteEdyImport()
    {
        var rows = EdyImport.GetImportRows();
        if (rows.Count == 0)
        {
            System.Windows.MessageBox.Show(
                "インポートできるデータが見つかりませんでした。\n楽天EDY履歴ページからコピーしたテキストを貼り付けてください。",
                "インポート",
                System.Windows.MessageBoxButton.OK,
                System.Windows.MessageBoxImage.Warning);
            return;
        }
        // 各行の入力内容を検証（日付フォーマット・金額・カテゴリ選択）
        var hasInvalidRow = rows.Any(r =>
            string.IsNullOrWhiteSpace(r.date) ||
            !DateTime.TryParseExact(r.date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _) ||
            r.amount <= 0 ||
            r.categoryId <= 0);

        if (hasInvalidRow)
        {
            System.Windows.MessageBox.Show(
                "無効な入力が含まれています。以下の点を確認してください：\n" +
                "・日付が「YYYY-MM-DD」形式であること\n" +
                "・金額が1以上の整数であること\n" +
                "・カテゴリがすべて選択されていること",
                "入力エラー",
                System.Windows.MessageBoxButton.OK,
                System.Windows.MessageBoxImage.Error);
            return;
        }

        // 各行のカテゴリID・支払い方法（DataGrid で編集済み）を使って一括登録
        var (inserted, skipped) = _db.BulkInsertWithDuplicateCheck(rows);
        ShowEdyDialog = false;

        // インポートされた最初の取引の月へ遷移
        if (DateTime.TryParse(rows[0].date, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
        {
            var newMonth = new DateTime(dt.Year, dt.Month, 1);
            if (SelectedMonth == newMonth) Load();
            else SelectedMonth = newMonth;
        }
        else Load();

        var msg = skipped > 0
            ? $"{inserted} 件をインポートしました（{skipped} 件は重複のためスキップ）。"
            : $"{inserted} 件をインポートしました。";
        System.Windows.MessageBox.Show(
            msg,
            "インポート完了",
            System.Windows.MessageBoxButton.OK,
            System.Windows.MessageBoxImage.Information);
    }

    [RelayCommand]
    private void ExecuteCsvImport()
    {
        var rows = CsvImport.GetImportRows();
        if (rows.Count == 0)
        {
            System.Windows.MessageBox.Show(
                "インポートできるデータがありませんでした。\n列マッピングを確認してください。",
                "インポート",
                System.Windows.MessageBoxButton.OK,
                System.Windows.MessageBoxImage.Warning);
            return;
        }

        // 各行の入力内容を検証（日付フォーマット・金額・カテゴリ選択）
        var hasInvalidRow = rows.Any(r =>
            string.IsNullOrWhiteSpace(r.date) ||
            !DateTime.TryParseExact(r.date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _) ||
            r.amount <= 0 ||
            r.categoryId <= 0);

        if (hasInvalidRow)
        {
            System.Windows.MessageBox.Show(
                "無効な入力が含まれています。以下の点を確認してください：\n" +
                "・日付が「YYYY-MM-DD」形式であること\n" +
                "・金額が1以上の整数であること\n" +
                "・カテゴリがすべて選択されていること",
                "入力エラー",
                System.Windows.MessageBoxButton.OK,
                System.Windows.MessageBoxImage.Error);
            return;
        }

        // 各行のカテゴリID（DataGrid で編集済み）を使って一括登録
        var count = _db.BulkInsertTransactions(rows);
        ShowCsvDialog = false;

        // 同一月の場合は SelectedMonth を変えても OnSelectedMonthChanged が発火しないため明示的に Load
        if (DateTime.TryParse(rows[0].date, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
        {
            var newMonth = new DateTime(dt.Year, dt.Month, 1);
            if (SelectedMonth == newMonth) Load();
            else SelectedMonth = newMonth;
        }
        else Load();

        System.Windows.MessageBox.Show(
            $"{count} 件をインポートしました。",
            "インポート完了",
            System.Windows.MessageBoxButton.OK,
            System.Windows.MessageBoxImage.Information);
    }

    [RelayCommand]
    private async Task ExportCsv()
    {
        var dlg = new SaveFileDialog
        {
            FileName   = $"kakeibo_{Year}_{Month:D2}.csv",
            Filter     = "CSVファイル (*.csv)|*.csv",
            DefaultExt = ".csv",
        };
        if (dlg.ShowDialog() != true) return;

        var sb = new StringBuilder();
        sb.AppendLine("日付,種別,カテゴリ,金額,メモ");
        foreach (var t in Transactions)
        {
            var type = t.Type == "income" ? "収入" : "支出";
            // カンマ・ダブルクォートを含む可能性があるフィールドをRFC 4180形式でエスケープ
            var category = $"\"{t.CategoryName?.Replace("\"", "\"\"") ?? ""}\"";
            var memo     = $"\"{t.Memo?.Replace("\"", "\"\"") ?? ""}\"";
            sb.AppendLine($"{t.Date},{type},{category},{t.Amount},{memo}");
        }

        try
        {
            await File.WriteAllTextAsync(dlg.FileName, sb.ToString(), new UTF8Encoding(true));
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(
                $"CSVファイルの保存中にエラーが発生しました:\n{ex.Message}",
                "エラー",
                System.Windows.MessageBoxButton.OK,
                System.Windows.MessageBoxImage.Error);
        }
    }
}
