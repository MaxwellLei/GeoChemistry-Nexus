using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace GeoChemistryNexus.Views.Geochemistry
{
    /// <summary>
    /// 数据工作表栏上的“选择元素”按钮与弹窗；全部状态与命令在 <c>ClosureWorkbenchViewModel</c> / <c>ClosureElementList</c>。
    /// 弹窗使用 StaysOpen=True，由这里自己判断点击位置：点在弹窗之外、按 Esc 或窗口失去激活时才收起。
    /// 主量 / 微量表在窗口里是“隐藏”而非“折叠”（保留布局），所以在弹窗里切换类别时，弹窗原地不动、不重建。
    /// </summary>
    public partial class ClosureElementPicker : UserControl
    {
        private Window? _window;

        public ClosureElementPicker() => InitializeComponent();

        private void OnPopupOpened(object? sender, EventArgs e)
        {
            Detach();
            _window = Window.GetWindow(this);
            if (_window == null) return;
            _window.PreviewMouseDown += OnWindowMouseDown;
            _window.Deactivated += OnWindowLeft;
            _window.LocationChanged += OnWindowLeft;
            _window.SizeChanged += OnWindowSizeChanged;
        }

        private void OnPopupClosed(object? sender, EventArgs e) => Detach();

        private void Detach()
        {
            if (_window == null) return;
            _window.PreviewMouseDown -= OnWindowMouseDown;
            _window.Deactivated -= OnWindowLeft;
            _window.LocationChanged -= OnWindowLeft;
            _window.SizeChanged -= OnWindowSizeChanged;
            _window = null;
        }

        private void OnWindowMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.OriginalSource is DependencyObject source && IsInsidePopup(source)) return;
            ClosePopup();
        }

        private void OnWindowLeft(object? sender, EventArgs e) => ClosePopup();

        private void OnWindowSizeChanged(object sender, SizeChangedEventArgs e) => ClosePopup();

        private void OnPopupKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Escape) return;
            ClosePopup();
            e.Handled = true;
        }

        /// <summary>收起弹窗：弹窗的打开状态就是按钮的选中状态。</summary>
        private void ClosePopup() => PickerButton.IsChecked = false;

        private bool IsInsidePopup(DependencyObject element)
        {
            DependencyObject? current = element;
            while (current != null)
            {
                if (ReferenceEquals(current, PopupSurface)) return true;
                current = current is Visual or System.Windows.Media.Media3D.Visual3D
                    ? VisualTreeHelper.GetParent(current) ?? LogicalTreeHelper.GetParent(current)
                    : LogicalTreeHelper.GetParent(current);
            }
            return false;
        }
    }

    /// <summary>把容器宽度三等分（向下取整到整像素）；宽度未知时返回 NaN，让面板先按内容自然布局。</summary>
    public sealed class ThirdWidthConverter : IValueConverter
    {
        public object Convert(object value, System.Type targetType, object parameter, CultureInfo culture)
            => value is double width && width > 3 ? Math.Floor(width / 3) : double.NaN;

        public object ConvertBack(object value, System.Type targetType, object parameter, CultureInfo culture)
            => Binding.DoNothing;
    }
}
