using CommunityToolkit.Mvvm.ComponentModel;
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

    // 日付行パターン: "2026/2/28(土)" "2026/2/28（土）"
    private static readonly Regex DateLineRegex =
        new(@"^(\d{4}/\d{1,2}/\d{1,2})[（(].+[）)]", RegexOptions.Compiled);

    // お支払い行パターン（スペース区切り・タブ区切りどちらも対応）
    // 例: "15:06    すき家    お支払い        -1,240円"
    //     "19:06    ダイレックス 蓑原店    お支払い        -900円"
    // チャージ行は "お支払い" を含まないため自然に除外される
    private static readonly Regex PaymentLineRegex = new(
        @"^\d{1,2}:\d{2}\s+(.+?)\s+お支払い\s+.*?(-?\d[\d,]*)円\s*$",
        RegexOptions.Compiled);

    partial void OnPasteTextChanged(string value) => Parse();

    partial void OnPreviewRowsChanged(List<EdyPreviewRow> value)
        => OnPropertyChanged(nameof(RowCount));

    public void Parse()
    {
        var result = new List<EdyPreviewRow>();
        string? currentDate = null;

        foreach (var rawLine in PasteText.Split('\n'))
        {
            var line = rawLine.TrimEnd('\r');
            if (string.IsNullOrWhiteSpace(line)) continue;

            // 日付行の判定: "2026/2/28(土)" のような形式
            var dateMatch = DateLineRegex.Match(line.Trim());
            if (dateMatch.Success)
            {
                if (DateTime.TryParse(dateMatch.Groups[1].Value, out var dt))
                    currentDate = dt.ToString("yyyy-MM-dd");
                continue;
            }

            if (currentDate == null) continue;

            // お支払い行の判定（チャージ・ヘッダー等は "お支払い" を含まないためスキップ）
            var payMatch = PaymentLineRegex.Match(line);
            if (!payMatch.Success) continue;

            var storeName = payMatch.Groups[1].Value.Trim();
            var amountStr = payMatch.Groups[2].Value.Replace(",", "");
            if (!int.TryParse(amountStr, out var rawAmount)) continue;
            var amount = Math.Abs(rawAmount);
            if (amount <= 0) continue;

            result.Add(new EdyPreviewRow
            {
                Date      = currentDate,
                StoreName = storeName,
                Amount    = amount,
            });
        }

        PreviewRows = result;
    }

    public List<(string date, int amount, string type, string? memo)> GetImportRows()
        => PreviewRows.Select(r => (r.Date, r.Amount, "expense", (string?)r.StoreName)).ToList();
}
