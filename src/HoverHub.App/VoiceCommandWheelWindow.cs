using System.Globalization;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using HoverHub.Core;
namespace HoverHub.App;
internal sealed class VoiceCommandWheelWindow:Window
{
    internal readonly VoiceCommandWheel Model=new();
    private readonly WheelSurface surface;
    private Point start;
    private bool moved;
    internal VoiceCommandWheelWindow()
    {
        Width=Height=460;WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;AllowsTransparency=true;Background=Brushes.Transparent;
        ShowActivated=false;ShowInTaskbar=false;Topmost=true;Focusable=false;IsHitTestVisible=false;
        surface=new(Model);Content=surface;
        SourceInitialized+=(_,_)=>{var h=new WindowInteropHelper(this).Handle;Native.SetWindowLongPtrW(h,-20,(nint)(Native.GetWindowLongPtrW(h,-20).ToInt64()|Native.NoActivate|Native.ToolWindow|0x20));};
    }
    internal void OpenAt(int x,int y)
    {
        Model.Reset();start=new(x,y);moved=false;
        if(FileLog.TestDirectoryOverride!=null){Left=Top=-22000;Show();surface.InvalidateVisual();return;}
        Show();var hwnd=new WindowInteropHelper(this).Handle;
        if(Native.GetWindowRect(hwnd,out var r))
        {
            var area=System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(x,y)).WorkingArea;
            int left=Math.Clamp(x-r.Width/2,area.Left,Math.Max(area.Left,area.Right-r.Width));
            int top=Math.Clamp(y-r.Height/2,area.Top,Math.Max(area.Top,area.Bottom-r.Height));
            Native.SetWindowPos(hwnd,-1,left,top,0,0,0x0011);
        }
        surface.InvalidateVisual();
    }
    internal void SelectAt(int x,int y)
    {
        if(!IsVisible)return;
        moved|=double.Hypot(x-start.X,y-start.Y)>=VoiceCommandWheel.DeadZone;
        var hwnd=new WindowInteropHelper(this).Handle;
        if(moved&&Native.GetWindowRect(hwnd,out var r))Model.Move((x-r.Left)*Width/r.Width-Width/2,(y-r.Top)*Height/r.Height-Height/2);else Model.Move(0,0);
        surface.InvalidateVisual();
    }
    internal void Page(int delta){Model.NextPage(delta);moved=false;Native.GetCursorPos(out var p);start=new(p.X,p.Y);surface.InvalidateVisual();}
    internal void Refresh()=>surface.InvalidateVisual();
    private sealed class WheelSurface(VoiceCommandWheel model):FrameworkElement
    {
        protected override void OnRender(DrawingContext dc)
        {
            var center=new Point(230,230);var selected=model.Selected;
            for(int i=0;i<8;i++)
            {
                double a=(i*45-112)*Math.PI/180,b=(i*45-68)*Math.PI/180;
                Point P(double r,double angle)=>new(center.X+r*Math.Cos(angle),center.Y+r*Math.Sin(angle));
                var g=new StreamGeometry();using(var c=g.Open()){c.BeginFigure(P(78,a),true,true);c.LineTo(P(208,a),true,false);c.ArcTo(P(208,b),new Size(208,208),0,false,SweepDirection.Clockwise,true,false);c.LineTo(P(78,b),true,false);c.ArcTo(P(78,a),new Size(78,78),0,false,SweepDirection.Counterclockwise,true,false);}g.Freeze();
                dc.DrawGeometry(new SolidColorBrush(selected==i?Color.FromArgb(248,49,72,91):Color.FromArgb(242,33,36,41)),new Pen(new SolidColorBrush(Color.FromArgb(150,79,86,96)),.7),g);
                if(i>=model.PageItems.Length)continue;
                var item=model.PageItems[i];double angle=(i*45-90)*Math.PI/180;var p=P(145,angle);
                Text(item.Label,new Point(p.X-51,p.Y-8),selected==i?Brushes.White:Brushes.LightGray,12,102);
            }
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(248,29,32,37)),new Pen(new SolidColorBrush(Color.FromRgb(70,78,89)),1),center,72,72);
            Text(model.Selection?.Label??"中心取消",new Point(168,207),Brushes.White,12,124);
            Text($"滚轮翻页 {model.Page+1}/{model.PageCount}",new Point(168,232),Brushes.LightGray,10,124);
            Text("松开右键执行 · Esc 取消",new Point(115,440),Brushes.LightGray,10,230);
            void Text(string value,Point point,Brush color,double size,double width)
            {
                var text=new FormattedText(value,CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,new Typeface("Segoe UI Variable, Microsoft YaHei UI"),size,color,VisualTreeHelper.GetDpi(this).PixelsPerDip){MaxTextWidth=width,TextAlignment=TextAlignment.Center,Trimming=TextTrimming.CharacterEllipsis,MaxLineCount=1};dc.DrawText(text,point);
            }
        }
    }
}
