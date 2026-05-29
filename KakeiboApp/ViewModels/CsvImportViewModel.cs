using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KakeiboApp.Services;

namespace KakeiboApp.ViewModels;

public class CsvColumnInfo {
    public string Header { get; set; } = "";
    public string Sample { get; set; } = "";
}

public partial class CsvImportViewModel : ObservableObject {
    private List<List<string>> _rows = [];

    [ObservableProperty] private List<string> _headers = [];
    [ObservableProperty] private List<CsvColumnInfo> _columnInfo = [];
    [ObservableProperty] private string? _dateColumn;
    [ObservableProperty] private string? _amountColumn;
    [ObservableProperty] private string? _memoColumn;
    [ObservableProperty] private string _importType = "expense";
    [ObservableProperty] private int _rowCount;

    [RelayCommand]
    private void SetImportType(string type) => ImportType = type;

    public void Load(string filePath) {
        var (headers, rows) = CsvParser.Parse(filePath);
        _rows = rows;
        Headers = headers;
        RowCount = rows.Count;
        ColumnInfo = headers.Select((h, i) => new CsvColumnInfo {
            Header = h,
            Sample = rows.Count > 0 && i < rows[0].Count ? rows[0][i] : "",
        }).ToList();

        // ヘッダー名からよく使われる列を自動推定
        DateColumn = headers.FirstOrDefault(h => h.Contains("日") || h.Contains("date", StringComparison.OrdinalIgnoreCase));
        AmountColumn = headers.FirstOrDefault(h => h.Contains("金額") || h.Contains("amount", StringComparison.OrdinalIgnoreCase));
        MemoColumn = headers.FirstOrDefault(h => h.Contains("店名") || h.Contains("商品") || h.Contains("memo", StringComparison.OrdinalIgnoreCase));
    }

    public List<(string date, int amount, string type, string? memo)> GetImportRows() {
        if (DateColumn == null || AmountColumn == null) return [];

        int dateIdx   = Headers.IndexOf(DateColumn);
        int amountIdx = Headers.IndexOf(AmountColumn);
        if (dateIdx < 0 || amountIdx < 0) return [];
        int memoIdx = MemoColumn != null ? Headers.IndexOf(MemoColumn) : -1;

        var result = new List<(string, int, string, string?)>();
        foreach (var row in _rows) {
            if (dateIdx >= row.Count || amountIdx >= row.Count) continue;
            var dateStr = ParseDate(row[dateIdx]);
            if (dateStr == null) continue;
            if (!TryParseAmount(row[amountIdx], out var amount)) continue;
            var memo = memoIdx >= 0 && memoIdx < row.Count ? row[memoIdx].Trim() : null;
            if (string.IsNullOrEmpty(memo)) memo = null;
            result.Add((dateStr, amount, ImportType, memo));
        }
        return result;
    }

    private static string? ParseDate(string raw) {
        // "/" を "-" に正規化してから CurrentCulture → InvariantCulture の順で解釈
        raw = raw.Trim().Replace("/", "-");
        if (DateTime.TryParse(raw, System.Globalization.CultureInfo.CurrentCulture,
                System.Globalization.DateTimeStyles.None, out var dt) ||
            DateTime.TryParse(raw, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out dt))
            return dt.ToString("yyyy-MM-dd");
        return null;
    }

    public static bool TryParseAmount(string raw, out int result) {
        var cleaned = raw.Trim()
            .Replace(",", "")
            .Replace("￥", "")
            .Replace("¥", "");
        if (double.TryParse(cleaned, System.Globalization.NumberStyles.Any,
                System.Globalization.CultureInfo.InvariantCulture, out var val)) {
            result = (int)Math.Abs(val);
            return true;
        }
        result = 0;
        return false;
    }
}
