using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KakeiboApp.Models;
using KakeiboApp.Services;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;

namespace KakeiboApp.ViewModels;

public class CsvColumnInfo
{
    public string Header { get; set; } = "";
    public string Sample  { get; set; } = "";
}

// DataGrid 1行分のデータ（CSV 1行分）。双方向バインドのため ObservableObject を継承
public partial class CsvEditableRow : ObservableObject
{
    [ObservableProperty] private string    _date     = "";
    [ObservableProperty] private string    _memo     = "";
    // string 型にすることで DataGridTextColumn での非数値入力時のサイレント失敗を防ぐ
    [ObservableProperty] private string    _amount   = "";
    [ObservableProperty] private Category? _category;

    // DB登録時に使用するカテゴリID（Category が null の場合は 0）
    public int CategoryId => Category?.Id ?? 0;
}

public partial class CsvImportViewModel : ObservableObject
{
    private readonly DatabaseService _db;
    private List<Category>      _allCategories = [];
    private List<List<string>>  _rows          = [];

    [ObservableProperty] private List<string>                        _headers            = [];
    [ObservableProperty] private List<CsvColumnInfo>                 _columnInfo         = [];
    [ObservableProperty] private string?                             _dateColumn;
    [ObservableProperty] private string?                             _amountColumn;
    [ObservableProperty] private string?                             _memoColumn;
    [ObservableProperty] private string                              _importType         = "expense";
    [ObservableProperty] private bool                                 _showPreview;
    [ObservableProperty] private List<Category>                       _availableCategories = [];
    [ObservableProperty] private ObservableCollection<CsvEditableRow> _editableRows        = [];
    [ObservableProperty] private List<PaymentMethod>                  _paymentMethods      = [];
    // Step1 で選択した支払い方法を全行に一括適用（任意、null = 未設定）
    [ObservableProperty] private PaymentMethod?                       _selectedPaymentMethod;
    // 「Edyオートチャージ」の行をインポート対象から外す（Edy へのチャージは支出ではなく、Edy インポートと二重計上になるため）
    [ObservableProperty] private bool                                 _excludeEdyAutoCharge = true;

    // Step1（列マッピング）: CSV行数、Step2（DataGrid）: 編集中の行数
    public int     RowCount    => ShowPreview ? EditableRows.Count : _rows.Count;
    // ShowPreview の逆数（XAML から Visibility に使う）
    public bool    ShowMapping => !ShowPreview;

    public CsvImportViewModel(DatabaseService db) => _db = db;

    // ダイアログを開く前に呼ぶ。全カテゴリ・支払い方法をロードする
    public void LoadCategories()
    {
        _allCategories = _db.GetCategories();
        // 先頭に「未設定」ダミーを挿入して ComboBox から null に戻せるようにする
        var pms = _db.GetPaymentMethods();
        pms.Insert(0, new PaymentMethod { Id = 0, Name = "未設定" });
        PaymentMethods        = pms;
        // ダイアログ再オープン時に前回の選択を引き継がないようリセットする
        SelectedPaymentMethod = null;
        UpdateAvailableCategories();
    }

    [RelayCommand]
    private void SetImportType(string type) => ImportType = type;

    partial void OnImportTypeChanged(string value) => UpdateAvailableCategories();

    partial void OnShowPreviewChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowMapping));
        OnPropertyChanged(nameof(RowCount));
    }

    partial void OnEditableRowsChanged(ObservableCollection<CsvEditableRow> value)
        => OnPropertyChanged(nameof(RowCount));

    private void UpdateAvailableCategories()
        => AvailableCategories = _allCategories.Where(c => c.Type == ImportType).ToList();

    // 行削除コマンド
    [RelayCommand]
    private void DeleteRow(CsvEditableRow row)
    {
        EditableRows.Remove(row);
        OnPropertyChanged(nameof(RowCount));
    }

    // Step1 → Step2: 列マッピングに従い EditableRows を構築してプレビューへ
    [RelayCommand]
    private void BuildPreview()
    {
        // 必須列が未選択の場合はエラーを表示して中断
        if (string.IsNullOrEmpty(DateColumn) || string.IsNullOrEmpty(AmountColumn))
        {
            System.Windows.MessageBox.Show(
                "日付列と金額列をマッピングしてください。",
                "入力エラー",
                System.Windows.MessageBoxButton.OK,
                System.Windows.MessageBoxImage.Error);
            return;
        }
        var parsed = ParseRawRows();
        if (parsed.Count == 0)
        {
            System.Windows.MessageBox.Show(
                "インポート可能なデータが解析できませんでした。\n列のマッピングやデータの内容を確認してください。",
                "解析エラー",
                System.Windows.MessageBoxButton.OK,
                System.Windows.MessageBoxImage.Warning);
            return;
        }
        var defaultCategory = AvailableCategories.FirstOrDefault();
        EditableRows = new ObservableCollection<CsvEditableRow>(
            parsed.Select(r => new CsvEditableRow
            {
                Date     = r.date,
                Memo     = r.memo ?? "",
                Amount   = r.amount.ToString(),
                Category = defaultCategory,
            })
        );
        ShowPreview = true;
    }

    // Step2 → Step1: 戻るコマンド
    [RelayCommand]
    private void BackToMapping() => ShowPreview = false;

    public void Load(string filePath)
    {
        var (headers, rows) = CsvParser.Parse(filePath);
        _rows      = rows;
        Headers    = headers;
        ColumnInfo = headers.Select((h, i) => new CsvColumnInfo
        {
            Header = h,
            Sample = rows.Count > 0 && i < rows[0].Count ? rows[0][i] : "",
        }).ToList();

        // ヘッダー名からよく使われる列を自動推定
        DateColumn   = headers.FirstOrDefault(h => h.Contains("日") || h.Contains("date",   StringComparison.OrdinalIgnoreCase));
        AmountColumn = headers.FirstOrDefault(h => h.Contains("金額") || h.Contains("amount", StringComparison.OrdinalIgnoreCase));
        MemoColumn   = headers.FirstOrDefault(h => h.Contains("店名") || h.Contains("商品") || h.Contains("memo", StringComparison.OrdinalIgnoreCase));

        // ファイルを読み直したら Step1 に戻す
        ShowPreview = false;
        OnPropertyChanged(nameof(RowCount));
    }

    // 列マッピングに基づいて生データをパースする（BuildPreview 用）
    private List<(string date, int amount, string type, string? memo)> ParseRawRows()
    {
        if (DateColumn == null || AmountColumn == null) return [];

        int dateIdx   = Headers.IndexOf(DateColumn);
        int amountIdx = Headers.IndexOf(AmountColumn);
        if (dateIdx < 0 || amountIdx < 0) return [];
        int memoIdx = MemoColumn != null ? Headers.IndexOf(MemoColumn) : -1;

        var result = new List<(string, int, string, string?)>();
        foreach (var row in _rows)
        {
            if (dateIdx >= row.Count || amountIdx >= row.Count) continue;
            var dateStr = ParseDate(row[dateIdx]);
            if (dateStr == null) continue;
            if (!TryParseAmount(row[amountIdx], out var amount)) continue;
            var memo = memoIdx >= 0 && memoIdx < row.Count ? row[memoIdx].Trim() : null;
            if (string.IsNullOrEmpty(memo)) memo = null;
            if (ExcludeEdyAutoCharge && IsEdyAutoCharge(memo)) continue;
            result.Add((dateStr, amount, ImportType, memo));
        }
        return result;
    }

    // メモが「Edyオートチャージ」か判定する
    // （明細では「Ｅｄｙ」のように全角で出るため、全角英数を半角にそろえてから比較する）
    private static bool IsEdyAutoCharge(string? memo)
        => memo is not null
           && memo.Normalize(NormalizationForm.FormKC).Contains("Edyオートチャージ", StringComparison.OrdinalIgnoreCase);

    // Step2 での編集結果を返す（TransactionsViewModel.ExecuteCsvImport() から呼ぶ）
    // 日付は ParseDate で自動正規化（"2026/02/28" 等も yyyy-MM-dd に統一）
    // 金額は TryParseAmount で通貨記号・カンマ等の入力揺れに対応
    public List<(string date, int amount, string type, int categoryId, string? memo, int? paymentMethodId)> GetImportRows()
        => EditableRows.Select(r => (
            ParseDate(r.Date) ?? r.Date,
            TryParseAmount(r.Amount ?? "", out var amt) ? amt : 0,
            ImportType,
            r.CategoryId,
            string.IsNullOrWhiteSpace(r.Memo) ? null : (string?)r.Memo,
            SelectedPaymentMethod is { Id: > 0 } pm ? pm.Id : (int?)null
        )).ToList();

    public static string? ParseDate(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        // "/" を "-" に正規化してから CurrentCulture → InvariantCulture の順で解釈
        raw = raw.Trim().Replace("/", "-");
        if (DateTime.TryParse(raw, CultureInfo.CurrentCulture,   DateTimeStyles.None, out var dt) ||
            DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.None, out dt))
            return dt.ToString("yyyy-MM-dd");
        return null;
    }

    public static bool TryParseAmount(string? raw, out int result)
    {
        if (string.IsNullOrWhiteSpace(raw)) { result = 0; return false; }
        var cleaned = raw.Trim().Replace(",", "").Replace("￥", "").Replace("¥", "");
        if (double.TryParse(cleaned, NumberStyles.Any, CultureInfo.InvariantCulture, out var val))
        {
            result = (int)Math.Abs(val);
            return true;
        }
        result = 0;
        return false;
    }
}
