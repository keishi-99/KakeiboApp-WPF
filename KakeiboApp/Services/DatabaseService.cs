using KakeiboApp.Models;
using Microsoft.Data.Sqlite;
using System.IO;

namespace KakeiboApp.Services;

public class DatabaseService
{
    private static readonly DatabaseService _instance = new();
    public static DatabaseService Instance => _instance;

    private readonly string _connectionString;

    public DatabaseService()
    {
        var dir = AppDomain.CurrentDomain.BaseDirectory;
        var dbPath = Path.Combine(dir, "kakeibo.db");
        _connectionString = $"Data Source={dbPath}";
        InitializeDatabase();
    }

    private SqliteConnection CreateConnection() => new(_connectionString);

    private void InitializeDatabase()
    {
        using var conn = CreateConnection();
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            CREATE TABLE IF NOT EXISTS settings (
                key   TEXT PRIMARY KEY,
                value TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS categories (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                name TEXT NOT NULL,
                type TEXT NOT NULL,
                color TEXT NOT NULL DEFAULT '#6B7280',
                is_default INTEGER NOT NULL DEFAULT 0
            );
            CREATE TABLE IF NOT EXISTS transactions (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                date TEXT NOT NULL,
                amount INTEGER NOT NULL,
                type TEXT NOT NULL,
                category_id INTEGER NOT NULL,
                memo TEXT,
                recurring_id INTEGER,
                created_at TEXT NOT NULL DEFAULT (datetime('now','localtime'))
            );
            CREATE TABLE IF NOT EXISTS recurring_transactions (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                name TEXT NOT NULL,
                amount INTEGER NOT NULL,
                type TEXT NOT NULL,
                category_id INTEGER NOT NULL,
                day_of_month INTEGER NOT NULL DEFAULT 1,
                is_active INTEGER NOT NULL DEFAULT 1,
                memo TEXT
            );
            CREATE TABLE IF NOT EXISTS budgets (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                year INTEGER NOT NULL,
                month INTEGER NOT NULL,
                category_id INTEGER,
                amount INTEGER NOT NULL
            );
            CREATE TABLE IF NOT EXISTS payment_methods (
                id   INTEGER PRIMARY KEY AUTOINCREMENT,
                name TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_transactions_lookup
                ON transactions(date, amount, type);
        ";
        cmd.ExecuteNonQuery();
        SeedDefaultCategories(conn);
        SeedDefaultPaymentMethods(conn);
        MigrateSortOrder(conn);
        MigratePaymentMethodColumn(conn);
    }

    private static void MigratePaymentMethodColumn(SqliteConnection conn)
    {
        // transactions テーブルに payment_method_id 列が未存在なら追加する
        using var check = conn.CreateCommand();
        check.CommandText = "SELECT COUNT(*) FROM pragma_table_info('transactions') WHERE name='payment_method_id'";
        var exists = (long)(check.ExecuteScalar() ?? 0L) > 0;
        if (!exists)
        {
            using var alter = conn.CreateCommand();
            alter.CommandText = "ALTER TABLE transactions ADD COLUMN payment_method_id INTEGER";
            alter.ExecuteNonQuery();
        }
    }

    private static void MigrateSortOrder(SqliteConnection conn)
    {
        // sort_order 列が未存在なら追加し、既存行に id ベースの初期値を設定する
        using var check = conn.CreateCommand();
        check.CommandText = "SELECT COUNT(*) FROM pragma_table_info('categories') WHERE name='sort_order'";
        var exists = (long)(check.ExecuteScalar() ?? 0L) > 0;
        if (!exists)
        {
            using var alter = conn.CreateCommand();
            alter.CommandText = "ALTER TABLE categories ADD COLUMN sort_order INTEGER NOT NULL DEFAULT 0";
            alter.ExecuteNonQuery();

            using var init = conn.CreateCommand();
            init.CommandText = "UPDATE categories SET sort_order = id WHERE sort_order = 0";
            init.ExecuteNonQuery();
        }
    }

    private static void SeedDefaultPaymentMethods(SqliteConnection conn)
    {
        // settings テーブルのフラグで「シード済み」かを管理する
        // COUNT = 0 チェックだけでは「全削除 → 再起動」時に意図せず再シードされてしまうため
        using var checkSetting = conn.CreateCommand();
        checkSetting.CommandText = "SELECT COUNT(*) FROM settings WHERE key = 'payment_methods_seeded'";
        if ((long)(checkSetting.ExecuteScalar() ?? 0L) > 0) return;

        using var check = conn.CreateCommand();
        check.CommandText = "SELECT COUNT(*) FROM payment_methods";
        var count = (long)(check.ExecuteScalar() ?? 0L);
        if (count == 0)
        {
            var defaults = new[] { "現金", "EDY", "クレジットカード" };
            using var ins = conn.CreateCommand();
            ins.CommandText = "INSERT INTO payment_methods (name) VALUES (@n)";
            var pName = ins.Parameters.Add("@n", SqliteType.Text);
            foreach (var name in defaults)
            {
                pName.Value = name;
                ins.ExecuteNonQuery();
            }
        }

        // シード済みフラグを記録（初回のみ）
        using var setSetting = conn.CreateCommand();
        setSetting.CommandText = "INSERT INTO settings (key, value) VALUES ('payment_methods_seeded', 'true')";
        setSetting.ExecuteNonQuery();
    }

    private void SeedDefaultCategories(SqliteConnection conn)
    {
        using var check = conn.CreateCommand();
        check.CommandText = "SELECT COUNT(*) FROM categories WHERE is_default = 1";
        var count = (long)(check.ExecuteScalar() ?? 0L);
        if (count > 0) return;

        var defaults = new[]
        {
            ("食費",     "expense", "#EF4444"),
            ("交通費",   "expense", "#F97316"),
            ("日用品",   "expense", "#F59E0B"),
            ("娯楽",     "expense", "#8B5CF6"),
            ("医療",     "expense", "#06B6D4"),
            ("その他",   "expense", "#6B7280"),
            ("給与",     "income",  "#22C55E"),
            ("副収入",   "income",  "#10B981"),
        };
        using var ins = conn.CreateCommand();
        ins.CommandText = "INSERT INTO categories (name, type, color, is_default) VALUES (@n, @t, @c, 1)";
        var pName  = ins.Parameters.Add("@n", SqliteType.Text);
        var pType  = ins.Parameters.Add("@t", SqliteType.Text);
        var pColor = ins.Parameters.Add("@c", SqliteType.Text);
        foreach (var (name, type, color) in defaults)
        {
            pName.Value  = name;
            pType.Value  = type;
            pColor.Value = color;
            ins.ExecuteNonQuery();
        }
    }

    // ─── 支払い方法 ──────────────────────────────────────────────

    public List<PaymentMethod> GetPaymentMethods()
    {
        var list = new List<PaymentMethod>();
        using var conn = CreateConnection();
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id, name FROM payment_methods ORDER BY id";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            list.Add(new PaymentMethod { Id = reader.GetInt32(0), Name = reader.GetString(1) });
        return list;
    }

    public void CreatePaymentMethod(string name)
    {
        using var conn = CreateConnection();
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "INSERT INTO payment_methods (name) VALUES (@n)";
        cmd.Parameters.AddWithValue("@n", name);
        cmd.ExecuteNonQuery();
    }

    public void DeletePaymentMethod(int id)
    {
        using var conn = CreateConnection();
        conn.Open();
        // 参照している取引の payment_method_id を先に NULL にしてから削除する（孤立参照を防ぐ）
        using var tx = conn.BeginTransaction();
        using var cmdUpdate = conn.CreateCommand();
        cmdUpdate.Transaction = tx;
        cmdUpdate.CommandText = "UPDATE transactions SET payment_method_id = NULL WHERE payment_method_id = @id";
        cmdUpdate.Parameters.AddWithValue("@id", id);
        cmdUpdate.ExecuteNonQuery();

        using var cmdDelete = conn.CreateCommand();
        cmdDelete.Transaction = tx;
        cmdDelete.CommandText = "DELETE FROM payment_methods WHERE id = @id";
        cmdDelete.Parameters.AddWithValue("@id", id);
        cmdDelete.ExecuteNonQuery();

        tx.Commit();
    }

    // ─── カテゴリ ────────────────────────────────────────────

    public List<Category> GetCategories()
    {
        var list = new List<Category>();
        using var conn = CreateConnection();
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id, name, type, color, is_default, sort_order FROM categories ORDER BY type, sort_order, id";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            list.Add(new Category
            {
                Id        = reader.GetInt32(0),
                Name      = reader.GetString(1),
                Type      = reader.GetString(2),
                Color     = reader.GetString(3),
                IsDefault = reader.GetInt32(4),
                SortOrder = reader.GetInt32(5),
            });
        return list;
    }

    public void CreateCategory(string name, string type, string color)
    {
        using var conn = CreateConnection();
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            INSERT INTO categories (name, type, color, sort_order)
            VALUES (@n, @t, @c,
                (SELECT COALESCE(MAX(sort_order), 0) + 1 FROM categories WHERE type = @t))";
        cmd.Parameters.AddWithValue("@n", name);
        cmd.Parameters.AddWithValue("@t", type);
        cmd.Parameters.AddWithValue("@c", color);
        cmd.ExecuteNonQuery();
    }

    public void SwapCategorySortOrder(int idA, int orderA, int idB, int orderB)
    {
        using var conn = CreateConnection();
        conn.Open();
        using var tx  = conn.BeginTransaction();
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "UPDATE categories SET sort_order = @o WHERE id = @id";
        var pOrder = cmd.Parameters.Add("@o",   SqliteType.Integer);
        var pId    = cmd.Parameters.Add("@id",  SqliteType.Integer);
        pOrder.Value = orderB; pId.Value = idA; cmd.ExecuteNonQuery();
        pOrder.Value = orderA; pId.Value = idB; cmd.ExecuteNonQuery();
        tx.Commit();
    }

    public void UpdateCategory(int id, string name, string color)
    {
        using var conn = CreateConnection();
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE categories SET name = @n, color = @c WHERE id = @id";
        cmd.Parameters.AddWithValue("@n", name);
        cmd.Parameters.AddWithValue("@c", color);
        cmd.Parameters.AddWithValue("@id", id);
        cmd.ExecuteNonQuery();
    }

    public void DeleteCategory(int id)
    {
        using var conn = CreateConnection();
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM categories WHERE id = @id AND is_default = 0";
        cmd.Parameters.AddWithValue("@id", id);
        cmd.ExecuteNonQuery();
    }

    // ─── 収支 ─────────────────────────────────────────────────

    public List<Transaction> GetTransactions(int year, int month)
    {
        var list = new List<Transaction>();
        using var conn = CreateConnection();
        conn.Open();
        using var cmd = conn.CreateCommand();
        var ym = $"{year}-{month:D2}";
        cmd.CommandText = @"
            SELECT t.id, t.date, t.amount, t.type, t.category_id,
                   t.memo, t.recurring_id, t.created_at,
                   c.name, c.color,
                   t.payment_method_id, p.name AS payment_method_name
            FROM transactions t
            JOIN categories c ON t.category_id = c.id
            LEFT JOIN payment_methods p ON t.payment_method_id = p.id
            WHERE strftime('%Y-%m', t.date) = @ym
            ORDER BY t.date DESC, t.id DESC";
        cmd.Parameters.AddWithValue("@ym", ym);
        using var r = cmd.ExecuteReader();
        while (r.Read())
            list.Add(new Transaction
            {
                Id                = r.GetInt32(0),
                Date              = r.GetString(1),
                Amount            = r.GetInt32(2),
                Type              = r.GetString(3),
                CategoryId        = r.GetInt32(4),
                Memo              = r.IsDBNull(5) ? null : r.GetString(5),
                RecurringId       = r.IsDBNull(6) ? null : r.GetInt32(6),
                CreatedAt         = r.GetString(7),
                CategoryName      = r.GetString(8),
                CategoryColor     = r.GetString(9),
                PaymentMethodId   = r.IsDBNull(10) ? null : r.GetInt32(10),
                PaymentMethodName = r.IsDBNull(11) ? null : r.GetString(11),
            });
        return list;
    }

    public List<Transaction> GetRecentTransactions(int limit)
    {
        var list = new List<Transaction>();
        using var conn = CreateConnection();
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT t.id, t.date, t.amount, t.type, t.category_id,
                   t.memo, t.recurring_id, t.created_at,
                   c.name, c.color,
                   t.payment_method_id, p.name AS payment_method_name
            FROM transactions t
            JOIN categories c ON t.category_id = c.id
            LEFT JOIN payment_methods p ON t.payment_method_id = p.id
            ORDER BY t.date DESC, t.id DESC
            LIMIT @limit";
        cmd.Parameters.AddWithValue("@limit", limit);
        using var r = cmd.ExecuteReader();
        while (r.Read())
            list.Add(new Transaction
            {
                Id                = r.GetInt32(0),
                Date              = r.GetString(1),
                Amount            = r.GetInt32(2),
                Type              = r.GetString(3),
                CategoryId        = r.GetInt32(4),
                Memo              = r.IsDBNull(5) ? null : r.GetString(5),
                RecurringId       = r.IsDBNull(6) ? null : r.GetInt32(6),
                CreatedAt         = r.GetString(7),
                CategoryName      = r.GetString(8),
                CategoryColor     = r.GetString(9),
                PaymentMethodId   = r.IsDBNull(10) ? null : r.GetInt32(10),
                PaymentMethodName = r.IsDBNull(11) ? null : r.GetString(11),
            });
        return list;
    }

    public void CreateTransaction(string date, int amount, string type, int categoryId, string? memo, int? paymentMethodId = null)
    {
        using var conn = CreateConnection();
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "INSERT INTO transactions (date, amount, type, category_id, memo, payment_method_id) VALUES (@d,@a,@t,@c,@m,@pm)";
        cmd.Parameters.AddWithValue("@d",  date);
        cmd.Parameters.AddWithValue("@a",  amount);
        cmd.Parameters.AddWithValue("@t",  type);
        cmd.Parameters.AddWithValue("@c",  categoryId);
        cmd.Parameters.AddWithValue("@m",  (object?)memo ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@pm", (object?)paymentMethodId ?? DBNull.Value);
        cmd.ExecuteNonQuery();
    }

    public void UpdateTransaction(int id, string date, int amount, string type, int categoryId, string? memo, int? paymentMethodId = null)
    {
        using var conn = CreateConnection();
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE transactions SET date=@d, amount=@a, type=@t, category_id=@c, memo=@m, payment_method_id=@pm WHERE id=@id";
        cmd.Parameters.AddWithValue("@d",  date);
        cmd.Parameters.AddWithValue("@a",  amount);
        cmd.Parameters.AddWithValue("@t",  type);
        cmd.Parameters.AddWithValue("@c",  categoryId);
        cmd.Parameters.AddWithValue("@m",  (object?)memo ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@pm", (object?)paymentMethodId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@id", id);
        cmd.ExecuteNonQuery();
    }

    public void DeleteTransaction(int id)
    {
        using var conn = CreateConnection();
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM transactions WHERE id = @id";
        cmd.Parameters.AddWithValue("@id", id);
        cmd.ExecuteNonQuery();
    }

    // ─── 集計 ─────────────────────────────────────────────────

    public List<MonthlySummary> GetMonthlySummary(int months)
    {
        var list = new List<MonthlySummary>();
        using var conn = CreateConnection();
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT strftime('%Y-%m', date) as yearMonth,
                   SUM(CASE WHEN type='income'  THEN amount ELSE 0 END) as income,
                   SUM(CASE WHEN type='expense' THEN amount ELSE 0 END) as expense
            FROM transactions
            WHERE date IS NOT NULL
              AND date >= date('now', '-' || @m || ' months')
            GROUP BY yearMonth
            HAVING yearMonth IS NOT NULL
            ORDER BY yearMonth ASC";
        cmd.Parameters.AddWithValue("@m", months);
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            if (r.IsDBNull(0)) continue;
            list.Add(new MonthlySummary
            {
                YearMonth = r.GetString(0),
                Income    = r.IsDBNull(1) ? 0 : r.GetInt32(1),
                Expense   = r.IsDBNull(2) ? 0 : r.GetInt32(2),
            });
        }
        return list;
    }

    public List<CategorySummary> GetCategorySummary(int year, int month)
    {
        var list = new List<CategorySummary>();
        using var conn = CreateConnection();
        conn.Open();
        using var cmd = conn.CreateCommand();
        var ym = $"{year}-{month:D2}";
        cmd.CommandText = @"
            SELECT t.category_id, c.name, c.color, SUM(t.amount) as total
            FROM transactions t
            JOIN categories c ON t.category_id = c.id
            WHERE t.type = 'expense' AND strftime('%Y-%m', t.date) = @ym
            GROUP BY t.category_id
            ORDER BY total DESC";
        cmd.Parameters.AddWithValue("@ym", ym);
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            if (r.IsDBNull(0) || r.IsDBNull(1) || r.IsDBNull(2) || r.IsDBNull(3)) continue;
            list.Add(new CategorySummary
            {
                CategoryId = r.GetInt32(0),
                Name       = r.GetString(1),
                Color      = r.GetString(2),
                Total      = r.GetInt32(3),
            });
        }
        return list;
    }

    public List<CategorySummary> GetCategorySummaryByType(int year, int month, string type)
    {
        var list = new List<CategorySummary>();
        using var conn = CreateConnection();
        conn.Open();
        using var cmd = conn.CreateCommand();
        var ym = $"{year}-{month:D2}";
        cmd.CommandText = @"
            SELECT t.category_id, c.name, c.color, SUM(t.amount) as total
            FROM transactions t
            JOIN categories c ON t.category_id = c.id
            WHERE t.type = @type AND strftime('%Y-%m', t.date) = @ym
            GROUP BY t.category_id
            ORDER BY total DESC";
        cmd.Parameters.AddWithValue("@type", type);
        cmd.Parameters.AddWithValue("@ym", ym);
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            if (r.IsDBNull(0) || r.IsDBNull(1) || r.IsDBNull(2) || r.IsDBNull(3)) continue;
            list.Add(new CategorySummary
            {
                CategoryId = r.GetInt32(0),
                Name       = r.GetString(1),
                Color      = r.GetString(2),
                Total      = r.GetInt32(3),
            });
        }
        return list;
    }

    public List<CategorySummary> GetAnnualCategorySummary(int year, string type)
    {
        var list = new List<CategorySummary>();
        using var conn = CreateConnection();
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT t.category_id, c.name, c.color, SUM(t.amount) as total
            FROM transactions t
            JOIN categories c ON t.category_id = c.id
            WHERE t.type = @type AND strftime('%Y', t.date) = @y
            GROUP BY t.category_id
            ORDER BY total DESC";
        cmd.Parameters.AddWithValue("@type", type);
        cmd.Parameters.AddWithValue("@y", year.ToString());
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            if (r.IsDBNull(0) || r.IsDBNull(1) || r.IsDBNull(2) || r.IsDBNull(3)) continue;
            list.Add(new CategorySummary
            {
                CategoryId = r.GetInt32(0),
                Name       = r.GetString(1),
                Color      = r.GetString(2),
                Total      = r.GetInt32(3),
            });
        }
        return list;
    }

    // 年間を月別・カテゴリ別に集計する（積み上げ棒グラフ用）
    // 戻り値: (月番号 1〜12, カテゴリ名, カテゴリ色, 合計金額)
    public List<(int month, string name, string color, int total)> GetAnnualMonthlyCategorySummary(int year, string type)
    {
        var list = new List<(int, string, string, int)>();
        using var conn = CreateConnection();
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT CAST(strftime('%m', t.date) AS INTEGER) as month,
                   c.name, c.color, SUM(t.amount) as total
            FROM transactions t
            JOIN categories c ON t.category_id = c.id
            WHERE t.type = @type AND strftime('%Y', t.date) = @y
            GROUP BY month, t.category_id
            ORDER BY month, total DESC";
        cmd.Parameters.AddWithValue("@type", type);
        cmd.Parameters.AddWithValue("@y", year.ToString());
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            if (r.IsDBNull(0) || r.IsDBNull(1) || r.IsDBNull(2) || r.IsDBNull(3)) continue;
            list.Add((r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetInt32(3)));
        }
        return list;
    }

    // 指定カテゴリの月ごとの合計を返す（キー: 月 1〜12。取引のない月は含まれない）
    public Dictionary<int, int> GetCategoryMonthlyTotals(int year, int categoryId)
    {
        var result = new Dictionary<int, int>();
        using var conn = CreateConnection();
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT CAST(strftime('%m', date) AS INTEGER) as month, SUM(amount) as total
            FROM transactions
            WHERE category_id = @c AND date IS NOT NULL AND strftime('%Y', date) = @y
            GROUP BY month";
        cmd.Parameters.AddWithValue("@c", categoryId);
        cmd.Parameters.AddWithValue("@y", year.ToString());
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            if (r.IsDBNull(0) || r.IsDBNull(1)) continue;
            result[r.GetInt32(0)] = r.GetInt32(1);
        }
        return result;
    }

    // 指定カテゴリの年ごとの合計を返す（キー: 西暦年。取引のない年は含まれない）
    public Dictionary<int, int> GetCategoryYearlyTotals(int categoryId)
    {
        var result = new Dictionary<int, int>();
        using var conn = CreateConnection();
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT CAST(strftime('%Y', date) AS INTEGER) as year, SUM(amount) as total
            FROM transactions
            WHERE category_id = @c AND date IS NOT NULL
            GROUP BY year";
        cmd.Parameters.AddWithValue("@c", categoryId);
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            if (r.IsDBNull(0) || r.IsDBNull(1)) continue;
            result[r.GetInt32(0)] = r.GetInt32(1);
        }
        return result;
    }

    // 取引のある年を古い順に返す（カテゴリ比較で、比べる年を選ぶ一覧に使う）
    public List<int> GetTransactionYears()
    {
        var list = new List<int>();
        using var conn = CreateConnection();
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT DISTINCT CAST(strftime('%Y', date) AS INTEGER) as year
            FROM transactions
            WHERE date IS NOT NULL
            ORDER BY year";
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            if (r.IsDBNull(0)) continue;
            list.Add(r.GetInt32(0));
        }
        return list;
    }

    public List<MonthlySummary> GetAnnualSummary(int year)
    {
        var list = new List<MonthlySummary>();
        using var conn = CreateConnection();
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT strftime('%Y-%m', date) as yearMonth,
                   SUM(CASE WHEN type='income'  THEN amount ELSE 0 END) as income,
                   SUM(CASE WHEN type='expense' THEN amount ELSE 0 END) as expense
            FROM transactions
            WHERE date IS NOT NULL
              AND strftime('%Y', date) = @y
            GROUP BY yearMonth
            HAVING yearMonth IS NOT NULL
            ORDER BY yearMonth ASC";
        cmd.Parameters.AddWithValue("@y", year.ToString());
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            if (r.IsDBNull(0)) continue;
            list.Add(new MonthlySummary
            {
                YearMonth = r.GetString(0),
                Income    = r.IsDBNull(1) ? 0 : r.GetInt32(1),
                Expense   = r.IsDBNull(2) ? 0 : r.GetInt32(2),
            });
        }
        return list;
    }

    // 支出のある年を古い順に返す（レポートの年比較で、比べる年を選ぶ一覧に使う）
    public List<int> GetExpenseYears()
    {
        var list = new List<int>();
        using var conn = CreateConnection();
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT DISTINCT CAST(strftime('%Y', date) AS INTEGER) as year
            FROM transactions
            WHERE type = 'expense' AND date IS NOT NULL
            ORDER BY year";
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            if (r.IsDBNull(0)) continue;
            list.Add(r.GetInt32(0));
        }
        return list;
    }

    // 指定年の「月間合計予算」（カテゴリ未指定の予算）を月ごとに返す（キー: 月 1〜12）
    public Dictionary<int, int> GetAnnualOverallBudgets(int year)
    {
        var result = new Dictionary<int, int>();
        using var conn = CreateConnection();
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT month, amount FROM budgets WHERE year=@y AND category_id IS NULL";
        cmd.Parameters.AddWithValue("@y", year);
        using var r = cmd.ExecuteReader();
        while (r.Read())
            result[r.GetInt32(0)] = r.GetInt32(1);
        return result;
    }

    // 指定年の支出を、固定費（固定費から自動登録された取引）と変動費（それ以外）に分けて月ごとに返す
    public List<(int month, int fixedCost, int variableCost)> GetAnnualFixedVariable(int year)
    {
        var list = new List<(int, int, int)>();
        using var conn = CreateConnection();
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT CAST(strftime('%m', date) AS INTEGER) as month,
                   SUM(CASE WHEN recurring_id IS NOT NULL THEN amount ELSE 0 END) as fixedCost,
                   SUM(CASE WHEN recurring_id IS NULL     THEN amount ELSE 0 END) as variableCost
            FROM transactions
            WHERE type = 'expense'
              AND date IS NOT NULL
              AND strftime('%Y', date) = @y
            GROUP BY month";
        cmd.Parameters.AddWithValue("@y", year.ToString());
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            if (r.IsDBNull(0)) continue;
            list.Add((r.GetInt32(0), r.IsDBNull(1) ? 0 : r.GetInt32(1), r.IsDBNull(2) ? 0 : r.GetInt32(2)));
        }
        return list;
    }

    // ─── 固定費 ────────────────────────────────────────────────

    public List<RecurringTransaction> GetRecurringTransactions()
    {
        var list = new List<RecurringTransaction>();
        using var conn = CreateConnection();
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            SELECT r.id, r.name, r.amount, r.type, r.category_id,
                   r.day_of_month, r.is_active, r.memo,
                   c.name, c.color
            FROM recurring_transactions r
            JOIN categories c ON r.category_id = c.id
            ORDER BY r.id";
        using var r = cmd.ExecuteReader();
        while (r.Read())
            list.Add(new RecurringTransaction
            {
                Id            = r.GetInt32(0),
                Name          = r.GetString(1),
                Amount        = r.GetInt32(2),
                Type          = r.GetString(3),
                CategoryId    = r.GetInt32(4),
                DayOfMonth    = r.GetInt32(5),
                IsActive      = r.GetInt32(6),
                Memo          = r.IsDBNull(7) ? null : r.GetString(7),
                CategoryName  = r.GetString(8),
                CategoryColor = r.GetString(9),
            });
        return list;
    }

    public void CreateRecurring(RecurringTransaction data)
    {
        using var conn = CreateConnection();
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            INSERT INTO recurring_transactions
              (name, amount, type, category_id, day_of_month, is_active, memo)
            VALUES (@n, @a, @t, @c, @d, @ia, @m)";
        cmd.Parameters.AddWithValue("@n",  data.Name);
        cmd.Parameters.AddWithValue("@a",  data.Amount);
        cmd.Parameters.AddWithValue("@t",  data.Type);
        cmd.Parameters.AddWithValue("@c",  data.CategoryId);
        cmd.Parameters.AddWithValue("@d",  data.DayOfMonth);
        cmd.Parameters.AddWithValue("@ia", data.IsActive);
        cmd.Parameters.AddWithValue("@m",  (object?)data.Memo ?? DBNull.Value);
        cmd.ExecuteNonQuery();
    }

    public void UpdateRecurring(int id, RecurringTransaction data)
    {
        using var conn = CreateConnection();
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            UPDATE recurring_transactions
            SET name=@n, amount=@a, type=@t, category_id=@c,
                day_of_month=@d, is_active=@ia, memo=@m
            WHERE id=@id";
        cmd.Parameters.AddWithValue("@n",  data.Name);
        cmd.Parameters.AddWithValue("@a",  data.Amount);
        cmd.Parameters.AddWithValue("@t",  data.Type);
        cmd.Parameters.AddWithValue("@c",  data.CategoryId);
        cmd.Parameters.AddWithValue("@d",  data.DayOfMonth);
        cmd.Parameters.AddWithValue("@ia", data.IsActive);
        cmd.Parameters.AddWithValue("@m",  (object?)data.Memo ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@id", id);
        cmd.ExecuteNonQuery();
    }

    public void DeleteRecurring(int id)
    {
        using var conn = CreateConnection();
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM recurring_transactions WHERE id = @id";
        cmd.Parameters.AddWithValue("@id", id);
        cmd.ExecuteNonQuery();
    }

    public void ApplyRecurring(int year, int month)
    {
        var ym = $"{year}-{month:D2}";
        using var conn = CreateConnection();
        conn.Open();

        using var selCmd = conn.CreateCommand();
        selCmd.CommandText = @"
            SELECT id, amount, type, category_id, day_of_month, memo
            FROM recurring_transactions
            WHERE is_active = 1
              AND id NOT IN (
                SELECT recurring_id FROM transactions
                WHERE recurring_id IS NOT NULL
                  AND strftime('%Y-%m', date) = @ym
              )";
        selCmd.Parameters.AddWithValue("@ym", ym);

        var pending = new List<(int id, int amount, string type, int catId, int day, string? memo)>();
        using (var r = selCmd.ExecuteReader())
            while (r.Read())
                pending.Add((
                    r.GetInt32(0), r.GetInt32(1), r.GetString(2),
                    r.GetInt32(3), r.GetInt32(4),
                    r.IsDBNull(5) ? null : r.GetString(5)
                ));

        foreach (var (id, amount, type, catId, dom, memo) in pending)
        {
            var daysInMonth = DateTime.DaysInMonth(year, month);
            var day = Math.Min(dom, daysInMonth);
            var date = $"{ym}-{day:D2}";
            using var ins = conn.CreateCommand();
            ins.CommandText = @"
                INSERT INTO transactions (date, amount, type, category_id, memo, recurring_id)
                VALUES (@d, @a, @t, @c, @m, @rid)";
            ins.Parameters.AddWithValue("@d",   date);
            ins.Parameters.AddWithValue("@a",   amount);
            ins.Parameters.AddWithValue("@t",   type);
            ins.Parameters.AddWithValue("@c",   catId);
            ins.Parameters.AddWithValue("@m",   (object?)memo ?? DBNull.Value);
            ins.Parameters.AddWithValue("@rid", id);
            ins.ExecuteNonQuery();
        }
    }

    // ─── CSV インポート ────────────────────────────────────────

    // 「未分類」カテゴリを取得、なければ作成してIDを返す
    public int GetOrCreateUnclassifiedCategory(string type)
    {
        using var conn = CreateConnection();
        conn.Open();
        using var sel = conn.CreateCommand();
        sel.CommandText = "SELECT id FROM categories WHERE name='未分類' AND type=@t LIMIT 1";
        sel.Parameters.AddWithValue("@t", type);
        var existingId = sel.ExecuteScalar();
        if (existingId != null && existingId != DBNull.Value) return Convert.ToInt32(existingId);

        using var ins = conn.CreateCommand();
        ins.CommandText = "INSERT INTO categories (name, type, color) VALUES ('未分類', @t, '#6B7280'); SELECT last_insert_rowid()";
        ins.Parameters.AddWithValue("@t", type);
        return Convert.ToInt32(ins.ExecuteScalar()!);
    }

    // SQLiteトランザクションでまとめてINSERT（件数を返す）
    // 同日・同額・同メモの重複行をスキップし (挿入数, スキップ数) を返す
    public (int inserted, int skipped) BulkInsertWithDuplicateCheck(
        List<(string date, int amount, string type, int categoryId, string? memo, int? paymentMethodId)> rows)
    {
        using var conn = CreateConnection();
        conn.Open();
        using var tx = conn.BeginTransaction();

        using var checkCmd = conn.CreateCommand();
        checkCmd.Transaction = tx;
        // SQLite の IS 演算子は NULL 安全な等価比較（IS NOT DISTINCT FROM 相当）のため簡潔に書ける
        checkCmd.CommandText = @"
            SELECT COUNT(*) FROM transactions
            WHERE date = @d AND amount = @a AND type = @t
              AND memo IS @m";
        var ckD = checkCmd.Parameters.Add("@d", SqliteType.Text);
        var ckA = checkCmd.Parameters.Add("@a", SqliteType.Integer);
        var ckT = checkCmd.Parameters.Add("@t", SqliteType.Text);
        var ckM = checkCmd.Parameters.Add("@m", SqliteType.Text);

        using var insCmd = conn.CreateCommand();
        insCmd.Transaction = tx;
        insCmd.CommandText = "INSERT INTO transactions (date, amount, type, category_id, memo, payment_method_id) VALUES (@d,@a,@t,@c,@m,@pm)";
        var inD  = insCmd.Parameters.Add("@d",  SqliteType.Text);
        var inA  = insCmd.Parameters.Add("@a",  SqliteType.Integer);
        var inT  = insCmd.Parameters.Add("@t",  SqliteType.Text);
        var inC  = insCmd.Parameters.Add("@c",  SqliteType.Integer);
        var inM  = insCmd.Parameters.Add("@m",  SqliteType.Text);
        var inPm = insCmd.Parameters.Add("@pm", SqliteType.Integer);

        int inserted = 0, skipped = 0;
        foreach (var (date, amount, type, catId, memo, pmId) in rows)
        {
            ckD.Value = date;
            ckA.Value = amount;
            ckT.Value = type;
            ckM.Value = (object?)memo ?? DBNull.Value;
            var count = Convert.ToInt64(checkCmd.ExecuteScalar());

            if (count > 0) { skipped++; continue; }

            inD.Value  = date;
            inA.Value  = amount;
            inT.Value  = type;
            inC.Value  = catId;
            inM.Value  = (object?)memo ?? DBNull.Value;
            inPm.Value = (object?)pmId ?? DBNull.Value;
            insCmd.ExecuteNonQuery();
            inserted++;
        }

        tx.Commit();
        return (inserted, skipped);
    }

    // SQLiteトランザクションでまとめてINSERT（件数を返す）
    public int BulkInsertTransactions(
        List<(string date, int amount, string type, int categoryId, string? memo, int? paymentMethodId)> rows)
    {
        using var conn = CreateConnection();
        conn.Open();
        using var tx  = conn.BeginTransaction();
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "INSERT INTO transactions (date, amount, type, category_id, memo, payment_method_id) VALUES (@d,@a,@t,@c,@m,@pm)";
        var pD  = cmd.Parameters.Add("@d",  SqliteType.Text);
        var pA  = cmd.Parameters.Add("@a",  SqliteType.Integer);
        var pT  = cmd.Parameters.Add("@t",  SqliteType.Text);
        var pC  = cmd.Parameters.Add("@c",  SqliteType.Integer);
        var pM  = cmd.Parameters.Add("@m",  SqliteType.Text);
        var pPm = cmd.Parameters.Add("@pm", SqliteType.Integer);
        foreach (var (date, amount, type, catId, memo, pmId) in rows)
        {
            pD.Value  = date;
            pA.Value  = amount;
            pT.Value  = type;
            pC.Value  = catId;
            pM.Value  = (object?)memo ?? DBNull.Value;
            pPm.Value = (object?)pmId ?? DBNull.Value;
            cmd.ExecuteNonQuery();
        }
        tx.Commit();
        return rows.Count;
    }

    // ─── 設定 ─────────────────────────────────────────────────

    public string? GetSetting(string key)
    {
        using var conn = CreateConnection();
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT value FROM settings WHERE key = @k";
        cmd.Parameters.AddWithValue("@k", key);
        return cmd.ExecuteScalar()?.ToString();
    }

    public void SetSetting(string key, string value)
    {
        using var conn = CreateConnection();
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "INSERT INTO settings (key, value) VALUES (@k, @v) ON CONFLICT(key) DO UPDATE SET value = @v";
        cmd.Parameters.AddWithValue("@k", key);
        cmd.Parameters.AddWithValue("@v", value);
        cmd.ExecuteNonQuery();
    }

    // ─── 予算 ─────────────────────────────────────────────────

    public List<Budget> GetBudgets(int year, int month)
    {
        var list = new List<Budget>();
        using var conn = CreateConnection();
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id, year, month, category_id, amount FROM budgets WHERE year=@y AND month=@m";
        cmd.Parameters.AddWithValue("@y", year);
        cmd.Parameters.AddWithValue("@m", month);
        using var r = cmd.ExecuteReader();
        while (r.Read())
            list.Add(new Budget
            {
                Id         = r.GetInt32(0),
                Year       = r.GetInt32(1),
                Month      = r.GetInt32(2),
                CategoryId = r.IsDBNull(3) ? null : r.GetInt32(3),
                Amount     = r.GetInt32(4),
            });
        return list;
    }

    public void SetBudget(int year, int month, int? categoryId, int amount)
    {
        using var conn = CreateConnection();
        conn.Open();

        bool exists;
        using (var check = conn.CreateCommand())
        {
            if (categoryId == null)
            {
                check.CommandText = "SELECT COUNT(*) FROM budgets WHERE year=@y AND month=@m AND category_id IS NULL";
            }
            else
            {
                check.CommandText = "SELECT COUNT(*) FROM budgets WHERE year=@y AND month=@m AND category_id=@c";
                check.Parameters.AddWithValue("@c", categoryId.Value);
            }
            check.Parameters.AddWithValue("@y", year);
            check.Parameters.AddWithValue("@m", month);
            exists = (long)(check.ExecuteScalar() ?? 0L) > 0;
        }

        using var cmd = conn.CreateCommand();
        if (exists)
        {
            if (categoryId == null)
                cmd.CommandText = "UPDATE budgets SET amount=@a WHERE year=@y AND month=@m AND category_id IS NULL";
            else
            {
                cmd.CommandText = "UPDATE budgets SET amount=@a WHERE year=@y AND month=@m AND category_id=@c";
                cmd.Parameters.AddWithValue("@c", categoryId.Value);
            }
        }
        else
        {
            cmd.CommandText = "INSERT INTO budgets (year, month, category_id, amount) VALUES (@y, @m, @c, @a)";
            cmd.Parameters.AddWithValue("@c", (object?)categoryId ?? DBNull.Value);
        }
        cmd.Parameters.AddWithValue("@y", year);
        cmd.Parameters.AddWithValue("@m", month);
        cmd.Parameters.AddWithValue("@a", amount);
        cmd.ExecuteNonQuery();
    }
}
