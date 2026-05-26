using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KakeiboApp.Models;
using KakeiboApp.Services;
using System.Collections.ObjectModel;

namespace KakeiboApp.ViewModels;

public partial class RecurringViewModel : ObservableObject
{
    private readonly DatabaseService _db;

    [ObservableProperty] private ObservableCollection<RecurringTransaction> _recurring = [];
    [ObservableProperty] private ObservableCollection<Category> _filteredCategories = [];
    private List<Category> _allCategories = [];

    // ダイアログ用
    [ObservableProperty] private bool   _showDialog;
    [ObservableProperty] private bool   _isEditing;
    [ObservableProperty] private int?   _editingId;
    [ObservableProperty] private string _formName       = "";
    [ObservableProperty] private string _formAmount     = "";
    [ObservableProperty] private string _formType       = "expense";
    [ObservableProperty] private Category? _formCategory;
    [ObservableProperty] private int    _formDayOfMonth = 1;
    [ObservableProperty] private string _formMemo       = "";
    [ObservableProperty] private bool   _formIsActive   = true;

    public int[] DayOptions { get; } = Enumerable.Range(1, 28).ToArray();

    public RecurringViewModel(DatabaseService db) => _db = db;

    public void Load()
    {
        _allCategories = _db.GetCategories();
        Recurring      = new ObservableCollection<RecurringTransaction>(_db.GetRecurringTransactions());
        UpdateFilteredCategories();
    }

    partial void OnFormTypeChanged(string value) => UpdateFilteredCategories();

    private void UpdateFilteredCategories()
    {
        FilteredCategories = new ObservableCollection<Category>(
            _allCategories.Where(c => c.Type == FormType));
        if (FormCategory == null || FormCategory.Type != FormType)
            FormCategory = FilteredCategories.FirstOrDefault();
    }

    [RelayCommand]
    private void SetType(string type)
    {
        FormType = type;
        UpdateFilteredCategories();
    }

    [RelayCommand]
    private void OpenAdd()
    {
        EditingId      = null;
        IsEditing      = false;
        FormName       = "";
        FormAmount     = "";
        FormType       = "expense";
        FormDayOfMonth = 1;
        FormMemo       = "";
        FormIsActive   = true;
        UpdateFilteredCategories();
        ShowDialog     = true;
    }

    [RelayCommand]
    private void OpenEdit(RecurringTransaction r)
    {
        EditingId      = r.Id;
        IsEditing      = true;
        FormName       = r.Name;
        FormAmount     = r.Amount.ToString();
        FormType       = r.Type;
        FormDayOfMonth = r.DayOfMonth;
        FormMemo       = r.Memo ?? "";
        FormIsActive   = r.IsActive == 1;
        UpdateFilteredCategories();
        FormCategory   = FilteredCategories.FirstOrDefault(c => c.Id == r.CategoryId);
        ShowDialog     = true;
    }

    [RelayCommand]
    private void SaveRecurring()
    {
        if (!int.TryParse(FormAmount, out var amount) || amount <= 0) return;
        if (FormCategory == null) return;

        var data = new RecurringTransaction
        {
            Name        = FormName.Trim(),
            Amount      = amount,
            Type        = FormType,
            CategoryId  = FormCategory.Id,
            DayOfMonth  = FormDayOfMonth,
            IsActive    = FormIsActive ? 1 : 0,
            Memo        = FormMemo.Trim() == "" ? null : FormMemo.Trim(),
        };

        if (IsEditing && EditingId.HasValue)
            _db.UpdateRecurring(EditingId.Value, data);
        else
            _db.CreateRecurring(data);

        ShowDialog = false;
        Load();
    }

    [RelayCommand]
    private void CancelDialog() => ShowDialog = false;

    [RelayCommand]
    private void ToggleActive(RecurringTransaction r)
    {
        var updated = new RecurringTransaction
        {
            Name       = r.Name,
            Amount     = r.Amount,
            Type       = r.Type,
            CategoryId = r.CategoryId,
            DayOfMonth = r.DayOfMonth,
            IsActive   = r.IsActive == 1 ? 0 : 1,
            Memo       = r.Memo,
        };
        _db.UpdateRecurring(r.Id, updated);
        Load();
    }

    [RelayCommand]
    private void DeleteRecurring(RecurringTransaction r)
    {
        _db.DeleteRecurring(r.Id);
        Load();
    }
}
