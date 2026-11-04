using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using HoverHub.Core;

namespace HoverHub.App;

public partial class MainWindow
{
    internal static readonly DependencyProperty VisualCornerProperty = DependencyProperty.Register(nameof(VisualCorner), typeof(double), typeof(MainWindow),
        new PropertyMetadata(20d, (d, _) => ((MainWindow)d).UpdateWindowShape()));
    internal double VisualCorner { get => (double)GetValue(VisualCornerProperty); set => SetValue(VisualCornerProperty, value); }
    private readonly HudPresentation hudPresentation = new();
    private HudMorphCoordinator? hudMorph;
    private readonly TranslateTransform baseHudTranslate = new();
    private readonly Dictionary<string, ImageSource> hudArtwork = [];
    private readonly Queue<string> hudArtworkOrder = new();
    private string unifiedKey = "", unifiedKind = "Idle", hudContentKey = "";
    private HudNotice? unifiedNotice;
    private long unifiedContentGeneration;
    private bool updatingUnified, unifiedActive, hudLayoutSuspended;
    private Rect? hudRestBounds;
    private Size hudRestSize;
    private double hudRestScrollHeight = 500;
    private bool hudDetail, hudPinned;
    private bool UnifiedOwnsShell => hudRestBounds != null;
    private DetachedHudWindow? notificationHud, notificationEdge;
    private bool HudMotion => MotionEnabled && !preferences.LowPerformanceHud;
    private void InitializeUnifiedHud()
    {
        var background = ((SolidColorBrush)FindResource("Surface")).Clone();
        var stroke = new SolidColorBrush(Colors.Transparent);
        ShellBorder.Background = background; ShellBorder.BorderBrush = stroke; ShellBorder.BorderThickness = new Thickness(.6);
        BaseHudContent.RenderTransform = baseHudTranslate;
        hudRestSize = new(Width, Height);
        ((Panel)UnifiedHudHost.Parent).Children.Remove(UnifiedHudHost);
        InitializeCapsuleHover();
        HudPerformanceButton.Content = preferences.LowPerformanceHud ? "HUD 低性能模式：开启" : "HUD 低性能模式：关闭";
        hudMorph = new(this, background, stroke);
        hudMorph.Settled += () =>
        {
            resizingAppearance = false; UpdateWindowShape();
            long version = hudMorph.Generation;
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
            {
                if (closing || hudMorph.Generation != version) return;
                UpdateLayout(); UpdateWindowShape();
            });
            hudRestBounds = null;
        };
        IsVisibleChanged += (_, _) => { if (!IsVisible) hudPresentation.Clear(); RefreshUnifiedHud(); };
    }
    private void RedirectRestLayout(double width, double height, bool animate)
    {
        // Status polling and activity logging must not cancel an in-flight morph with
        // the same logical layout (legacy callers often request a nonanimated resize).
        if (hudMorph != null && unifiedKey.Length > 0 && Math.Abs(hudRestSize.Width - width) < .5 && Math.Abs(hudRestSize.Height - height) < .5) return;
        if (hudMorph != null && IsLoaded)
        {
            var old = hudRestBounds ?? new Rect(Left, Top, Width, Height);
            hudRestBounds = new Rect(old.X + (old.Width - width) / 2, old.Y, width, height);
        }
        hudRestSize = new(width, height);
        if (hudMorph == null) { Width = width; Height = height; return; }
        RefreshUnifiedHud(animate || IsLoaded, true);
    }
    private double RestCorner(double height) => (preferences.DisplayMode == "expanded" ? 14 : Math.Min(height / 2, 20)) * preferences.CornerPercent / 100;
    private void RefreshUnifiedHud(bool animate = true, bool layoutChanged = false)
    {
        if (hudMorph == null || updatingUnified || closing || editingLayout) return;
        updatingUnified = true;
        try
        {
            var now = DateTimeOffset.UtcNow;
            HudNotice? notice = IsVisible && !preferences.InformationQuiet && !hudLayoutSuspended ? hudPresentation.Current(now) : null;
            if (notice == null && hudDetail && unifiedNotice != null && IsVisible && !preferences.InformationQuiet) notice = unifiedNotice;
            string kind = notice?.Category == "music" ? "Music" : notice?.Category == "volume" ? "Volume" : notice == null ? "Idle" : "Message";
            bool glow = false, detail = hudDetail;
            if (preferences.AmbientEnabled && IsVisible && !preferences.InformationQuiet && !hudLayoutSuspended)
            {
                var pending = AmbientPending;
                glow = ambient.Stage is AmbientStage.AmbientGlow or AmbientStage.EdgePulse;
                detail = ambient.Stage == AmbientStage.Detail;
                if (ambient.Stage is AmbientStage.Peek or AmbientStage.Detail)
                {
                    var latest = pending.OrderBy(x => x.Category == "music" ? 0 : 1).ThenBy(x => x.Created).LastOrDefault();
                    notice = latest == null ? null : new(latest.Id, latest.Category, latest.Source, preferences.AmbientPrivacy && !detail ? "有待处理信息" : latest.Title,
                        preferences.AmbientPrivacy && !detail ? "靠近查看，或标为已读" : latest.Body, 100, now.AddSeconds(1), information.Revision);
                    kind = detail ? "Expanded" : "Message";
                }
                else if (glow) { notice = null; kind = "AmbientGlow"; }
                else { notice = null; kind = "Idle"; }
            }
            if (preferences.InformationQuiet || !IsVisible || hudLayoutSuspended) { notice = null; kind = "Idle"; glow = detail = false; }
            if (detail && notice != null) kind = "Expanded";
            if (notice == null && (kind != "AmbientGlow" || AmbientPending.Length == 0)) { hudDetail = hudPinned = false; kind = "Idle"; }
            bool active = kind != "Idle";
            int unread = information.History.Where(x => x.Unread && x.Category != "music" && x.Level != "ignore").Sum(x => x.Count);
            unifiedKind = kind; unifiedNotice = notice; unifiedActive = active;
            RefreshCapsuleNotice(animate);
            var dpi = VisualTreeHelper.GetDpi(this); var area = Native.WorkArea(handle);
            var bounds = new Rect(area.Left / dpi.DpiScaleX, area.Top / dpi.DpiScaleY, area.Width / dpi.DpiScaleX, area.Height / dpi.DpiScaleY);
            bool motion = animate && IsLoaded && IsVisible && HudMotion;
            string key = string.Join(':', information.Revision, kind, notice?.Id, notice?.Title, notice?.Body, unread, preferences.CornerPercent,
                preferences.WindowOpacityPercent, hudPinned, ambient.Pinned, ambient.Stage, preferences.AmbientColor, preferences.AmbientBrightness,
                notice != null && hudArtwork.TryGetValue(notice.Id, out var art) ? art.GetHashCode() : 0);
            if (key != unifiedKey || layoutChanged)
            {
                unifiedKey = key;
                double width = notice == null ? 174 : detail ? 380 : 320;
                double height = notice == null ? 32 : detail ? Math.Min(400, bounds.Height - 40) : 84;
                if (active)
                {
                    notificationHud ??= new DetachedHudWindow();
                    if (notificationHud.Content != null) notificationHud.SetBody(UnifiedHudHost);
                    UnifiedHudHost.Visibility = Visibility.Visible; UnifiedHudHost.Margin = new Thickness(0); UnifiedHudHost.Width = width; UnifiedHudHost.Height = height;
                    UnifiedHudHost.BeginAnimation(OpacityProperty, null); UnifiedHudHost.Opacity = 1;
                    if (notice != null)
                    {
                        string nextKey = key + width + ":" + height;
                        if (nextKey != hudContentKey)
                        {
                            bool entering = !notificationHud.IsVisible; hudContentKey = nextKey;
                            ReplaceHudContent(BuildHudCard(notice, width, height, detail, unread), ++unifiedContentGeneration, motion, notice.Category == "music", entering);
                        }
                    }
                    else
                    {
                        hudContentKey = ""; ++unifiedContentGeneration; UnifiedHudHost.Children.Clear();
                        var chip = new Border { Background = Brushes.Transparent, Padding = new Thickness(12,5,12,5), Child = new TextBlock { Text = $"● {AmbientPending.Sum(x => x.Count)} 项待处理 · 查看", FontSize = 11, Foreground = (Brush)FindResource("TextPrimary"), VerticalAlignment = VerticalAlignment.Center } };
                        chip.MouseLeftButtonUp += (_, e) => { ambient.Open(); TickAmbient(); e.Handled = true; }; UnifiedHudHost.Children.Add(chip);
                    }
                    double x = preferences.AmbientEdge == "left" ? bounds.Left + 14 : bounds.Right - width - 14;
                    double y = bounds.Top + (bounds.Height - height) / 2;
                    // Keep an independently movable data capsule clear of the notification card.
                    if (new Rect(Left,Top,Width,Height).IntersectsWith(new Rect(x,y,width,height)))
                        y = Top + Height + height + 12 <= bounds.Bottom ? Top + Height + 12 : Math.Max(bounds.Top + 8, Top - height - 12);
                    notificationHud.Present(new Rect(x,y,width,height), (detail ? 20 : 16) * preferences.CornerPercent / 100,
                        Color.FromRgb(9,21,29), Color.FromArgb(140,101,162,165), preferences.WindowOpacityPercent / 100, motion);
                }
                else { notificationHud?.Hide(); UnifiedHudHost.Children.Clear(); hudContentKey = ""; ++unifiedContentGeneration; }
            }
            if (active)
            {
                if (notificationEdge == null)
                {
                    notificationEdge = new DetachedHudWindow();
                    notificationEdge.MouseLeftButtonUp += (_, e) => { ambient.Open(); TickAmbient(); e.Handled = true; };
                }
                var color = (Color)ColorConverter.ConvertFromString(preferences.AmbientColor);
                notificationEdge.Present(new Rect(preferences.AmbientEdge == "left" ? bounds.Left : bounds.Right - 6, bounds.Top + (bounds.Height - 44) / 2, 6, 44), 3, color, Colors.Transparent,
                    preferences.WindowOpacityPercent / 100 * (!preferences.AmbientEnabled || ambient.Stage == AmbientStage.EdgePulse ? .85 : preferences.AmbientBrightness / 100), motion);
            }
            else notificationEdge?.Hide();
            // Keep the data window's geometry stable; its compact header also previews the notice.
            var rest = hudRestBounds ?? new Rect(Left, Top, hudRestSize.Width, hudRestSize.Height);
            if (layoutChanged || hudMorph.Target == null || hudMorph.Target.Bounds.Size != hudRestSize)
            {
                BaseHudContent.Width = hudRestSize.Width; BaseHudContent.Opacity = 1; BaseHudContent.IsHitTestVisible = true;
                ContentScroll.MaxHeight = hudRestScrollHeight;
                appearanceWidth = hudRestSize.Width; appearanceHeight = hudRestSize.Height; resizingAppearance = motion;
                hudMorph.Redirect(new(new Rect(rest.X,rest.Y,hudRestSize.Width,hudRestSize.Height), RestCorner(hudRestSize.Height), ((SolidColorBrush)FindResource("Surface")).Color, Colors.Transparent, preferences.WindowOpacityPercent / 100), motion,expanding:!miniHudActive);
            }
            RefreshWidgetMotion();
            SyncNotificationPulse();
        }
        finally { updatingUnified = false; }
    }
    private double MeasureHudTitle(string title) => new FormattedText(title, System.Globalization.CultureInfo.CurrentUICulture,
        FlowDirection.LeftToRight, new Typeface(FontFamily, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), 13, Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip).Width;
    private static void SetHudOpacity(UIElement element, double to, bool motion, double delay = 0)
    {
        double current = element.Opacity; element.BeginAnimation(OpacityProperty, null); element.Opacity = to;
        if (motion) element.BeginAnimation(OpacityProperty, new DoubleAnimation(current, to, TimeSpan.FromMilliseconds(130)) { BeginTime = TimeSpan.FromMilliseconds(delay), FillBehavior = FillBehavior.Stop });
    }
    private void ReplaceHudContent(FrameworkElement next, long version, bool motion, bool music, bool entering)
    {
        Image? outgoing = null;
        if (motion && UnifiedHudHost.Children.Count > 0 && UnifiedHudHost.ActualWidth > 1 && UnifiedHudHost.ActualHeight > 1)
        {
            // Snapshot the current blend, not merely the last logical card: interruption stays continuous.
            int w = (int)Math.Ceiling(Math.Min(1200, UnifiedHudHost.ActualWidth)), h = (int)Math.Ceiling(Math.Min(400, UnifiedHudHost.ActualHeight));
            var bitmap = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32); bitmap.Render(UnifiedHudHost); bitmap.Freeze();
            outgoing = new Image { Source = bitmap, Width = w, Height = h, Stretch = Stretch.None, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false };
        }
        UnifiedHudHost.Children.Clear();
        if (outgoing != null) UnifiedHudHost.Children.Add(outgoing);
        UnifiedHudHost.Children.Add(next);
        if (!motion) return;
        next.Opacity = 0;
        double duration = music ? 160 : 140;
        var direction = new TranslateTransform(0, music ? 0 : 5); if (music) direction.X = 7;
        next.RenderTransform = direction;
        next.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(duration)) { BeginTime = TimeSpan.FromMilliseconds(entering ? 55 : 0), FillBehavior = FillBehavior.HoldEnd });
        direction.BeginAnimation(music ? TranslateTransform.XProperty : TranslateTransform.YProperty, new DoubleAnimation(music ? 7 : 5, 0, TimeSpan.FromMilliseconds(duration)) { EasingFunction = new CubicEase { EasingMode = music ? EasingMode.EaseInOut : EasingMode.EaseOut } });
        if (outgoing != null)
        {
            var previous = outgoing; var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(duration));
            fade.Completed += (_, _) => { if (version == unifiedContentGeneration) UnifiedHudHost.Children.Remove(previous); };
            previous.BeginAnimation(OpacityProperty, fade);
            var slide = new TranslateTransform(); previous.RenderTransform = slide;
            slide.BeginAnimation(music ? TranslateTransform.XProperty : TranslateTransform.YProperty, new DoubleAnimation(0, music ? -7 : -5, TimeSpan.FromMilliseconds(duration)));
        }
    }
    private double HudTypographyScale(double width) => 1;
    private FrameworkElement BuildHudCard(HudNotice notice, double width, double height, bool detail, int unread)
    {
        double scale = HudTypographyScale(width);
        var stack = new StackPanel { Width = width - 28 * scale, Margin = new Thickness(14 * scale, 10 * scale, 14 * scale, 8 * scale), VerticalAlignment = VerticalAlignment.Top };
        var row = new Grid { Height = 56 * scale };
        bool music = notice.Category == "music";
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44 * scale) }); row.ColumnDefinitions.Add(new ColumnDefinition()); row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength((music ? 56 : 28) * scale) });
        var cover = new Grid { Width = 34 * scale, Height = 34 * scale, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Clip = new RectangleGeometry(new Rect(0, 0, 34 * scale, 34 * scale), 7 * preferences.CornerPercent / 100, 7 * preferences.CornerPercent / 100) };
        cover.Children.Add(new Border { Background = (Brush)FindResource("SurfaceSecondary"), Child = new TextBlock { Text = music ? "♫" : notice.Category == "volume" ? "◖" : "●", Foreground = (Brush)FindResource("Accent"), FontSize = 19 * scale, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } });
        if (hudArtwork.TryGetValue(notice.Id, out var artwork)) cover.Children.Add(new Image { Source = artwork, Stretch = Stretch.UniformToFill });
        row.Children.Add(cover);
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = music ? notice.Source.Replace("music:", "") : notice.Source + (unread > 0 ? $" · {unread} 条未读" : ""), FontSize = 10 * scale, Foreground = (Brush)FindResource("Accent"), TextTrimming = TextTrimming.CharacterEllipsis });
        text.Children.Add(new TextBlock { Text = notice.Title, FontSize = 13 * scale, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("TextPrimary"), TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 3, 0, 0) });
        text.Children.Add(new TextBlock { Text = notice.Body, FontSize = 11 * scale, Foreground = (Brush)FindResource("TextSecondary"), TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 0) });
        Grid.SetColumn(text, 1); row.Children.Add(text);
        var expand = new Button { FontSize = 12 * scale, Content = detail ? "⌃" : "⌄", Padding = new Thickness(0), Width = 24 * scale, Height = 28 * scale, VerticalAlignment = VerticalAlignment.Center, ToolTip = detail ? "返回摘要" : "在 HUD 中查看详情" };
        expand.Click += (_, _) => { if (preferences.AmbientEnabled) { if (detail) ambient.Retreat(DateTimeOffset.UtcNow); else ambient.Open(); TickAmbient(); } else { hudDetail = !detail; RefreshUnifiedHud(); } };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (music)
        {
            var playback = new Button { FontSize = 12 * scale, Content = "⏯", Width = 24 * scale, Height = 28 * scale, Padding = new Thickness(0), Margin = new Thickness(0, 0, 4, 0), ToolTip = "当前媒体播放／暂停", IsEnabled = notice.Source.StartsWith("music:", StringComparison.Ordinal) && SummaryMedia() != null };
            playback.Click += QuickActionClick; actions.Children.Add(playback);
        }
        actions.Children.Add(expand); Grid.SetColumn(actions, 2); row.Children.Add(actions); stack.Children.Add(row);
        if (detail)
        {
            var list = new StackPanel { Width = Math.Max(40, width - 28 * scale - 12) };
            foreach (var item in information.History.Where(x => x.Unread && x.Level != "ignore").Reverse().Take(20))
                list.Children.Add(new TextBlock { Width = Math.Max(40, width - 28 * scale - 12), Text = item.Source + " · " + item.Title + ("\n" + item.Body), Foreground = (Brush)FindResource("TextPrimary"), TextWrapping = TextWrapping.Wrap, FontSize = 12 * scale, Margin = new Thickness(0, 7, 0, 7) });
            stack.Children.Add(new ScrollViewer { Content = list, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, MaxHeight = Math.Max(30, height - 110 * scale), VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            var buttons = new WrapPanel();
            var read = new Button { Content = "全部已读", Padding = new Thickness(9, 4, 9, 4) };
            read.Click += (_, _) => { information.MarkRead(); hudPresentation.Clear(); hudDetail = hudPinned = false; QueueInformationSave(); TickAmbient(); RefreshUnifiedHud(); }; buttons.Children.Add(read);
            var pin = new Button { Content = hudPinned || ambient.Pinned ? "取消固定" : "固定", Padding = new Thickness(9, 4, 9, 4), Margin = new Thickness(6, 0, 0, 0) };
            pin.Click += (_, _) => { if (preferences.AmbientEnabled) { ambient.Pin(!ambient.Pinned); TickAmbient(); } else { hudPinned = !hudPinned; RefreshUnifiedHud(); } }; buttons.Children.Add(pin);
            if (notice.Source.StartsWith("system:", StringComparison.OrdinalIgnoreCase) || information.History.Any(x => x.Id == notice.Id && x.Category == "system"))
            {
                var reply = new Button { Content = "Windows 原通知／回复", Padding = new Thickness(9, 4, 9, 4), Margin = new Thickness(6, 0, 0, 0), ToolTip = "打开 Windows 通知中心，在原卡片使用应用提供的回复框。监听接口无法代发回复；未提供回复的通知只能查看。" };
                reply.Click += (_, _) => Native.OpenNotificationCenter(); buttons.Children.Add(reply);
            }
            stack.Children.Add(buttons);
        }
        return stack;
    }
}
