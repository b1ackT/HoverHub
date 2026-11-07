using System.Globalization;
using System.Windows.Input;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using HoverHub.Core;

namespace HoverHub.App;

internal sealed class RadarSurface : FrameworkElement
{
    internal bool ShowVisual { get; set; }
    internal VisualGhostPresentation? Visual { get; set; }
    internal bool PositionEditing { get; set; }
    internal long DrawCount { get; private set; }
    internal RadarMotion Motion { get; } = new();
    internal double MapRadius { get; set; } = .5;
    internal bool TestDriveTargets { get; set; }
    internal bool LiveMode { get; set; }
    internal WarThunderSnapshot? Live { get; set; }
    internal GhostRadar Model { get; set; } = new();
    internal RadarOptions Options { get; set; } = new();
    internal DateTimeOffset Now { get; set; }
    internal bool Animate { get; set; } = true;
    internal double Corners { get; set; } = 100;
    protected override void OnRender(DrawingContext dc)
    {
        DrawCount++;
        // Keep typography, strokes and points proportional when users enlarge the window.
        double scale = Math.Min(ActualWidth, ActualHeight) / 220;
        if (scale <= 0) return;
        dc.PushTransform(new ScaleTransform(scale, scale));
        try
        {
            DrawRadar(dc);
            if(ShowVisual)
            {
                dc.PushTransform(new TranslateTransform(220,0));
                try { DrawVisualMap(dc); } finally { dc.Pop(); }
            }
        }
        finally { dc.Pop(); }
    }
    private void DrawRadar(DrawingContext dc)
    {
        double size = 220, cx = size / 2, cy = size / 2, radius = size * .36;
        Brush Brush(byte r, byte g, byte b, double opacity = 1) => new SolidColorBrush(Color.FromArgb((byte)(255 * opacity), r, g, b));
        var mint = Brush(113, 215, 190); var grid = new Pen(Brush(75, 130, 125, .35), .6);
        dc.DrawRoundedRectangle(Brush(9, 20, 28, .92), new Pen(Brush(94, 123, 134, .6), .7), new Rect(0, 0, size, size), 16 * Corners / 100, 16 * Corners / 100);
        void Text(string value, double x, double y, double font, Brush brush)
        { dc.DrawText(new FormattedText(value, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), font, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip), new Point(x, y)); }
        if (PositionEditing)
        { Text("拖动定位 · 右键完成", 12, size / 2 - 8, 12, mint); return; }
        if ((LiveMode || ShowVisual) && !TestDriveTargets) { DrawLive(dc, size, mint, grid, Text); return; }
        Text(LiveMode ? "WAR THUNDER · TEST DRIVE" : "GHOST RADAR · SIMULATED", 12, 9, 9, mint);
        foreach (double factor in new[] { 1d / 3, 2d / 3, 1d }) dc.DrawEllipse(null, grid, new Point(cx, cy), radius * factor, radius * factor);
        dc.DrawLine(grid, new Point(cx - radius, cy), new Point(cx + radius, cy)); dc.DrawLine(grid, new Point(cx, cy - radius), new Point(cx, cy + radius));
        Text($"N · {MapRadius:P0}", cx - 17, cy - radius - 14, 8, mint);
        dc.DrawEllipse(mint, null, new Point(cx, cy), 2.5, 2.5);
        foreach (var contact in Model.Contacts)
        {
            var point = LiveMode && Model.Connected && contact.Lost == null ? Motion.Position(contact.Key,Now,new(contact.X,contact.Y)) : new RadarPoint(contact.X,contact.Y);
            double nx = point.X/(MapRadius*2), ny = point.Y/(MapRadius*2);
            if (LiveMode && Live?.Player is { } player)
            {
                var center = Model.Connected ? Motion.Position("$player",Now,new(player.X*2-1,player.Y*2-1)) : Motion.Latest("$player",new(player.X*2-1,player.Y*2-1));
                nx = (point.X-center.X)/(MapRadius*2); ny = (point.Y-center.Y)/(MapRadius*2);
            }
            double x = cx + nx * radius, y = cy + ny * radius;
            if (Math.Sqrt(nx * nx + ny * ny) > 1) continue;
            double alpha = contact.Lost == null ? 1 : Math.Clamp(1 - (Now - contact.Lost.Value).TotalSeconds / Math.Max(.01, Options.GhostSeconds), 0, 1);
            if (!Model.Connected) alpha *= .25;
            var brush = contact.Lost == null ? Brush(220, 132, 123, alpha) : Brush(129, 151, 151, alpha * .6);
            var pen = new Pen(brush, 1) { DashStyle = contact.Lost == null ? DashStyles.Solid : DashStyles.Dash };
            dc.DrawEllipse(contact.Lost == null ? brush : null, pen, new Point(x, y), 3.5, 3.5);
            double since = (Now - contact.FirstSeen).TotalMilliseconds;
            if (Animate && since is >= 0 and < 400 && contact.Lost == null)
                dc.DrawEllipse(null, new Pen(Brush(220, 132, 123, .5 * (1 - since / 400)), .8), new Point(x, y), 4 + 16 * (1 - since / 400), 4 + 16 * (1 - since / 400));
            if (contact.Near && contact.Lost == null) dc.DrawEllipse(null, new Pen(Brush(212, 172, 99, .7), .8) { DashStyle = DashStyles.Dash }, new Point(x, y), 8, 8);
        }
        Text(LiveMode && !Model.Connected ? "SOURCE PAUSED · FROZEN" : LiveMode ? $"REL · KILL {Model.Kills.Count} · STREAK {(Model.StreakConfirmed ? "" : "?")}{Model.Streak}" : Model.Connected ? $"RELATIVE · KILL {Model.Kills.Count} · STREAK {(Model.StreakConfirmed ? "" : "?")}{Model.Streak}" : "SOURCE PAUSED · FROZEN", 12, size - 22, 9, mint);
    }
    private void DrawVisualMap(DrawingContext dc)
    {
        var mint=new SolidColorBrush(Color.FromRgb(113,215,190));
        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(240,9,20,28)),new Pen(Brushes.SlateGray,.6),new Rect(0,0,220,220),16*Corners/100,16*Corners/100);
        void Text(string value,double y,double font)=>dc.DrawText(new FormattedText(value,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),font,mint,VisualTreeHelper.GetDpi(this).PixelsPerDip),new Point(9,y));
        Text("SCREEN MAP · LOCAL PIXELS",7,9);
        var frame=Visual; Rect imageRect=new(10,27,200,174);
        if(frame?.Image is { } source)
        {
            double scale=Math.Min(200/source.Width,174/source.Height);
            imageRect=new(110-source.Width*scale/2,114-source.Height*scale/2,source.Width*scale,source.Height*scale);
            dc.PushOpacity(frame.Live?1:.35);dc.DrawImage(source,imageRect);dc.Pop();
            dc.PushClip(new RectangleGeometry(imageRect));
            foreach(var contact in frame.Contacts)
            {
                double opacity=contact.Lost is { } lost ? .6*Math.Clamp(1-(frame.Time-lost).TotalSeconds/Math.Max(.01,frame.GhostSeconds),0,1) : 1;
                if(!frame.Live)opacity*=.3;
                Brush color=contact.Lost==null ? Brushes.OrangeRed : Brushes.LightSlateGray;
                var pen=new Pen(color,1.2) { DashStyle=contact.Lost==null?DashStyles.Solid:DashStyles.Dash };
                dc.PushOpacity(opacity);dc.DrawEllipse(null,pen,new Point(imageRect.X+contact.X*imageRect.Width,imageRect.Y+contact.Y*imageRect.Height),5,5);dc.Pop();
            }
            dc.Pop();
        }
        else Text("框选游戏小地图后开始采集",95,10);
        Text(frame?.Live==true ? "红色候选 · 灰色最后观测（非实时）" : "采集暂停／等待游戏前台",204,8);
    }
    private void DrawLive(DrawingContext dc, double size, Brush mint, Pen grid, Action<string,double,double,double,Brush> text)
    {
        bool air = Live?.Vehicle is { Valid: true, Army: "air" };
        text(air ? "AIR · MAP OBJECTS · 8111" : "WAR THUNDER · LIVE 8111",12,9,9,mint);
        var snapshot = Live; double cx = size / 2, cy = 100, radius = 72;
        var markers=WarThunderMapMarkers.Read(snapshot);
        foreach (double f in new[] { .5, 1d }) dc.DrawEllipse(null,grid,new Point(cx,cy),radius*f,radius*f);
        dc.DrawLine(grid,new Point(cx-radius,cy),new Point(cx+radius,cy)); dc.DrawLine(grid,new Point(cx,cy-radius),new Point(cx,cy+radius));
        bool positioned = snapshot?.OwnPositionAvailable == true;
        if (positioned)
        {
            foreach (var marker in markers)
            {
                var projected=WarThunderMapMarkers.Project(marker.Object,snapshot?.Player,MapRadius);
                if(projected is not { } p) continue;
                WarThunderMarkerDrawing.Draw(dc,marker,new Point(cx+p.X*radius,cy+p.Y*radius),4);
            }
        }
        Brush own = positioned ? mint : Brushes.SlateGray; dc.DrawEllipse(own,null,new Point(cx,cy),3,3);
        if (snapshot?.Player is { Dx: double dx, Dy: double dy } && double.IsFinite(dx) && double.IsFinite(dy) && Math.Sqrt(dx*dx+dy*dy) > .001)
        { double length = Math.Sqrt(dx*dx+dy*dy); dc.DrawLine(new Pen(own,1.4),new Point(cx,cy),new Point(cx + dx/length*18,cy+dy/length*18)); }
        text(positioned ? $"N ↑ · RANGE {MapRadius:P0}" : "WAITING FOR POSITION",12,22,8,mint);
        if (air)
        {
            var f = WarThunderFlight.Read(snapshot);
            string V(double? n) => n?.ToString("0.#",CultureInfo.InvariantCulture) ?? "—";
            text($"IAS {V(f.Ias)} km/h · H {V(f.Altitude)} m",12,181,9,mint);
            text($"M {f.Mach?.ToString("0.00",CultureInfo.InvariantCulture) ?? "—"} · {V(f.Load)} G · VS {V(f.Climb)}",12,195,9,mint);
            text($"BLUE ▲ {markers.Count(x=>x.Side==WarThunderMarkerSide.Blue)} · RED ● {markers.Count(x=>x.Side==WarThunderMarkerSide.Red)} · OTHER {markers.Count(x=>x.Side==WarThunderMarkerSide.Unknown)}",12,209,8,mint);
            return;
        }
        var vehicle = snapshot?.Vehicle;
        string F(double? value) => value is double n ? n.ToString("0",CultureInfo.InvariantCulture) : "—";
        text($"RPM {F(vehicle?.Rpm)} · READY {F(vehicle?.ReadyAmmo)}",12,181,9,mint);
        text($"CREW {F(vehicle?.Crew)}/{F(vehicle?.TotalCrew)}",12,195,9,mint);
        text(snapshot?.Connected == true ? $"BLUE ▲ {markers.Count(x=>x.Side==WarThunderMarkerSide.Blue)} · RED ● {markers.Count(x=>x.Side==WarThunderMarkerSide.Red)} · OTHER {markers.Count(x=>x.Side==WarThunderMarkerSide.Unknown)}" : "DISCONNECTED · NO LIVE DATA",12,209,8,mint);
    }

}
internal sealed class RadarWindow : Window
{
    internal RadarSurface Surface { get; } = new();
    internal event Action? PositionMoved;
    internal event Action? PositionEditFinished;
    internal void SetPositionEditing(bool editing)
    {
        Surface.PositionEditing = editing; IsHitTestVisible = editing; Cursor = editing ? Cursors.SizeAll : null;
        nint hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != 0)
        {
            long style = Native.GetWindowLongPtrW(hwnd, -20).ToInt64();
            Native.SetWindowLongPtrW(hwnd, -20, (nint)(editing ? style & ~0x20L : style | 0x20L));
        }
        Surface.InvalidateVisual();
    }
    internal RadarWindow()
    {
        Title = "HoverHub · 战雷雷达（模拟）"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true; ShowActivated = false; ShowInTaskbar = false; Focusable = false;
        IsHitTestVisible = false; Width = Height = 220; Content = Surface;
        MouseLeftButtonDown += (_, e) =>
        {
            if (!Surface.PositionEditing) return;
            e.Handled = true; DragMove(); PositionMoved?.Invoke();
        };
        MouseRightButtonDown += (_, e) => { if (Surface.PositionEditing) { e.Handled = true; PositionEditFinished?.Invoke(); } };
        SourceInitialized += (_, _) =>
        {
            nint hwnd = new WindowInteropHelper(this).Handle;
            Native.SetWindowLongPtrW(hwnd, -20, (nint)(Native.GetWindowLongPtrW(hwnd, -20).ToInt64() | Native.NoActivate | Native.ToolWindow | 0x20));
            HwndSource.FromHwnd(hwnd).AddHook((nint h, int message, nint w, nint l, ref bool handled) =>
            {
                if (message == 0x21) { handled = true; return 3; } // MA_NOACTIVATE
                if (message == 0x84 && !Surface.PositionEditing) { handled = true; return -1; } // HTTRANSPARENT
                return 0;
            });
        };
    }
}
