using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KakeiboApp.Models;
using KakeiboApp.Services;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.RegularExpressions;

namespace KakeiboApp.ViewModels;

// DataGrid 1行分のデータ（支払い1件）。双方向バインドのため ObservableObject を継承
public partial class EdyEditableRow : ObservableObject
{
    [ObservableProperty] private string         _date          = "";
    [ObservableProperty] private string         _memo          = "";
    // string 型にすることで DataGridTextColumn での非数値入力時のサイレント失敗を防ぐ
    [ObservableProperty] private string         _amount        = "";
    [ObservableProperty] private Category?      _category;
    [ObservableProperty] private PaymentMethod? _paymentMethod;

    // DB登録時に使用するカテゴリID（Category が null の場合は 0）
    public int CategoryId => Category?.Id ?? 0;
}

public partial class EdyImportViewModel : ObservableObject
{
    private readonly DatabaseService _db;

    [ObservableProperty] private string _pasteText = "";
    [ObservableProperty] private ObservableCollection<EdyEditableRow> _previewRows = [];
    [ObservableProperty] private List<Category>       _expenseCategories = [];
    [ObservableProperty] private List<PaymentMethod>  _paymentMethods    = [];

    public int RowCount => PreviewRows.Count;

    // 日付行パターン: "2026/2/28(土)" "2026/2/28（土）" "2026/2/28 (土)"
    // \s* で日付と括弧の間のスペース有無に対応、[^）)]+ で閉じ括弧までの貪欲マッチを防止
    [GeneratedRegex(@"^(\d{4}/\d{1,2}/\d{1,2})\s*[（(][^）)]+[）)]")]
    private static partial Regex DateLineRegex();

    // お支払い行パターン（スペース区切り・タブ区切りどちらも対応、時刻は省略可）
    // グループ1: 時刻（省略時は空文字）, グループ2: 店名, グループ3: 金額
    [GeneratedRegex(@"^(?:(\d{1,2}:\d{2})\s+)?(.+?)\s+お支払い\s+.*?(-?\d[\d,]*)円\s*$")]
    private static partial Regex PaymentLineRegex();

    public EdyImportViewModel(DatabaseService db) => _db = db;

    // ダイアログを開く前に呼ぶ。支出カテゴリ・支払い方法をロードする
    public void LoadCategories()
    {
        ExpenseCategories = _db.GetCategories().Where(c => c.Type == "expense").ToList();
        // 先頭に「未設定」ダミーを挿入して ComboBox から null に戻せるようにする
        var pms = _db.GetPaymentMethods();
        pms.Insert(0, new PaymentMethod { Id = 0, Name = "未設定" });
        PaymentMethods = pms;
    }

    partial void OnPasteTextChanged(string value) => Parse();

    partial void OnPreviewRowsChanged(ObservableCollection<EdyEditableRow> value)
        => OnPropertyChanged(nameof(RowCount));

    // 行削除コマンド
    [RelayCommand]
    private void DeleteRow(EdyEditableRow row)
    {
        PreviewRows.Remove(row);
        OnPropertyChanged(nameof(RowCount));
    }

    public void Parse()
    {
        var result = new ObservableCollection<EdyEditableRow>();
        if (string.IsNullOrWhiteSpace(PasteText))
        {
            PreviewRows = result;
            return;
        }

        // パース時点の先頭支出カテゴリをデフォルトとしてセット
        var defaultCategory = ExpenseCategories.FirstOrDefault();
        // 支払い方法のデフォルトは「EDY」（大文字小文字を区別せず検索、なければ null）
        var defaultPaymentMethod = PaymentMethods.FirstOrDefault(p => string.Equals(p.Name, "EDY", StringComparison.OrdinalIgnoreCase));

        string? currentDate = null;

        foreach (var rawLine in PasteText.Split('\n'))
        {
            var line = rawLine.TrimEnd('\r');
            if (string.IsNullOrWhiteSpace(line)) continue;

            // 日付行の判定: "2026/2/28(土)" のような形式
            var dateMatch = DateLineRegex().Match(line.Trim());
            if (dateMatch.Success)
            {
                // パース失敗時は null にリセットして前日付で誤インポートされるのを防ぐ
                currentDate = DateTime.TryParse(dateMatch.Groups[1].Value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt)
                    ? dt.ToString("yyyy-MM-dd")
                    : null;
                continue;
            }

            if (currentDate == null) continue;

            // "お支払い" を含まない行（チャージ・ヘッダー等）を正規表現より前に高速除外
            if (!line.Contains("お支払い")) continue;

            var payMatch = PaymentLineRegex().Match(line.Trim());
            if (!payMatch.Success) continue;

            var time      = payMatch.Groups[1].Value;
            var storeName = payMatch.Groups[2].Value.Trim();
            // TrimStart('-') で符号を除いてからパース（Math.Abs による OverflowException を回避）
            var amountStr = payMatch.Groups[3].Value.Replace(",", "").TrimStart('-');
            if (!int.TryParse(amountStr, out var amount)) continue;
            if (amount <= 0) continue;

            result.Add(new EdyEditableRow
            {
                Date          = currentDate,
                // 時刻がある場合だけ付与する（同日・同額・同店舗の複数決済が重複と誤判定されるのを防ぐため）
                Memo          = string.IsNullOrEmpty(time) ? storeName : $"{storeName} ({time})",
                Amount        = amount.ToString(),
                Category      = defaultCategory,
                PaymentMethod = defaultPaymentMethod,
            });
        }

        PreviewRows = result;
    }

    public List<(string date, int amount, string type, int categoryId, string? memo, int? paymentMethodId)> GetImportRows()
        // 日付は CsvImportViewModel.ParseDate で自動正規化（"2026/02/28" 等も yyyy-MM-dd に統一）
        // 金額は CsvImportViewModel.TryParseAmount で通貨記号・カンマ等の入力揺れに対応
        // いずれも変換失敗は空文字/0 → インポート前バリデーションで検出される
        => PreviewRows.Select(r => (
            CsvImportViewModel.ParseDate(r.Date) ?? r.Date,
            CsvImportViewModel.TryParseAmount(r.Amount ?? "", out var amt) ? amt : 0,
            "expense",
            r.CategoryId,
            (string?)r.Memo,
            r.PaymentMethod is { Id: > 0 } pm ? pm.Id : (int?)null
        )).ToList();
}
