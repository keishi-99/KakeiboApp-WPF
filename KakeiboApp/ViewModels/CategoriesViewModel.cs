using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KakeiboApp.Models;
using KakeiboApp.Services;
using System.Collections.ObjectModel;
using System.Windows;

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

    // 支払い方法
    [ObservableProperty] private ObservableCollection<PaymentMethod> _paymentMethods = [];
    [ObservableProperty] private string _formPaymentMethodName = "";

    public CategoriesViewModel(DatabaseService db) => _db = db;

    public void Load()
    {
        _all = _db.GetCategories();
        ApplyFilter();
        PaymentMethods = new ObservableCollection<PaymentMethod>(_db.GetPaymentMethods());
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

    // 支払い方法の追加
    [RelayCommand]
    private void AddPaymentMethod()
    {
        if (string.IsNullOrWhiteSpace(FormPaymentMethodName)) return;
        var trimmedName = FormPaymentMethodName.Trim();
        // 「未設定」はシステム予約名（ダミー項目）のため登録を拒否する
        if (string.Equals(trimmedName, "未設定", StringComparison.OrdinalIgnoreCase))
        {
            MessageBox.Show(
                "「未設定」はシステム予約名のため登録できません。",
                "入力エラー",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }
        // 同名の支払い方法が既に存在する場合は重複登録を拒否する
        if (PaymentMethods.Any(p => string.Equals(p.Name, trimmedName, StringComparison.OrdinalIgnoreCase)))
        {
            MessageBox.Show(
                "既に同じ名前の支払い方法が登録されています。",
                "入力エラー",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }
        _db.CreatePaymentMethod(trimmedName);
        FormPaymentMethodName = "";
        PaymentMethods = new ObservableCollection<PaymentMethod>(_db.GetPaymentMethods());
    }

    // 支払い方法の削除
    [RelayCommand]
    private void DeletePaymentMethod(PaymentMethod pm)
    {
        if (pm == null) return;
        var result = MessageBox.Show(
            $"「{pm.Name}」を削除しますか？\n登録済みの取引データからは支払い方法の情報が失われます。",
            "支払い方法の削除",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);
        if (result != MessageBoxResult.Yes) return;
        _db.DeletePaymentMethod(pm.Id);
        PaymentMethods = new ObservableCollection<PaymentMethod>(_db.GetPaymentMethods());
    }
}
