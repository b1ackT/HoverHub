using System.Globalization;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using HoverHub.Core;

namespace HoverHub.App;

internal sealed class MinimapSurface : FrameworkElement
{
    internal ImageSource? MapImage { get; set; }
    internal WarThunderSnapshot? Snapshot { get; set; }
    internal bool Editing { get; set; }
    internal double Corners { get; set; } = 100;
    protected override void OnRender(DrawingContext dc)
    {
        double size = Math.Min(ActualWidth, ActualHeight);
        if (size <= 0) return;
        dc.PushTransform(new ScaleTransform(size / 300, size / 300));
        var mint = new SolidColorBrush(Color.FromRgb(113,215,190));
        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(240,9,20,28)),new Pen(Brushes.SlateGray,.6),new Rect(0,0,300,300),14*Corners/100,14*Corners/100);
        void Text(string value, double x, double y, double font, Brush color) => dc.DrawText(new FormattedText(value,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),font,color,VisualTreeHelper.GetDpi(this).PixelsPerDip),new Point(x,y));
        Text(Editing ? "MINIMAP · 拖动定位 / 右键完成" : "MINIMAP · N ↑ · 8111",10,7,11,mint);
        var map = new Rect(10,30,280,250);
        // Preserve the full map aspect; overlays use exactly the same destination rectangle.
        double aspect = MapImage is { Width: > 0, Height: > 0 } image ? image.Width/image.Height : 1;
        double w = Math.Min(map.Width,map.Height*aspect), h = Math.Min(map.Height,map.Width/aspect);
        map = new Rect(map.X+(map.Width-w)/2,map.Y+(map.Height-h)/2,w,h);
        dc.PushClip(new RectangleGeometry(map));
        if (MapImage != null) dc.DrawImage(MapImage,map);
        else
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(18,35,44)),null,map);
            var pen = new Pen(Brushes.DarkSlateGray,.6);
            for (int i=1;i<5;i++) { dc.DrawLine(pen,new(map.X+map.Width*i/5,map.Y),new(map.X+map.Width*i/5,map.Bottom)); dc.DrawLine(pen,new(map.X,map.Y+map.Height*i/5),new(map.Right,map.Y+map.Height*i/5)); }
        }
        var snapshot = Snapshot;
        if (snapshot?.MapValid == true)
        {
            foreach(var item in snapshot.Objects.Where(x => !x.Icon.Equals("Player",StringComparison.OrdinalIgnoreCase)))
            {
                var point = new Point(map.X+item.X*map.Width,map.Y+item.Y*map.Height);
                dc.DrawEllipse(Brushes.LightSlateGray,new Pen(Brushes.Black,.8),point,2.6,2.6);
            }
            if (snapshot.Player is { } player)
            {
                var point = new Point(map.X+player.X*map.Width,map.Y+player.Y*map.Height);
                dc.DrawEllipse(mint,new Pen(Brushes.Black,1),point,4,4);
                if (player.Dx is double dx && player.Dy is double dy && Math.Sqrt(dx*dx+dy*dy) > .001)
                { double n=Math.Sqrt(dx*dx+dy*dy); dc.DrawLine(new Pen(mint,2),point,new(point.X+dx/n*15,point.Y+dy/n*15)); }
            }
        }
        dc.Pop();
        Text(snapshot?.MapValid == true ? MapImage == null ? "底图暂不可用 · 地图对象" : "灰点：未分类地图对象" : "等待有效地图数据",10,283,9,mint);
        dc.Pop();
    }
}

internal sealed class MinimapWindow : Window
{
    internal MinimapSurface Surface { get; } = new();
    internal event Action? Moved;
    internal event Action? FinishEditing;
    internal MinimapWindow()
    {
        Title="HoverHub · 独立 Minimap"; WindowStyle=WindowStyle.None; ResizeMode=ResizeMode.NoResize;
        AllowsTransparency=true; Background=Brushes.Transparent; Topmost=true; ShowActivated=false; ShowInTaskbar=false; Focusable=false;
        Width=Height=300; Content=Surface; IsHitTestVisible=false;
        SourceInitialized += (_,_) => { nint hwnd=new WindowInteropHelper(this).Handle; Native.SetWindowLongPtrW(hwnd,-20,(nint)(Native.GetWindowLongPtrW(hwnd,-20).ToInt64() | Native.NoActivate | Native.ToolWindow | 0x20)); };
        MouseLeftButtonDown += (_,e) => { if (!Surface.Editing) return; e.Handled=true; DragMove(); Moved?.Invoke(); };
        MouseRightButtonDown += (_,e) => { if (!Surface.Editing) return; e.Handled=true; FinishEditing?.Invoke(); };
    }
    internal void Edit(bool editing)
    {
        Surface.Editing=editing; IsHitTestVisible=editing;
        nint hwnd=new WindowInteropHelper(this).Handle;
        if(hwnd!=0) { long style=Native.GetWindowLongPtrW(hwnd,-20).ToInt64(); Native.SetWindowLongPtrW(hwnd,-20,(nint)(editing ? style & ~0x20L : style | 0x20L)); }
        Surface.InvalidateVisual();
    }
}
