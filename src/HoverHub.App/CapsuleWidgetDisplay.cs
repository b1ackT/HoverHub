using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using HoverHub.Core;

namespace HoverHub.App;

public partial class MainWindow
{
    private readonly Grid widgetGrid = new();
    private readonly TranslateTransform widgetStripTranslate = new();
    private readonly Dictionary<string, (TextBlock Label, TextBlock Value, Grid Viewport, TranslateTransform Transform)> widgetViews = [];
    private readonly Dictionary<string, string> widgetScrollKeys = [];
    private string widgetLayoutKey = "";
    private CapsuleWidgetLayout? widgetLayout;
    private bool widgetReady, renderingWidgets;
    private bool UseModularCapsule => widgetReady && preferences.CapsuleWidgets != null;
    private List<CapsuleWidget> Widgets => preferences.CapsuleWidgets ?? [];
    private CapsuleWidgetLayout PlanWidgets(double width, double height) => CapsuleWidgets.Arrange(Widgets, widgetResizeEditing ? widgetResizeBaseSize.Width : miniHudActive ? capsuleMiniBaseSize.Width : width, widgetResizeEditing ? widgetResizeBaseSize.Height : miniHudActive ? capsuleMiniBaseSize.Height : height, preferences.CapsuleBaseFont, preferences.CapsuleScaleFont, preferences.CapsuleColumns, preferences.CapsuleAutoHeight, preferences.CapsuleRows);
    private void InitializeCapsuleWidgets()
    {
        if (preferences.CapsuleWidgets == null)
        {
            preferences.CapsuleWidgets = [];
            void Add(string kind) => preferences.CapsuleWidgets.Add(new() { Kind = kind });
            if (preferences.CapsuleContent is "lyrics" or "combined") Add("lyrics");
            else if (preferences.CapsuleContent == "media") Add("media");
            if (preferences.CapsuleContent is "hud" or "combined")
                foreach (string kind in preferences.HudOrder.Where(HudEnabled))
                    if (kind == "clash") { Add("node"); Add("delay"); } else Add(kind);
        }
        var ids = new HashSet<string>();
        preferences.CapsuleWidgets = preferences.CapsuleWidgets.Where(x => x != null && CapsuleWidgets.Known(x.Kind)).Take(32).ToList();
        foreach (var widget in Widgets)
        {
            if (widget.Id is not { Length: > 0 and <= 64 } || !ids.Add(widget.Id)) { widget.Id = Guid.NewGuid().ToString("N"); ids.Add(widget.Id); }
            if (!double.IsFinite(widget.FontScale)) widget.FontScale = 1;
            widget.FontScale = Math.Clamp(widget.FontScale, .75, 2); widget.Span = Math.Clamp(widget.Span, 1, 6);
            widget.CustomWidth=double.IsFinite(widget.CustomWidth) ? Math.Clamp(widget.CustomWidth,0,1200) : 0;
        }
        if (!double.IsFinite(preferences.CapsuleBaseFont)) preferences.CapsuleBaseFont = 12;
        preferences.CapsuleBaseFont = Math.Clamp(preferences.CapsuleBaseFont, 10, 28); preferences.CapsuleColumns = Math.Clamp(preferences.CapsuleColumns, 0, 6);
        widgetGrid.RenderTransform = widgetStripTranslate; widgetGrid.HorizontalAlignment = HorizontalAlignment.Left;
        CapsuleWidgetViewport.Content = widgetGrid; widgetReady = true;
        CapsuleWidgetViewport.PreviewMouseWheel += (_, e) =>
        {
            if (widgetLayout?.HorizontalOverflow != true || preferences.ScrollOverflow && HudMotion) return;
            CapsuleWidgetViewport.ScrollToHorizontalOffset(Math.Clamp(CapsuleWidgetViewport.HorizontalOffset - e.Delta / 3d, 0, CapsuleWidgetViewport.ScrollableWidth));
            e.Handled = true;
        };
        SummaryText.Visibility = Visibility.Collapsed; CapsuleWidgetViewport.Visibility = Visibility.Visible;
        InitializeMediaSelection(); UpdateWidgetEditor(); UpdateSummary(); preferences.Save();
    }
    private string WidgetValue(string kind)
    {
        var system = systemPerformance.Current; var app = processSampler.History.LastOrDefault(); var song = SummaryMedia();
        return kind switch
        {
            "cpu" => system.CpuPercent is double cpu ? $"{cpu:F1}%" : "采样中",
            "memory" => system.MemoryPercent is double mem ? $"{mem:F0}% · {system.UsedBytes / 1073741824d:F1} GB" : "采样中",
            "download" => ClashHud.FormatRate(network.Download), "upload" => ClashHud.FormatRate(network.Upload),
            "node" => clashState.State == "connected" ? clashState.Node ?? "—" : "未连接",
            "delay" => clashState.State == "connected" && clashState.DelayMs is > 0 ? $"{clashState.DelayMs} ms" : "未测速",
            "appCpu" => processSampler.State == "sampling" && app?.CpuPercent is double cpu ? $"{cpu:F1}%" : "未选择／已退出",
            "appMemory" => processSampler.State == "sampling" && app != null ? $"{app.WorkingSet / 1048576d:F0} MB" : "未选择／已退出",
            "media" => UseLocalVideoSummary ? System.IO.Path.GetFileName(videoPath) ?? "本地视频" : song?.Title ?? "等待播放",
            "artist" => song?.Artist is { Length: > 0 } artist ? artist : "—",
            "lyrics" => preferences.ShowLyrics && lyricSummary.Length > 0 ? lyricSummary : song?.Title ?? "等待歌词／播放",
            "clock" => DateTime.Now.ToString("HH:mm:ss"),
            "mailCode" => MailCodeCaption,
            "unread" => information.History.Where(x => x.Unread && x.Level != "ignore" && x.Category != "music").Sum(x => x.Count) + " 条",
            _ => "—"
        };
    }
    private double WidgetAutomaticWidth()
    {
        if (preferences.Module == "warthunder") return preferences.CapsuleRows == 2 ? 320 : 280;
        if (Widgets.Count == 0) return 240;
        double text = Widgets.Sum(x => Math.Clamp(WidgetValue(x.Kind).Length * preferences.CapsuleBaseFont * .65 + (x.ShowLabel ? 42 : 12), 90, 260));
        return Math.Clamp(Math.Ceiling((text + 108) / 16) * 16, 200, Math.Min(680, LayoutMaxWidth));
    }
    private double WidgetNaturalHeight(double width, double requestedHeight)
    {
        if (preferences.Module == "warthunder")
            return preferences.CapsuleAutoHeight ? Math.Max(requestedHeight,preferences.CapsuleRows == 2 || preferences.CapsuleRows == 0 && width >= 480 ? 56 : 40) : requestedHeight;
        return preferences.CapsuleAutoHeight ? Math.Max(requestedHeight, PlanWidgets(width, requestedHeight).ContentHeight + 4) : requestedHeight;
    }
    private void RenderCapsuleWidgets(double? previewWidth = null, double? previewHeight = null)
    {
        if(widgetResizingId!=null) return;
        if(MainTileEditorHost.Visibility==Visibility.Visible && preferences.Module!="warthunder")mainTileEditor?.UpdateValues();
        UpdateMiniHud();
        if (preferences.Module == "warthunder") { StopWidgetMotion(); UpdateWarThunderCapsule(); return; }
        WarThunderCapsuleText.Visibility = Visibility.Collapsed;
        if (widgetReady) CapsuleWidgetViewport.Visibility = Visibility.Visible;
        if (!UseModularCapsule || renderingWidgets) return;
        renderingWidgets = true;
        try
        {
            double width = previewWidth ?? (preferences.AutoCapsuleWidth ? WidgetAutomaticWidth() : ValidDimension(preferences.CapsuleWidth, 200, 160, LayoutMaxWidth));
            double height = previewHeight ?? Math.Max(40, preferences.CapsuleHeight);
            if (editingLayout && previewHeight != null) CompactHeader.Height = Math.Max(30, height - 2);
            var plan = PlanWidgets(width, height); widgetLayout = plan;
            string key = string.Join('|', plan.Columns, plan.Rows, plan.FontSize, plan.StackedLabels, plan.ContentWidth, plan.RowHeight,
                widgetResizeEditing,string.Join(',', Widgets.Select(x => $"{x.Id}:{x.Span}:{x.ShowLabel}:{x.FontScale}:{x.CustomWidth}")));
            if (key != widgetLayoutKey)
            {
                bool fade = widgetLayoutKey.Length > 0 && !editingLayout && !widgetResizeEditing && preferences.Compact && !unifiedActive;
                if (fade) CaptureBaseTransition(true);
                widgetLayoutKey = key; widgetGrid.Children.Clear(); widgetGrid.ColumnDefinitions.Clear(); widgetGrid.RowDefinitions.Clear();
                StopWidgetMotion(); widgetViews.Clear(); widgetTiles.Clear(); widgetScrollKeys.Clear();
                widgetGrid.Width = plan.ContentWidth; widgetGrid.Height = plan.ContentHeight;
                for (int i = 0; i < plan.Columns; i++) widgetGrid.ColumnDefinitions.Add(new ColumnDefinition());
                for (int i = 0; i < plan.Rows; i++) widgetGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(plan.RowHeight) });
                foreach (var cell in plan.Cells)
                {
                    var item = Widgets.First(x => x.Id == cell.Id); double font = Math.Min(plan.FontSize * item.FontScale,Math.Max(4,(plan.RowHeight-4)/1.4));
                    var label = new TextBlock { Text = item.Kind switch { "cpu" => "CPU", "memory" => "内存", "download" => "↓", "upload" => "↑", "node" => "节点", "delay" => "延迟", "lyrics" => "歌词", _ => CapsuleWidgets.Catalog.First(x => x.Kind == item.Kind).Label }, MaxWidth = Math.Max(16, plan.ContentWidth / plan.Columns * cell.Span * .38), FontSize = Math.Clamp(font * .7, 8, 18), Foreground = (Brush)FindResource("TextSecondary"), Visibility = item.ShowLabel ? Visibility.Visible : Visibility.Collapsed, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
                    var value = new TextBlock { FontSize = font, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("TextPrimary"), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Typography = { NumeralAlignment = FontNumeralAlignment.Tabular } };
                    var transform = new TranslateTransform(); value.RenderTransform = transform;
                    // Canvas measures the complete line. A Grid can give TextBlock a narrow
                    // layout clip which moves with RenderTransform and permanently hides the tail.
                    var lineCanvas=new Canvas();lineCanvas.Children.Add(value);
                    var viewport = new Grid { ClipToBounds = true,Height=Math.Ceiling(font*1.4),VerticalAlignment=VerticalAlignment.Center }; viewport.Children.Add(lineCanvas);
                    var tile = new Grid { Margin = new Thickness(cell.Left+5,2,7,2),Width=Math.Max(1,cell.Width-12),HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center };
                    if (item.Kind == "mailCode")
                    {
                        tile.Background = Brushes.Transparent;
                        tile.Cursor = System.Windows.Input.Cursors.Hand;
                        tile.ToolTip = "点击复制最新验证码；请在设置中核对发件人";
                        tile.PreviewMouseLeftButtonUp += (_, e) => { if(!widgetResizeEditing) { CopyLatestMailCode(); e.Handled = true; } };
                    }
                    if (plan.StackedLabels)
                    {
                        tile.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); tile.RowDefinitions.Add(new RowDefinition { Height = new GridLength(font * 1.4) });
                        Grid.SetRow(viewport, 1); label.Margin = new Thickness(0, 0, 0, 2);
                    }
                    else
                    {
                        tile.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); tile.ColumnDefinitions.Add(new ColumnDefinition());
                        Grid.SetColumn(viewport, 1); label.Margin = new Thickness(0, 0, item.ShowLabel ? 6 : 0, 0);
                    }
                    label.MaxWidth=Math.Max(12,cell.Width*.38);
                    tile.Children.Add(label); tile.Children.Add(viewport); Grid.SetRow(tile, cell.Row); Grid.SetColumn(tile,0); Grid.SetColumnSpan(tile,plan.Columns); widgetGrid.Children.Add(tile);
                    widgetTiles[item.Id]=tile; DecorateWidgetResize(tile,item);
                    widgetViews[item.Id] = (label, value, viewport, transform);
                    viewport.SizeChanged += (_, _) => RefreshWidgetMotion();
                }
                if (Widgets.Count == 0) widgetGrid.Children.Add(new TextBlock { Text = "未添加模块", FontSize = plan.FontSize, Foreground = (Brush)FindResource("TextSecondary"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
                if (fade) PlayBaseTransition(true);
            }
            foreach (var item in Widgets)
                if (widgetViews.TryGetValue(item.Id, out var view))
                {
                    string text = WidgetValue(item.Kind);string before=view.Value.Text;
                    var musicModel=!UseLocalVideoSummary && item.Kind is "media" or "artist" && SummaryMedia() is {} session?GetMusicViewModel(session):null;
                    if(musicModel!=null)
                    {
                        if(!ReferenceEquals(view.Value.DataContext,musicModel) || view.Value.Tag?.ToString()!=item.Kind)
                        {view.Value.DataContext=musicModel;view.Value.Tag=item.Kind;view.Value.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding(item.Kind=="media"?nameof(MediaSessionViewModel.Title):nameof(MediaSessionViewModel.Artist)));}
                    }
                    else
                    {
                        if(view.Value.DataContext is MediaSessionViewModel){System.Windows.Data.BindingOperations.ClearBinding(view.Value,TextBlock.TextProperty);view.Value.DataContext=null;view.Value.Tag=null;}
                        if(view.Value.Text!=text)view.Value.Text=text;
                    }
                    view.Value.ToolTip=view.Label.Text+" · "+text;if(before!=text)widgetScrollKeys.Remove(item.Id);
                }
            double glyphSize = Math.Clamp(plan.FontSize, 16, 24);
            QuickGlyph.Stretch = CapsuleDragGlyph.Stretch = CapsuleExpandGlyph.Stretch = Stretch.Uniform;
            QuickGlyph.Width = QuickGlyph.Height = glyphSize;
            CapsuleDragGlyph.Width = CapsuleDragGlyph.Height = glyphSize;
            CapsuleExpandGlyph.Width = CapsuleExpandGlyph.Height = glyphSize;
            RefreshWidgetMotion();
        }
        finally { renderingWidgets = false; }
    }
    private void StopWidgetMotion()
    {
        widgetStripTranslate.BeginAnimation(TranslateTransform.XProperty, null); widgetStripTranslate.X = 0;
        foreach (var view in widgetViews.Values) { view.Transform.BeginAnimation(TranslateTransform.XProperty, null); view.Value.Width = Math.Max(1,view.Viewport.ActualWidth); view.Value.TextTrimming = TextTrimming.CharacterEllipsis; }
        widgetScrollKeys.Clear();
    }
    private void RefreshWidgetMotion()
    {
        if (CapsuleNoticeVisible || widgetResizeEditing) { StopWidgetMotion(); return; }
        if (!widgetReady || widgetLayout == null) return;
        if (!IsLoaded || !IsVisible || preferences.DisplayMode != "capsule" || preferences.Module == "warthunder" || !preferences.ScrollOverflow || !HudMotion || editingLayout || widgetResizeEditing || unifiedActive) { StopWidgetMotion(); return; }
        void Scroll(TranslateTransform transform, double distance)
        {
            double travel = Math.Max(1.5, distance / 38);
            var animation = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(2 + 2 * travel), RepeatBehavior = RepeatBehavior.Forever };
            animation.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(1))));
            animation.KeyFrames.Add(new LinearDoubleKeyFrame(-distance, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(1 + travel))));
            animation.KeyFrames.Add(new LinearDoubleKeyFrame(-distance, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(2 + travel))));
            animation.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(2 + 2 * travel))));
            Timeline.SetDesiredFrameRate(animation,60);
            transform.BeginAnimation(TranslateTransform.XProperty, animation);
        }
        foreach (var (id, view) in widgetViews)
        {
            string key = view.Value.Text + ":" + view.Viewport.ActualWidth;
            if (widgetScrollKeys.GetValueOrDefault(id) == key) continue;
            double textWidth = new FormattedText(view.Value.Text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(view.Value.FontFamily, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), view.Value.FontSize, Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip).WidthIncludingTrailingWhitespace;
            double distance = Math.Ceiling(textWidth)+2 - view.Viewport.ActualWidth;
            widgetScrollKeys[id] = key; view.Transform.BeginAnimation(TranslateTransform.XProperty, null);
            bool scroll = distance > 1 && Widgets.First(x => x.Id == id).Kind == "lyrics";
            view.Value.Width = scroll ? Math.Ceiling(textWidth)+2 : Math.Max(1,view.Viewport.ActualWidth); view.Value.TextTrimming = scroll ? TextTrimming.None : TextTrimming.CharacterEllipsis;
            if (scroll && view.Viewport.ActualWidth > 0) Scroll(view.Transform, distance);
        }
    }
}
