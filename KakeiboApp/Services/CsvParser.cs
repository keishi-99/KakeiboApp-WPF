using System.IO;
using System.Text;

namespace KakeiboApp.Services;

public static class CsvParser
{
    // ヘッダー行と残りの行を返す
    public static (List<string> headers, List<List<string>> rows) Parse(string filePath)
    {
        var text = ReadFile(filePath);
        var allRows = ParseRows(text);
        if (allRows.Count == 0) return ([], []);
        return (allRows[0], allRows.Skip(1).ToList());
    }

    // BOM検出 → UTF-8（厳格） → Shift-JIS の順でエンコーディングを解決
    // RegisterProvider は App 起動時に1回だけ呼ばれる前提
    private static string ReadFile(string path)
    {
        var bytes = File.ReadAllBytes(path);
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        try
        {
            return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true)
                .GetString(bytes);
        }
        catch (ArgumentException)
        {
            return Encoding.GetEncoding("shift_jis").GetString(bytes);
        }
    }

    // RFC 4180 準拠のCSVパーサー（クォートフィールド対応）
    private static List<List<string>> ParseRows(string text)
    {
        var rows = new List<List<string>>();
        var row = new List<string>();
        var field = new StringBuilder();
        bool inQuotes = false;
        int i = 0;
        while (i < text.Length)
        {
            var ch = text[i];
            if (inQuotes)
            {
                if (ch == '"' && i + 1 < text.Length && text[i + 1] == '"')
                { field.Append('"'); i += 2; continue; }
                if (ch == '"') { inQuotes = false; i++; continue; }
                field.Append(ch); i++;
            }
            else
            {
                if (ch == '"')  { inQuotes = true; i++; continue; }
                if (ch == ',')  { row.Add(field.ToString()); field.Clear(); i++; continue; }
                if (ch == '\r') { i++; continue; }
                if (ch == '\n')
                {
                    row.Add(field.ToString()); field.Clear();
                    if (row.Any(f => !string.IsNullOrWhiteSpace(f))) rows.Add(row);
                    row = []; i++; continue;
                }
                field.Append(ch); i++;
            }
        }
        if (field.Length > 0 || row.Count > 0)
        {
            row.Add(field.ToString());
            if (row.Any(f => !string.IsNullOrWhiteSpace(f))) rows.Add(row);
        }
        return rows;
    }
}
