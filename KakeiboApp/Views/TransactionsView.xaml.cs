using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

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

    // DataGrid 上のマウスホイールを親（外側の ScrollViewer）に転送する
    // （DataGrid 内部の ScrollViewer がホイールイベントを処理済みにして、画面全体がスクロールしなくなるのを防ぐため）
    private void TransactionsDataGrid_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (e.Handled || sender is not Control grid || grid.Parent is not UIElement parent) return;

        e.Handled = true;
        parent.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
        {
            RoutedEvent = UIElement.MouseWheelEvent,
            Source      = grid,
        });
    }
}
