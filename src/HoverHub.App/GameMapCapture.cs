using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using HoverHub.Core;

namespace HoverHub.App;

internal sealed record CapturedGameMap(byte[] Pixels,int Width,int Height,BitmapSource Image);
internal static class GameMapCapture
{
    internal static bool TryGame(out nint hwnd,out Native.Rect rectangle)
    {
        hwnd=0; rectangle=default;
        foreach(var process in Process.GetProcessesByName("aces"))
        {
            using(process)
            {
                try
                {
                    nint window=process.MainWindowHandle;
                    if(window==0 || !Native.IsWindowVisible(window) || Native.IsIconic(window) || !GetClientRect(window,out var client)) continue;
                    var origin=new PointI(); if(!ClientToScreen(window,ref origin)) continue;
                    if(client.Right<320 || client.Bottom<240) continue;
                    hwnd=window; rectangle=new() { Left=origin.X,Top=origin.Y,Right=origin.X+client.Right,Bottom=origin.Y+client.Bottom }; return true;
                }
                catch(Exception ex) when(ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            }
        }
        return false;
    }
    internal static Native.Rect Region(Native.Rect game,NormalizedArea area)=>new()
    { Left=game.Left+(int)(game.Width*area.X),Top=game.Top+(int)(game.Height*area.Y),Right=game.Left+(int)(game.Width*(area.X+area.Width)),Bottom=game.Top+(int)(game.Height*(area.Y+area.Height)) };
    internal static bool Foreground(nint game)=>Native.GetAncestor(Native.GetForegroundWindow(),2)==game;
    internal static CapturedGameMap Capture(Native.Rect rectangle)
    {
        if(rectangle.Width is <40 or >4096 || rectangle.Height is <40 or >4096) throw new ArgumentException("Capture region invalid.");
        using var original=new System.Drawing.Bitmap(rectangle.Width,rectangle.Height,System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using(var graphics=System.Drawing.Graphics.FromImage(original)) graphics.CopyFromScreen(rectangle.Left,rectangle.Top,0,0,new System.Drawing.Size(rectangle.Width,rectangle.Height),System.Drawing.CopyPixelOperation.SourceCopy);
        double scale=Math.Min(1,512d/Math.Max(rectangle.Width,rectangle.Height));
        int w=Math.Max(8,(int)(rectangle.Width*scale)),h=Math.Max(8,(int)(rectangle.Height*scale));
        using var resized=new System.Drawing.Bitmap(w,h,System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using(var graphics=System.Drawing.Graphics.FromImage(resized)) graphics.DrawImage(original,0,0,w,h);
        var data=resized.LockBits(new System.Drawing.Rectangle(0,0,w,h),System.Drawing.Imaging.ImageLockMode.ReadOnly,System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        byte[] pixels=new byte[w*h*4];
        try { for(int y=0;y<h;y++) Marshal.Copy(data.Scan0+y*data.Stride,pixels,y*w*4,w*4); }
        finally { resized.UnlockBits(data); }
        var image=BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,pixels,w*4);image.Freeze(); return new(pixels,w,h,image);
    }
    [StructLayout(LayoutKind.Sequential)] private struct PointI { internal int X,Y; }
    [DllImport("user32.dll")] private static extern bool GetClientRect(nint hwnd,out Native.Rect rectangle);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(nint hwnd,ref PointI point);
}

// Explicit calibration only: no screenshot is taken here; user drags over the visible map.
internal sealed class GameMapRegionPicker : Window
{
    internal GameMapRegionPicker(Native.Rect game,Action<NormalizedArea> selected,string instruction="拖动框选右下角小地图 · 右键取消（只采集选中区域）")
    {
        WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;AllowsTransparency=true;Background=new SolidColorBrush(Color.FromArgb(2,0,0,0));
        ShowActivated=false;ShowInTaskbar=false;Topmost=true;Focusable=false;Cursor=System.Windows.Input.Cursors.Cross;
        Width=game.Width;Height=game.Height;
        var canvas=new System.Windows.Controls.Canvas(); Content=canvas;
        var hint=new System.Windows.Controls.TextBlock { Text=instruction,Background=Brushes.Black,Foreground=Brushes.White,FontSize=16,Padding=new Thickness(12) };
        System.Windows.Controls.Canvas.SetTop(hint,24);System.Windows.Controls.Canvas.SetLeft(hint,24);canvas.Children.Add(hint);
        var box=new System.Windows.Shapes.Rectangle { Stroke=Brushes.OrangeRed,StrokeThickness=2,Fill=new SolidColorBrush(Color.FromArgb(25,255,70,40)) };canvas.Children.Add(box);
        Point start=default;bool dragging=false;
        MouseLeftButtonDown+=(_,e)=> { start=e.GetPosition(canvas);dragging=true;CaptureMouse();e.Handled=true; };
        MouseMove+=(_,e)=> { if(!dragging)return;var p=e.GetPosition(canvas);System.Windows.Controls.Canvas.SetLeft(box,Math.Min(start.X,p.X));System.Windows.Controls.Canvas.SetTop(box,Math.Min(start.Y,p.Y));box.Width=Math.Abs(p.X-start.X);box.Height=Math.Abs(p.Y-start.Y); };
        MouseLeftButtonUp+=(_,e)=>
        {
            if(!dragging)return;dragging=false;ReleaseMouseCapture();var p=e.GetPosition(canvas);
            var area=new NormalizedArea(Math.Min(start.X,p.X)/ActualWidth,Math.Min(start.Y,p.Y)/ActualHeight,Math.Abs(start.X-p.X)/ActualWidth,Math.Abs(start.Y-p.Y)/ActualHeight);
            if(area.Valid && area.Width*game.Width>=80 && area.Height*game.Height>=80) { Close();selected(area); }
            else hint.Text="区域过大或过小，请只框选小地图（至少80×80，最多画面30%）；右键取消。";
            e.Handled=true;
        };
        MouseRightButtonDown+=(_,e)=> { e.Handled=true;Close(); };
        Closed+=(_,_)=> { dragging=false;if(IsMouseCaptured)ReleaseMouseCapture(); };
        SourceInitialized+=(_,_)=>
        {
            nint handle=new WindowInteropHelper(this).Handle;
            Native.SetWindowLongPtrW(handle,-20,(nint)(Native.GetWindowLongPtrW(handle,-20).ToInt64()|Native.NoActivate|Native.ToolWindow));
            HwndSource.FromHwnd(handle).AddHook((nint h,int msg,nint w,nint l,ref bool handled)=> { if(msg==0x21) { handled=true;return 3; } return 0; });
            Native.SetWindowPos(handle,0,game.Left,game.Top,game.Width,game.Height,0x14);
        };
    }
}
