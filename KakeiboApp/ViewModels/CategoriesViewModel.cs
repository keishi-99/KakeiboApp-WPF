using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KakeiboApp.Models;
using KakeiboApp.Services;
using System.Collections.ObjectModel;

namespace KakeiboApp.ViewModels;

public partial class CategoriesViewModel : ObservableObject
{
    private readonly DatabaseService _db;

    private List<Category> _all = [];
    [ObservableProperty] private ObservableCollection<Category> _displayed = [];
    [ObservableProperty] private string _activeTab = "expense";

    // ダイアログ用
    [ObservableProperty] private bool    _showDialog;
    [ObservableProperty] private bool    _isEditing;
    [ObservableProperty] private int?    _editingId;
    [ObservableProperty] private string  _formName  = "";
    [ObservableProperty] private string  _formType  = "expense";
    [ObservableProperty] private string  _formColor = "#EF4444";

    public static readonly string[] PresetColors =
    [
        "#EF4444", "#DC2626", "#F97316", "#F59E0B",
        "#EAB308", "#22C55E", "#10B981", "#06B6D4",
        "#3B82F6", "#8B5CF6", "#EC4899", "#6B7280",
    ];

    public CategoriesViewModel(DatabaseService db) => _db = db;

    public void Load()
    {
        _all = _db.GetCategories();
        ApplyFilter();
    }

    partial void OnActiveTabChanged(string value) => ApplyFilter();

    private void ApplyFilter()
    {
        Displayed = new ObservableCollection<Category>(_all.Where(c => c.Type == ActiveTab));
    }

    [RelayCommand]
    private void SwitchTab(string tab) => ActiveTab = tab;

    [RelayCommand]
    private void SetFormType(string type) => FormType = type;

    [RelayCommand]
    private void OpenAdd()
    {
        EditingId  = null;
        IsEditing  = false;
        FormName   = "";
        FormType   = ActiveTab;
        FormColor  = "#EF4444";
        ShowDialog = true;
    }

    [RelayCommand]
    private void OpenEdit(Category c)
    {
        EditingId  = c.Id;
        IsEditing  = true;
        FormName   = c.Name;
        FormType   = c.Type;
        FormColor  = c.Color;
        ShowDialog = true;
    }

    [RelayCommand]
    private void SaveCategory()
    {
        if (string.IsNullOrWhiteSpace(FormName)) return;

        if (IsEditing && EditingId.HasValue)
            _db.UpdateCategory(EditingId.Value, FormName.Trim(), FormColor);
        else
            _db.CreateCategory(FormName.Trim(), FormType, FormColor);

        ShowDialog = false;
        Load();
    }

    [RelayCommand]
    private void CancelDialog() => ShowDialog = false;

    [RelayCommand]
    private void DeleteCategory(Category c)
    {
        if (c.IsDefault == 1) return;
        _db.DeleteCategory(c.Id);
        Load();
    }

    [RelayCommand(CanExecute = nameof(CanMoveUp))]
    private void MoveUp(Category c)
    {
        var idx = Displayed.IndexOf(c);
        if (idx <= 0) return;
        var prev = Displayed[idx - 1];
        _db.SwapCategorySortOrder(c.Id, c.SortOrder, prev.Id, prev.SortOrder);
        Load();
    }
    private bool CanMoveUp(Category c) => c is not null && Displayed.IndexOf(c) > 0;

    [RelayCommand(CanExecute = nameof(CanMoveDown))]
    private void MoveDown(Category c)
    {
        var idx = Displayed.IndexOf(c);
        if (idx < 0 || idx >= Displayed.Count - 1) return;
        var next = Displayed[idx + 1];
        _db.SwapCategorySortOrder(c.Id, c.SortOrder, next.Id, next.SortOrder);
        Load();
    }
    private bool CanMoveDown(Category c) => c is not null && Displayed.IndexOf(c) is var i && i >= 0 && i < Displayed.Count - 1;

    [RelayCommand]
    private void SelectColor(string color) => FormColor = color;
}
