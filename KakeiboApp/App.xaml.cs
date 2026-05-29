using KakeiboApp.Services;
using System.Text;
using System.Windows;

namespace KakeiboApp;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        ThemeService.Initialize(DatabaseService.Instance);
    }
}

