using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KakeiboApp.Models;
using KakeiboApp.Services;
using System.Collections.ObjectModel;

namespace KakeiboApp.ViewModels;

public partial class TransactionsViewModel : ObservableObject
{
    private readonly DatabaseService _db;

    [ObservableProperty] private int _year  = DateTime.Now.Year;
    [ObservableProperty] private int _month = DateTime.Now.Month;

    [ObservableProperty] private ObservableCollection<Transaction> _transactions = [];
    [ObservableProperty] private ObservableCollection<Category>    _filteredCategories = [];
    private List<Category> _allCategories = [];

    [ObservableProperty] private int _totalIncome;
    [ObservableProperty] private int _totalExpense;
    [ObservableProperty] private int _balance;

    // ダイアログ用
    [ObservableProperty] private bool      _showDialog;
    [ObservableProperty] private bool      _isEditing;
    [ObservableProperty] private int?      _editingId;
    [ObservableProperty] private DateTime? _formDate     = DateTime.Now;
    [ObservableProperty] private string    _formAmount   = "";
    [ObservableProperty] private string    _formType     = "expense";
    [ObservableProperty] private Category? _formCategory;
    [ObservableProperty] private string    _formMemo     = "";

    public TransactionsViewModel(DatabaseService db) => _db = db;

    public void Load()
    {
        _allCategories = _db.GetCategories();
        Transactions   = new ObservableCollection<Transaction>(_db.GetTransactions(Year, Month));
        UpdateSummary();
        UpdateFilteredCategories();
    }

    private void UpdateSummary()
    {
        TotalIncome  = Transactions.Where(t => t.Type == "income").Sum(t => t.Amount);
        TotalExpense = Transactions.Where(t => t.Type == "expense").Sum(t => t.Amount);
        Balance      = TotalIncome - TotalExpense;
    }

    partial void OnFormTypeChanged(string value) => UpdateFilteredCategories();
    partial void OnYearChanged(int value)  => Load();
    partial void OnMonthChanged(int value) => Load();

    private void UpdateFilteredCategories()
    {
        FilteredCategories = new ObservableCollection<Category>(
            _allCategories.Where(c => c.Type == FormType));
        FormCategory = FilteredCategories.FirstOrDefault();
    }

    [RelayCommand]
    private void PrevMonth()
    {
        if (Month == 1) { Year--; Month = 12; }
        else Month--;
    }

    [RelayCommand]
    private void NextMonth()
    {
        if (Month == 12) { Year++; Month = 1; }
        else Month++;
    }

    [RelayCommand]
    private void OpenAdd()
    {
        EditingId  = null;
        IsEditing  = false;
        FormDate   = new DateTime(Year, Month, 1);
        FormAmount = "";
        FormType   = "expense";
        FormMemo   = "";
        UpdateFilteredCategories();
        ShowDialog = true;
    }

    [RelayCommand]
    private void OpenEdit(Transaction t)
    {
        EditingId    = t.Id;
        IsEditing    = true;
        FormDate     = DateTime.TryParseExact(t.Date, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var dt) ? dt : DateTime.Now;
        FormAmount   = t.Amount.ToString();
        FormType     = t.Type;
        FormMemo     = t.Memo ?? "";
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
        if (IsEditing && EditingId.HasValue)
            _db.UpdateTransaction(EditingId.Value, dateStr, amount, FormType, FormCategory.Id, memo);
        else
            _db.CreateTransaction(dateStr, amount, FormType, FormCategory.Id, memo);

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
            string.IsNullOrWhiteSpace(FormMemo) ? null : FormMemo.Trim()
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
}
