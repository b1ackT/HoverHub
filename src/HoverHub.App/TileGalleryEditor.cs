using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace HoverHub.App;

internal sealed record GalleryTile(string Id,string Label,string Value);
internal sealed record GalleryChoice(string Key,string Label,string Group,string? Description=null);

// One editor hosted inside the main HUD; no secondary settings window.
internal sealed class TileGalleryEditor : StackPanel
{
    internal event Action? LayoutChanged;
    private readonly Func<GalleryTile[]> items;
    private readonly Func<GalleryChoice[]> choices;
    private readonly Action<string> add;
    private readonly Action<string,int> move;
    private readonly Func<string,FrameworkElement> customize;
    private readonly WrapPanel tiles=new(), library=new();
    private readonly StackPanel gallery=new(), details=new();
    private readonly Dictionary<string,TextBlock> values=[];
    private readonly string dragFormat="HoverHub.Tile."+Guid.NewGuid().ToString("N");
    private readonly TextBox search=new() { Margin=new Thickness(0,6,0,6),ToolTip="搜索组件名称或字段" };
    internal TileGalleryEditor(Func<GalleryTile[]> items,Func<GalleryChoice[]> choices,Action<string> add,Action<string,int> move,Func<string,FrameworkElement> customize)
    {
        this.items=items;this.choices=choices;this.add=add;this.move=move;this.customize=customize;
        var bar=new DockPanel();
        var plus=new Button { Content="＋ 添加组件",Padding=new Thickness(10,6,10,6),HorizontalAlignment=HorizontalAlignment.Left };
        plus.Click+=(_,_)=> { gallery.Visibility=gallery.Visibility==Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;DrawLibrary();LayoutChanged?.Invoke(); };
        bar.Children.Add(plus);Children.Add(bar);
        Children.Add(new TextBlock { Text="拖动 ⠿ 排序 · 点击组件就地设置",FontSize=10,Margin=new Thickness(0,6,0,6) });
        Children.Add(tiles);
        gallery.Visibility=Visibility.Collapsed;gallery.Children.Add(search);
        gallery.Children.Add(new ScrollViewer { Content=library,MaxHeight=220,VerticalScrollBarVisibility=ScrollBarVisibility.Auto });
        Children.Add(gallery);Children.Add(details);
        search.TextChanged+=(_,_)=>DrawLibrary();Refresh();
    }
    private void DrawLibrary()
    {
        library.Children.Clear();
        foreach(var choice in choices().Where(x=>(x.Label+" "+x.Group+" "+x.Key).Contains(search.Text,StringComparison.OrdinalIgnoreCase)))
        {
            var button=new Button { Content=choice.Label+"\n"+choice.Group,Margin=new Thickness(0,0,5,5),Padding=new Thickness(8),MaxWidth=230,ToolTip=choice.Description??choice.Key };
            button.Click+=(_,_)=> { add(choice.Key);Refresh(); };
            library.Children.Add(button);
        }
    }
    internal void Refresh()
    {
        tiles.Children.Clear();values.Clear();details.Children.Clear();
        foreach(var item in items())
        {
            var body=new StackPanel();var grip=new TextBlock { Text="⠿  "+item.Label,FontSize=11,Cursor=Cursors.SizeAll,ToolTip="拖动调整顺序" };
            var value=new TextBlock { Text=item.Value,FontSize=14,Margin=new Thickness(0,4,0,0),TextTrimming=TextTrimming.CharacterEllipsis,MaxWidth=180 };
            body.Children.Add(grip);body.Children.Add(value);values[item.Id]=value;
            var tile=new Border { Child=body,Padding=new Thickness(10),Margin=new Thickness(0,0,6,6),MinWidth=104,CornerRadius=new CornerRadius(8),Background=(Brush)FindResource("SurfaceSecondary"),BorderBrush=(Brush)FindResource("Outline"),BorderThickness=new Thickness(1),AllowDrop=true,ToolTip="点击设置此组件" };
            Point origin=default;bool pressed=false,dragged=false;
            grip.MouseLeftButtonDown+=(_,e)=> { origin=e.GetPosition(grip);pressed=true;dragged=false;e.Handled=true; };
            grip.MouseMove+=(_,e)=>
            {
                if(!pressed || e.LeftButton!=MouseButtonState.Pressed)return;
                var p=e.GetPosition(grip);
                if(Math.Abs(p.X-origin.X)<SystemParameters.MinimumHorizontalDragDistance && Math.Abs(p.Y-origin.Y)<SystemParameters.MinimumVerticalDragDistance)return;
                pressed=false;dragged=true;
                try { DragDrop.DoDragDrop(grip,new DataObject(dragFormat,item.Id),DragDropEffects.Move); }
                finally { pressed=false; }
            };
            tile.MouseLeftButtonUp+=(_,e)=> { pressed=false;if(!dragged){details.Children.Clear();details.Children.Add(customize(item.Id));LayoutChanged?.Invoke();}dragged=false;e.Handled=true; };
            tile.DragOver+=(_,e)=> { e.Effects=e.Data.GetDataPresent(dragFormat)?DragDropEffects.Move:DragDropEffects.None;e.Handled=true; };
            tile.Drop+=(_,e)=>
            {
                if(e.Data.GetData(dragFormat) is not string id)return;
                DropTile(id,item.Id,e.GetPosition(tile).X>tile.ActualWidth/2);e.Handled=true;
            };
            tiles.Children.Add(tile);
        }
        if(values.Count==0)tiles.Children.Add(new TextBlock { Text="还没有组件，点击 ＋ 开始添加",Margin=new Thickness(0,8,0,8) });
        if(gallery.Visibility==Visibility.Visible)DrawLibrary();
        LayoutChanged?.Invoke();
    }
    internal void UpdateValues()
    { foreach(var item in items())if(values.TryGetValue(item.Id,out var text) && text.Text!=item.Value)text.Text=item.Value; }
    internal void DropTile(string id,string targetId,bool after)
    {
        var all=items();int from=Array.FindIndex(all,x=>x.Id==id),target=Array.FindIndex(all,x=>x.Id==targetId);
        if(from<0 || target<0 || from==target)return;
        if(after)target++;if(from<target)target--;
        move(id,Math.Clamp(target,0,all.Length-1));Refresh();
    }
}
