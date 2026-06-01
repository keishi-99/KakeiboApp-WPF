using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace KakeiboApp.Views;

public partial class TransactionsView : UserControl
{
    public TransactionsView()
    {
        InitializeComponent();
    }

    // 「インポート」ボタン左クリックでドロップダウンメニューを表示
    private void OnImportMenuClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.ContextMenu is null) return;
        button.ContextMenu.DataContext      = DataContext;
        button.ContextMenu.PlacementTarget  = button;
        button.ContextMenu.Placement        = PlacementMode.Bottom;
        button.ContextMenu.IsOpen           = true;
    }
}
