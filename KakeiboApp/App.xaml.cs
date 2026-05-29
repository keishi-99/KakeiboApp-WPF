using KakeiboApp.Services;
using System.Windows;

namespace KakeiboApp;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ThemeService.Initialize(DatabaseService.Instance);
    }
}

