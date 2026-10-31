using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using HoverHub.Core;

namespace HoverHub.App;

internal sealed class InformationOverlayWindow : Window
{
    private readonly StackPanel stack = new();
    private readonly Action<string> dismiss;
    private string key = "";
    internal InformationOverlayWindow(Action<string> dismiss)
    {
        this.dismiss = dismiss; Title = "HoverHub · 重要信息"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true; Background = Brushes.Transparent; ShowActivated = false; ShowInTaskbar = false; Topmost = true; Focusable = false;
        SizeToContent = SizeToContent.Height; Width = 240; Content = stack;
        FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI");
        SourceInitialized += (_, _) =>
        {
            nint hwnd = new WindowInteropHelper(this).Handle;
            Native.SetWindowLongPtrW(hwnd, -20, (nint)(Native.GetWindowLongPtrW(hwnd, -20).ToInt64() | Native.NoActivate | Native.ToolWindow));
            HwndSource.FromHwnd(hwnd).AddHook((nint h, int m, nint w, nint l, ref bool handled) => { if (m == 0x21) { handled = true; return 3; } return 0; });
        };
    }
    internal void Present(MainWindow owner, InformationEntry[] entries, double opacity, double corners)
    {
        if (entries.Length == 0 || !owner.IsVisible) { Hide(); key = ""; return; }
        Opacity = opacity / 100;
        string next = string.Join('|', entries.Select(x => x.Id + ":" + x.Count)) + ":" + corners;
        if (key != next)
        {
            key = next; stack.Children.Clear();
            double Measure(string text) => new FormattedText(text, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(FontFamily, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 12, Brushes.White, VisualTreeHelper.GetDpi(owner).PixelsPerDip).Width;
            Width = Math.Clamp(entries.Max(x => Math.Max(Measure(x.Title), Measure(x.Body))) + 66, 190, 360);
            foreach (var entry in entries)
            {
                var row = new DockPanel();
                var close = new Button { Content = "×", Width = 22, Height = 22, Padding = new Thickness(0), Margin = new Thickness(5, 0, 0, 0), ToolTip = "关闭这条提示" };
                close.Click += (_, _) => dismiss(entry.Id); DockPanel.SetDock(close, Dock.Right); row.Children.Add(close);
                var dot = new System.Windows.Shapes.Ellipse { Fill = new SolidColorBrush(Color.FromRgb(113, 215, 190)), Width = 7, Height = 7, Margin = new Thickness(0, 6, 9, 0), VerticalAlignment = VerticalAlignment.Top };
                DockPanel.SetDock(dot, Dock.Left); row.Children.Add(dot);
                var text = new StackPanel();
                text.Children.Add(new TextBlock { Text = entry.Title + (entry.Count > 1 ? $" ×{entry.Count}" : ""), FontSize = 12, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = new SolidColorBrush(Color.FromRgb(238, 244, 243)) });
                if (entry.Body.Length > 0) text.Children.Add(new TextBlock { Text = entry.Body, FontSize = 11, TextWrapping = TextWrapping.Wrap, MaxHeight = 42, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = new SolidColorBrush(Color.FromRgb(174, 191, 197)), Margin = new Thickness(0, 3, 0, 0) });
                row.Children.Add(text);
                stack.Children.Add(new Border { Background = new SolidColorBrush(Color.FromRgb(9, 21, 29)), BorderBrush = new SolidColorBrush(Color.FromArgb(190, 94, 123, 134)), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(24 * corners / 100), Padding = new Thickness(12, 8, 8, 8), Margin = new Thickness(1, 0, 1, 6), Child = row, ToolTip = entry.Source + "\n" + entry.Title + "\n" + entry.Body });
            }
        }
        if (!IsVisible) Show(); UpdateLayout();
        var dpi = VisualTreeHelper.GetDpi(owner); var native = Native.WorkArea(new WindowInteropHelper(owner).Handle);
        var work = new Rect(native.Left / dpi.DpiScaleX, native.Top / dpi.DpiScaleY, native.Width / dpi.DpiScaleX, native.Height / dpi.DpiScaleY);
        Left = Math.Clamp(owner.Left + (owner.ActualWidth - Width) / 2, work.Left, Math.Max(work.Left, work.Right - Width));
        double top = owner.Top - ActualHeight - 8;
        if (top < work.Top)
        {
            top = owner.Top + owner.ActualHeight + 8;
            if (top + ActualHeight > work.Bottom)
            {
                if (owner.Left + owner.ActualWidth + Width + 8 <= work.Right) Left = owner.Left + owner.ActualWidth + 8;
                else if (owner.Left - Width - 8 >= work.Left) Left = owner.Left - Width - 8;
                top = owner.Top;
            }
        }
        Top = Math.Clamp(top, work.Top, Math.Max(work.Top, work.Bottom - ActualHeight));
    }
}
