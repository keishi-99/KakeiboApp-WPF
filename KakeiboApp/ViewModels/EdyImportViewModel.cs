using CommunityToolkit.Mvvm.ComponentModel;
using System.Globalization;
using System.Text.RegularExpressions;

namespace KakeiboApp.ViewModels;

public class EdyPreviewRow
{
    public string Date { get; set; } = "";
    public string StoreName { get; set; } = "";
    public int Amount { get; set; }
}

public partial class EdyImportViewModel : ObservableObject
{
    [ObservableProperty] private string _pasteText = "";
    [ObservableProperty] private List<EdyPreviewRow> _previewRows = [];

    public int RowCount => PreviewRows.Count;

    // 日付行パターン: "2026/2/28(土)" "2026/2/28（土）" "2026/2/28 (土)"
    // \s* で日付と括弧の間のスペース有無に対応、[^）)]+ で閉じ括弧までの貪欲マッチを防止
    [GeneratedRegex(@"^(\d{4}/\d{1,2}/\d{1,2})\s*[（(][^）)]+[）)]")]
    private static partial Regex DateLineRegex();

    // お支払い行パターン（スペース区切り・タブ区切りどちらも対応）
    // グループ1: 時刻, グループ2: 店名, グループ3: 金額
    // 例: "15:06    すき家    お支払い        -1,240円"
    //     "19:06    ダイレックス 蓑原店    お支払い        -900円"
    // チャージ行は "お支払い" を含まないため自然に除外される
    [GeneratedRegex(@"^(\d{1,2}:\d{2})\s+(.+?)\s+お支払い\s+.*?(-?\d[\d,]*)円\s*$")]
    private static partial Regex PaymentLineRegex();

    partial void OnPasteTextChanged(string value) => Parse();

    partial void OnPreviewRowsChanged(List<EdyPreviewRow> value)
        => OnPropertyChanged(nameof(RowCount));

    public void Parse()
    {
        var result = new List<EdyPreviewRow>();
        if (string.IsNullOrWhiteSpace(PasteText))
        {
            PreviewRows = result;
            return;
        }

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

            result.Add(new EdyPreviewRow
            {
                Date      = currentDate,
                // 時刻を付与して同日・同額・同店舗の複数決済が重複と誤判定されるのを防ぐ
                StoreName = $"{storeName} ({time})",
                Amount    = amount,
            });
        }

        PreviewRows = result;
    }

    public List<(string date, int amount, string type, string? memo)> GetImportRows()
        => PreviewRows.Select(r => (r.Date, r.Amount, "expense", (string?)r.StoreName)).ToList();
}
