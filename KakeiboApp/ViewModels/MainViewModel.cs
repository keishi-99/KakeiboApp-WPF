using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KakeiboApp.Services;
using System.Windows;

namespace KakeiboApp.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private readonly DatabaseService _db;

    [ObservableProperty] private ObservableObject? _currentViewModel;
    [ObservableProperty] private string _selectedMenu = "dashboard";
    [ObservableProperty] private bool _isDarkMode;

    public DashboardViewModel        Dashboard        { get; }
    public TransactionsViewModel     Transactions     { get; }
    public CategoriesViewModel       Categories       { get; }
    public RecurringViewModel        Recurring        { get; }
    public BudgetViewModel           Budget           { get; }
    public ReportViewModel           Report           { get; }
    public CategoryAnalysisViewModel CategoryAnalysis { get; }

    public MainViewModel()
    {
        _db              = DatabaseService.Instance;
        Dashboard        = new DashboardViewModel(_db);
        Transactions     = new TransactionsViewModel(_db);
        Categories       = new CategoriesViewModel(_db);
        Recurring        = new RecurringViewModel(_db);
        Budget           = new BudgetViewModel(_db);
        Report           = new ReportViewModel(_db);
        CategoryAnalysis = new CategoryAnalysisViewModel(_db);

        IsDarkMode = ThemeService.IsDarkMode;
        NavigateTo("dashboard");
    }

    [RelayCommand]
    private void ToggleTheme()
    {
        ThemeService.Toggle();
        IsDarkMode = ThemeService.IsDarkMode;
    }

    [RelayCommand]
    private void NavigateTo(string menu)
    {
        SelectedMenu = menu;
        CurrentViewModel = menu switch
        {
            "dashboard"        => Dashboard,
            "transactions"     => Transactions,
            "categories"       => Categories,
            "recurring"        => Recurring,
            "budget"           => Budget,
            "report"           => Report,
            "category-analysis"=> CategoryAnalysis,
            _                  => Dashboard,
        };
        CurrentViewModel?.GetType().GetMethod("Load")?.Invoke(CurrentViewModel, null);
    }
}
