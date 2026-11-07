using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using HoverHub.Core;

namespace HoverHub.App;

public partial class MainWindow
{
    private bool widgetResizeEditing;
    private Size widgetResizeBaseSize;
    private string? widgetResizingId;
    private double widgetDragWidth,widgetDragScale,widgetDragX,widgetDragY;
    private readonly Dictionary<string,Grid> widgetTiles=[];
    private void SetWidgetResizeEditing(bool enabled)
    {
        if(enabled==widgetResizeEditing) return;
        if(enabled && (editingLayout || preferences.Module=="warthunder"))
        { StatusText.Text="请先结束窗口布局编辑，并切换到普通数据胶囊，再调整模块。"; return; }
        if(enabled)
        {
            SetMiniHud(false); SetView("capsule"); widgetResizeBaseSize=hudRestSize;
            capsuleHoverTimer.Stop(); capsuleLeaveTimer.Stop();
        }
        widgetResizeEditing=enabled;
        WidgetResizeToolbar.Visibility=enabled ? Visibility.Visible : Visibility.Collapsed;
        widgetResizingId=null; widgetLayoutKey="";
        if(!enabled) preferences.Save();
        UpdateSummary(); ResizeAppearance(true); UpdateWidgetEditor();
    }
    private void BeginWidgetResizeClick(object sender,RoutedEventArgs e)=>SetWidgetResizeEditing(true);
    private void FinishWidgetResizeClick(object sender,RoutedEventArgs e)=>SetWidgetResizeEditing(false);
    private void ResetWidgetSizesClick(object sender,RoutedEventArgs e)
    {
        foreach(var widget in Widgets) { widget.CustomWidth=0; widget.FontScale=1; }
        widgetLayoutKey=""; RenderCapsuleWidgets(); preferences.Save();
    }
    private void DecorateWidgetResize(Grid tile,CapsuleWidget item)
    {
        if(!widgetResizeEditing) return;
        var outline=new Border { BorderBrush=(Brush)FindResource("Accent"),BorderThickness=new Thickness(.7),CornerRadius=new CornerRadius(3),IsHitTestVisible=false };
        Grid.SetColumnSpan(outline,2); tile.Children.Add(outline);
        Thumb Handle(string name,double width,double height,VerticalAlignment align,Cursor cursor)
        {
            var thumb=new Thumb { Name=name,Width=width,Height=height,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=align,Cursor=cursor,Tag=item.Id,Background=(Brush)FindResource("Accent"),Opacity=.8,ToolTip=name=="WidgetWidthGrip" ? "拖动调整此模块宽度" : "拖动调整此模块宽度和字号" };
            var gripSurface=new FrameworkElementFactory(typeof(Border));
            gripSurface.SetValue(Border.BackgroundProperty,(Brush)FindResource("Accent"));
            gripSurface.SetValue(Border.CornerRadiusProperty,new CornerRadius(2));
            thumb.Template=new ControlTemplate(typeof(Thumb)) { VisualTree=gripSurface };
            Grid.SetColumnSpan(thumb,2); Panel.SetZIndex(thumb,20); tile.Children.Add(thumb);
            thumb.DragStarted+=(_,_)=>BeginWidgetDrag(item.Id);
            thumb.DragDelta+=(_,e)=>ResizeWidgetDrag(item.Id,e.HorizontalChange,e.VerticalChange,name=="WidgetSizeGrip");
            thumb.DragCompleted+=(_,_)=>FinishWidgetDrag();
            return thumb;
        }
        Handle("WidgetWidthGrip",5,double.NaN,VerticalAlignment.Stretch,Cursors.SizeWE);
        Handle("WidgetSizeGrip",9,9,VerticalAlignment.Bottom,Cursors.SizeNWSE);
    }
    private void BeginWidgetDrag(string id)
    {
        if(!widgetResizeEditing || widgetLayout==null) return;
        var item=Widgets.First(x=>x.Id==id); var cell=widgetLayout.Cells.First(x=>x.Id==id);
        widgetResizingId=id; widgetDragWidth=cell.Width; widgetDragScale=item.FontScale; widgetDragX=widgetDragY=0;
        StopWidgetMotion();
    }
    private void ResizeWidgetDrag(string id,double dx,double dy,bool scale)
    {
        if(!widgetResizeEditing || widgetResizingId!=id || widgetLayout==null) return;
        widgetDragX+=dx; widgetDragY+=dy;
        var item=Widgets.First(x=>x.Id==id);
        item.CustomWidth=Math.Clamp(widgetDragWidth+widgetDragX,Math.Min(32,widgetLayout.ContentWidth),widgetLayout.ContentWidth);
        if(scale) item.FontScale=Math.Clamp(widgetDragScale+widgetDragY/50,.75,2);
        var plan=PlanWidgets(widgetResizeBaseSize.Width,widgetResizeBaseSize.Height); widgetLayout=plan;
        foreach(var cell in plan.Cells)
        {
            if(!widgetTiles.TryGetValue(cell.Id,out var tile)) continue;
            tile.Width=Math.Max(1,cell.Width-12); tile.Margin=new Thickness(cell.Left+5,2,7,2);
            if(widgetViews.TryGetValue(cell.Id,out var view))
            {
                var widget=Widgets.First(x=>x.Id==cell.Id);
                double font=Math.Min(plan.FontSize*widget.FontScale,Math.Max(4,(plan.RowHeight-4)/1.4));
                view.Value.FontSize=font; view.Viewport.Height=Math.Ceiling(font*1.4); view.Label.FontSize=Math.Clamp(font*.7,8,18); view.Label.MaxWidth=Math.Max(12,cell.Width*.38);
            }
        }
    }
    private void FinishWidgetDrag()
    {
        if(widgetResizingId==null) return;
        widgetResizingId=null; widgetLayoutKey=""; RenderCapsuleWidgets(); preferences.Save(); UpdateWidgetEditor();
    }
}
