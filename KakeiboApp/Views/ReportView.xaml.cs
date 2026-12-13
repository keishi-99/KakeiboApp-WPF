using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace KakeiboApp.Views;

public partial class ReportView : UserControl
{
    public ReportView()
    {
        InitializeComponent();
    }

    // DataGrid 上のマウスホイールを親（外側の ScrollViewer）に転送する
    // （DataGrid 内部の ScrollViewer がホイールイベントを処理済みにして、画面全体がスクロールしなくなるのを防ぐため）
    private void MonthlyDataGrid_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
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
