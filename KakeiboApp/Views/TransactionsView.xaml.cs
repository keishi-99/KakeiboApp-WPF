using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;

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

    // Edy インポートダイアログを開いたとき、ダイアログが見える位置までスクロールする
    // （オーバーレイは一覧全体の高さに広がり、中央配置のダイアログが収支の多い月だと画面の下に出てしまうため）
    private void EdyDialogOverlay_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is not Grid overlay || e.NewValue is not true) return;

        // レイアウト確定後に実行する（表示直後は位置が未確定でスクロール量がずれるため）
        Dispatcher.BeginInvoke(() =>
        {
            if (overlay.Children.Count > 0 && overlay.Children[0] is FrameworkElement dialog)
            {
                dialog.BringIntoView();
            }
        }, DispatcherPriority.Loaded);
    }
}
