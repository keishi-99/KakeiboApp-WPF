using MaterialDesignThemes.Wpf;
using System.Windows;

namespace KakeiboApp.Services;

public static class ThemeService
{
    private static DatabaseService? _db;

    public static bool IsDarkMode { get; private set; }

    public static void Initialize(DatabaseService db)
    {
        _db = db;
        IsDarkMode = db.GetSetting("dark_mode") == "1";
        Apply(IsDarkMode);
    }

    public static void Toggle()
    {
        IsDarkMode = !IsDarkMode;
        _db?.SetSetting("dark_mode", IsDarkMode ? "1" : "0");
        Apply(IsDarkMode);
    }

    private static void Apply(bool isDark)
    {
        if (Application.Current == null) return;

        var paletteHelper = new PaletteHelper();
        var theme = paletteHelper.GetTheme();
        theme.SetBaseTheme(isDark ? BaseTheme.Dark : BaseTheme.Light);
        paletteHelper.SetTheme(theme);

        var dicts = Application.Current.Resources.MergedDictionaries;
        var old = dicts.FirstOrDefault(d =>
            d.Source?.OriginalString.EndsWith("LightTheme.xaml") == true ||
            d.Source?.OriginalString.EndsWith("DarkTheme.xaml")  == true);
        if (old != null) dicts.Remove(old);
        var themeName = isDark ? "Dark" : "Light";
        dicts.Add(new ResourceDictionary
        {
            Source = new Uri($"pack://application:,,,/KakeiboApp;component/Themes/{themeName}Theme.xaml")
        });
    }
}
