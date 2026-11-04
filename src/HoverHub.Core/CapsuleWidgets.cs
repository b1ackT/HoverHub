namespace HoverHub.Core;

public sealed class CapsuleWidget
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Kind { get; set; } = "cpu";
    public double FontScale { get; set; } = 1;
    public int Span { get; set; } = 1;
    public bool ShowLabel { get; set; } = true;
    public double CustomWidth { get; set; }
}
public sealed record CapsuleWidgetDefinition(string Kind, string Label);
public sealed record CapsuleWidgetCell(string Id, int Row, int Column, int Span,double Left=0,double Width=0);
public sealed record CapsuleWidgetLayout(int Columns, int Rows, double FontSize, double RowHeight,
    double ContentWidth, double ContentHeight, bool HorizontalOverflow, bool StackedLabels, CapsuleWidgetCell[] Cells);

public static class CapsuleWidgets
{
    public static readonly CapsuleWidgetDefinition[] Catalog =
    [
        new("cpu", "整机 CPU"), new("memory", "系统内存"), new("download", "下载速度"), new("upload", "上传速度"),
        new("node", "当前代理节点"), new("delay", "节点延迟"), new("appCpu", "所选应用 CPU"), new("appMemory", "所选应用内存"),
        new("media", "歌曲／媒体标题"), new("artist", "歌手"), new("lyrics", "滚动歌词"), new("clock", "时间"), new("unread", "未读消息"), new("mailCode", "邮箱验证码")
    ];
    public static bool Known(string kind) => Catalog.Any(x => x.Kind == kind);
    public static CapsuleWidgetLayout Arrange(IReadOnlyList<CapsuleWidget> widgets, double width, double height, double baseFont = 12, bool scale = true, int columns = 0, bool autoHeight = true, int preferredRows = 0)
    {
        width = double.IsFinite(width) ? Math.Max(88, width) : 200;
        height = double.IsFinite(height) ? Math.Max(32, height) : 40;
        baseFont = double.IsFinite(baseFont) ? Math.Clamp(baseFont, 10, 28) : 12;
        double available = Math.Max(1, width - 108);
        // A wider capsule gains a second line; excess modules never stretch the whole strip.
        int rows = preferredRows is 1 or 2 ? preferredRows : width >= 480 && widgets.Count > 1 ? 2 : 1;
        double contentHeight = Math.Max(height - 8, autoHeight && rows == 2 ? 56 : 24);
        double maximumScale = widgets.Where(x=>x.CustomWidth<=0).Select(x=>Math.Clamp(x.FontScale,.75,2)).DefaultIfEmpty(1).Max();
        double desired = scale ? baseFont * Math.Sqrt(Math.Max(1, available / 132)) : baseFont;
        double font = Math.Max(4, Math.Min(Math.Min(36, desired), (contentHeight / rows - 4) / 1.4 / maximumScale));
        double rowHeight = contentHeight / rows;
        int capacity = Math.Max(1, (int)Math.Floor(available / Math.Max(86, font * 6)));
        int cols = Math.Min(Math.Max(1, (int)Math.Ceiling(widgets.Sum(x => Math.Clamp(x.Span, 1, 6)) / (double)rows)), columns > 0 ? Math.Min(columns, capacity) : capacity);
        var cells = new List<CapsuleWidgetCell>(); int row = 0, column = 0;
        foreach (var widget in widgets)
        {
            int span = Math.Min(cols, Math.Clamp(widget.Span, 1, 6));
            if (column + span > cols) { row++; column = 0; }
            if (row >= rows) break;
            cells.Add(new(widget.Id, row, column, span)); column += span;
        }
        foreach(var group in cells.GroupBy(x=>x.Row).ToArray())
        {
            var line=group.ToArray();
            if(!line.Any(c=>widgets.First(x=>x.Id==c.Id).CustomWidth>0))
            {
                foreach(var cell in line) cells[cells.IndexOf(cell)]=cell with { Left=cell.Column*available/cols,Width=cell.Span*available/cols };
                continue;
            }
            double minimum=Math.Min(32,available/line.Length);
            var widths=line.Select(c=>widgets.First(x=>x.Id==c.Id).CustomWidth is >0 and var custom && double.IsFinite(custom) ? Math.Clamp(custom,minimum,available) : 0).ToArray();
            double fixedTotal=widths.Sum(); int automatic=widths.Count(x=>x==0);
            double budget=Math.Max(minimum*widths.Count(x=>x>0),available-minimum*automatic);
            if(fixedTotal>budget) for(int i=0;i<widths.Length;i++) if(widths[i]>0) widths[i]*=budget/fixedTotal;
            double remaining=available-widths.Sum();
            double autoSpans=line.Where((_,i)=>widths[i]==0).Sum(c=>c.Span);
            double left=0;
            for(int i=0;i<line.Length;i++)
            {
                double itemWidth=widths[i]>0 ? widths[i] : remaining*line[i].Span/Math.Max(1,autoSpans);
                cells[cells.IndexOf(line[i])]=line[i] with { Left=left,Width=itemWidth }; left+=itemWidth;
            }
        }
        return new(cols, rows, font, rowHeight, available, contentHeight, false, false, cells.ToArray());
    }
}
