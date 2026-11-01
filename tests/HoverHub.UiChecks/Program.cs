using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Xml.Linq;
using HoverHub.App;
using HoverHub.Core;

internal sealed class UiChecks : Application
{
    [STAThread]
    public static void Main()
    {
        if (Process.GetProcessesByName("HoverHub.App").Length != 0) throw new InvalidOperationException("请先退出 HoverHub。");
        var app = new UiChecks();
        XNamespace ns = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        var source = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "AppResources.source.xaml"));
        app.Resources = (ResourceDictionary)XamlReader.Parse(new XElement(ns + "ResourceDictionary",
            new XAttribute(XNamespace.Xmlns + "x", "http://schemas.microsoft.com/winfx/2006/xaml"), source.Root!.Element(ns + "Application.Resources")!.Elements()).ToString());
        app.Run();
    }
    protected override async void OnStartup(StartupEventArgs e)
    {
        string originalLayout = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HoverHub", "layout.json");
        string isolatedData = Path.Combine(Path.GetTempPath(), "HoverHub-UiChecks-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(isolatedData); string layoutFile = Path.Combine(isolatedData, "layout.json");
        if (File.Exists(originalLayout)) File.Copy(originalLayout, layoutFile);
        typeof(MainWindow).Assembly.GetType("HoverHub.App.FileLog")!.GetProperty("TestDirectoryOverride", BindingFlags.Static | BindingFlags.NonPublic)!.SetValue(null, isolatedData);
        byte[]? backup = File.Exists(layoutFile) ? File.ReadAllBytes(layoutFile) : null;
        string informationFile = Path.Combine(Path.GetDirectoryName(layoutFile)!, "information-history.json");
        byte[]? informationBackup = File.Exists(informationFile) ? File.ReadAllBytes(informationFile) : null;
        string snapshotDirectory = Path.Combine(Environment.CurrentDirectory, "artifacts", "pulse-ui", DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
        MainWindow? window = null;
        try
        {
            var router = new CommandRouter(); window = new MainWindow(router);
            FieldInfo Field(string name) => typeof(MainWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!;
            T Get<T>(string name) => (T)Field(name).GetValue(window)!;
            object prefs = Get<object>("preferences");
            void Preference(string name, object value) => prefs.GetType().GetProperty(name)!.SetValue(prefs, value);
            void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
            async Task Call(string command, object? args = null)
            {
                var result = await router.ExecuteAsync(CommandRequest.Create(command, args)); Check(result.Success, result.Message);
            }
            async Task Snapshot(string name)
            {
                Directory.CreateDirectory(snapshotDirectory);
                await Call("ui.snapshot", new { path = Path.Combine(snapshotDirectory, name + ".png"), scale = "1" });
            }
            Field("closing").SetValue(window, true); // Start without production media polling.
            Preference("ShowLyrics", false); Preference("Animations", true); Preference("AutoCapsuleWidth", false);
            Preference("AmbientEnabled", false); Preference("InformationQuiet", false);
            window.Show(); await Task.Delay(700); Field("closing").SetValue(window, false);
            await Call("information.store", new { value = "off" }); await Call("information.clear");
            Get<Slider>("WindowOpacitySlider").Value = 72; await Task.Delay(450);
            Check(Math.Abs(window.Opacity - .72) < .001 && window.AllowsTransparency && Get<Border>("ShellBorder").BorderThickness.Left <= 1, "Window transparency slider or borderless panel did not apply.");
            Check(File.ReadAllText(layoutFile).Contains("\"WindowOpacityPercent\":72"), "Opacity slider did not persist.");
            await Call("ui.opacity.reset");
            await Task.Delay(280);
            Check(window.Opacity == 1, "Opacity reset did not restore visibility.");
            await Call("ui.corners", new { value = "37" });
            var lateButton = new Button { Content = "late control", Style = (Style)FindResource(typeof(Button)) }; lateButton.ApplyTemplate();
            Check(Math.Abs(((Border)VisualTreeHelper.GetChild(lateButton, 0)).CornerRadius.TopLeft - 2.96) < .01, "New controls did not inherit the configured corner ratio.");
            await Call("ui.corners", new { value = "100" });
            Console.WriteLine("PASS actual global opacity slider, persistence, reset and borderless layered panel");
            await Call("ui.module", new { value = "settings" });
            await Task.Delay(280);
            Check(Get<Slider>("WindowOpacitySlider").ActualHeight > 0, "The opacity control is missing from the settings layout.");
            await Call("ui.pulse.reset");
            await Call("ui.pulse.style", new { duration = "1600", brightness = "90", width = "5", trail = "35", laps = "2" });
            Get<Slider>("PulseRed").Value = 53; Get<Slider>("PulseGreen").Value = 230; Get<Slider>("PulseBlue").Value = 208;
            await Task.Delay(550);
            var style = (PulseStyle)prefs.GetType().GetProperty("NotificationPulse")!.GetValue(prefs)!;
            Check(style.Color == "#35E6D0" && style.Width == 5, "RGB slider changes did not save through the command route.");
            Get<Button>("PulseTestButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(50);
            var path = Get<System.Windows.Shapes.Path>("PulsePath");
            Check(path.Visibility == Visibility.Visible && path.StrokeThickness == 5 && ((SolidColorBrush)path.Stroke).Color == Color.FromRgb(53, 230, 208), "The test button did not start the configured effect.");
            await Snapshot("settings-test");
            await Task.Delay(1500); Check(path.Visibility == Visibility.Collapsed, "The effect did not end.");
            Get<Expander>("PulseExpander").IsExpanded = true;
            await Task.Delay(300); Get<Expander>("PulseExpander").BringIntoView();
            await Snapshot("custom-controls");
            Get<Button>("PulseToggleButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(50);
            Check(!((PulseStyle)prefs.GetType().GetProperty("NotificationPulse")!.GetValue(prefs)!).Enabled, "The effect toggle did not save.");
            Get<Button>("PulseTestButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(50);
            Check(path.Visibility == Visibility.Visible, "Manual preview was blocked by the automatic-effect switch.");
            foreach (string mode in new[] { "micro", "capsule" })
            {
                await Call("ui.mode", new { value = mode }); await Task.Delay(300);
                await Call("ui.pulse"); await Snapshot(mode);
            }
            foreach (string pattern in new[] { "top-down", "bottom-up" })
            {
                await Call("ui.pulse.style", new { pattern, screen = "on", timing = "laps", lapSeconds = "0.5", laps = "2" });
                await Call("ui.pulse"); await Task.Delay(150);
                var screens = ((IEnumerable<Window>)Get<object>("screenPulses")).ToArray();
                Check(screens.Length > 0 && screens.All(x => !x.IsHitTestVisible && !x.ShowActivated), "Screen glow did not create noninteractive windows: " + string.Join(';', screens.Select(x => $"{x.IsHitTestVisible}/{x.ShowActivated}")) + " count=" + screens.Length);
                var nativeType = typeof(MainWindow).Assembly.GetType("HoverHub.App.Native")!;
                foreach (var screen in screens)
                {
                    nint hwnd = new System.Windows.Interop.WindowInteropHelper(screen).Handle;
                    nint styleBits = (nint)nativeType.GetMethod("GetWindowLongPtrW", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [hwnd, -20])!;
                    Check((styleBits.ToInt64() & 0x08000020) == 0x08000020, "Screen glow did not retain native click-through and no-activation styles.");
                    var head = (System.Windows.Shapes.Path)((Canvas)screen.Content).Children[2];
                    var geometry = (PathGeometry)head.Data;
                    Check(geometry.Figures.Count == 2, "Screen geometry did not contain both sides.");
                    var figure = geometry.Figures[0];
                    var last = ((LineSegment)figure.Segments[0]).Point;
                    Check(pattern == "top-down" ? figure.StartPoint.Y < last.Y : figure.StartPoint.Y > last.Y, "Side glow travelled in the wrong direction.");
                    var rendered = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(screen.ActualWidth), (int)Math.Ceiling(screen.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                    rendered.Render(screen); var pixels = new byte[14 * 2 * 4];
                    rendered.CopyPixels(new Int32Rect(0, (int)screen.ActualHeight / 2, 14, 2), pixels, 14 * 4, 0);
                    Check(Enumerable.Range(0, pixels.Length / 4).Any(i => pixels[i * 4 + 3] > 0), "Screen edge did not actually render any visible pixels.");
                }
                await Task.Delay(1100);
                Check(!((IEnumerable<Window>)Get<object>("screenPulses")).Any() && path.Visibility == Visibility.Collapsed, "Screen glow did not close after two complete sweeps.");
            }
            await Call("ui.pulse.style", new { screen = "off", pattern = "orbit" });
            Console.WriteLine("PASS actual screen-edge windows, native click-through/no-activation, both sweep directions and finite cycle cleanup");
            Preference("CapsuleWidgets", new List<CapsuleWidget> { new() { Kind = "cpu" }, new() { Kind = "memory" }, new() { Kind = "node" } });
            await Call("hud.widgets.configure", new { scale = "on", font = "12", columns = "0", autoHeight = "on" });
            await Call("ui.metrics", new { value = "on" });
            await Call("ui.hud.fit", new { value = "off" });
            await Call("ui.mode", new { value = "capsule" });
            await Call("ui.scroll", new { value = "on" });
            await Task.Delay(1800);
            Check(Get<TranslateTransform>("widgetStripTranslate").X < -5, "Overflow text did not actually move.");
            Get<Button>("ScrollButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(100);
            Check(Get<TranslateTransform>("widgetStripTranslate").X == 0 && !(bool)prefs.GetType().GetProperty("ScrollOverflow")!.GetValue(prefs)!, "Scroll toggle did not stop and reset text.");
            double manualWidth = window.Width;
            Get<Button>("AutoWidthButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(400);
            Check(window.Width > manualWidth, "Automatic width did not accommodate the HUD text.");
            Get<Button>("AutoWidthButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(400);
            Check(Math.Abs(window.Width - manualWidth) < 1, "Disabling automatic width did not restore manual width.");
            await Call("ui.scroll", new { value = "on" });
            await Call("ui.motion", new { value = "off" });
            Check(Get<TranslateTransform>("widgetStripTranslate").X == 0, "Motion-off did not stop text scrolling.");
            Console.WriteLine("PASS actual HUD overflow movement, scroll button, automatic width button and manual width restoration");
            await Call("ui.motion", new { value = "on" });
            Preference("ShowLyrics", true);
            var mediaType = typeof(MainWindow).Assembly.GetType("HoverHub.App.MediaState")!;
            var mediaArray = Array.CreateInstance(mediaType, 1);
            mediaArray.SetValue(Activator.CreateInstance(mediaType, "lyric-check", "cloudmusic.exe", "原创滚动歌词测试歌曲", "HoverHub", "Paused", true, false, false, false, false, "test", 100d), 0);
            Field("mediaStates").SetValue(window, mediaArray);
            Field("lyricsSession").SetValue(window, "lyric-check");
            Field("lyricsDocument").SetValue(window, new LyricsDocument("synced", Lrc.Parse("[00:00.00]原创测试歌词，需要在有限宽度的胶囊中持续滚动显示完整内容，并验证不会被系统 HUD 覆盖。")));
            Field("lyricsTimeline").SetValue(window, new HoverHub.Core.MediaTimeline(5, 100, false, 1, DateTimeOffset.UtcNow));
            typeof(MainWindow).GetMethod("RenderLyricsDocument", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, null);
            var lyricWidget = new CapsuleWidget { Kind = "lyrics" }; Preference("CapsuleWidgets", new List<CapsuleWidget> { lyricWidget });
            await Call("ui.capsule.content", new { value = "lyrics" });
            await Task.Delay(1800);
            var lyricViews = Get<Dictionary<string, (TextBlock Label, TextBlock Value, Grid Viewport, TranslateTransform Transform)>>("widgetViews");
            Check(lyricViews[lyricWidget.Id].Value.Text.Contains("原创测试歌词") && lyricViews[lyricWidget.Id].Transform.X < -5, "Capsule lyrics were hidden by HUD settings or did not scroll.");
            await Snapshot("scrolling-lyrics");
            await Call("ui.motion", new { value = "off" });
            Console.WriteLine("PASS actual capsule lyric selection and overflow movement with synthetic original lyrics");
            var diagnosticType = typeof(MainWindow).Assembly.GetType("HoverHub.App.FileLockWindow")!;
            var diagnostic = (Window)Activator.CreateInstance(diagnosticType, true)!;
            diagnostic.ShowActivated = false;
            Field("fileLockWindow").SetValue(window, diagnostic);
            try
            {
                diagnostic.Show();
                await Call("ui.opacity", new { value = "64" });
                Check(Math.Abs(diagnostic.Opacity - .64) < .001 && diagnostic.WindowStyle == WindowStyle.None, "The diagnostic window did not follow global opacity or borderless styling.");
                string fixture = Path.Combine(snapshotDirectory, "diagnostic-fixture.txt"); File.WriteAllText(fixture, "original test file");
                await (Task)diagnosticType.GetMethod("QueryAsync", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(diagnostic, [fixture])!;
                var reportText = (TextBox)diagnosticType.GetField("report", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(diagnostic)!;
                Check(reportText.Text.Contains("已检查 1 个文件"), "The diagnostic window did not render query results.");
                var forceButton = (Button)diagnosticType.GetField("forceEnd", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(diagnostic)!;
                Check(!forceButton.IsEnabled, "Force-end was enabled without a selected file owner.");
                diagnostic.UpdateLayout();
                var diagnosticBitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)diagnostic.ActualWidth, (int)diagnostic.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                diagnosticBitmap.Render(diagnostic);
                var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder(); encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(diagnosticBitmap));
                using var png = File.Create(Path.Combine(snapshotDirectory, "file-diagnostics.png")); encoder.Save(png);
                var monitorType = typeof(MainWindow).Assembly.GetType("HoverHub.App.ExplorerDeleteMonitor")!;
                bool MatchTitle(string text) => (bool)monitorType.GetMethod("IsFileInUseTitle", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [text])!;
                Check(MatchTitle("File In Use") && MatchTitle("文件正在使用") && !MatchTitle("Access denied"), "Explorer recognition accepted generic permission errors or missed localized lock dialogs.");
                var matched = (string[])monitorType.GetMethod("MatchPaths", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [new[] { fixture, fixture + ".other" }, "diagnostic-fixture.txt 已在其他程序中打开"])!;
                Check(matched.Length == 1 && matched[0] == fixture, "Explorer filename matching targeted an unrelated file.");
                var parent = new Window { Width = 360, Height = 180, Left = 30, Top = 30, ShowActivated = false, ShowInTaskbar = false, Title = "HoverHub attachment fixture" };
                try
                {
                    parent.Show();
                    nint parentHandle = new System.Windows.Interop.WindowInteropHelper(parent).Handle;
                    diagnosticType.GetMethod("ShowAttached", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(diagnostic, [parentHandle, new[] { fixture }]);
                    await Task.Delay(400);
                    Check((nint)diagnosticType.GetProperty("AttachedDialog", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(diagnostic)! == parentHandle, "Companion did not attach to its dialog.");
                    parent.Hide(); await Task.Delay(400); Check(!diagnostic.IsVisible, "Companion did not hide with its dialog.");
                    parent.Show(); await Task.Delay(400); Check(diagnostic.IsVisible, "Companion did not restore with its dialog.");
                }
                finally { parent.Close(); }
                await Task.Delay(400);
                Check((bool)diagnosticType.GetField("closed", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(diagnostic)!, "Companion did not close with its dialog.");
                Console.WriteLine("PASS localized Explorer recognition, filename boundary matching, companion attach/hide/restore/close and disabled force-end without an owner");
                Console.WriteLine("PASS actual file diagnostic window query/results and shared opacity");
            }
            finally { if (!(bool)diagnosticType.GetField("closed", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(diagnostic)!) diagnostic.Close(); Field("fileLockWindow").SetValue(window, null); await Call("ui.opacity.reset"); }
            Check(!Get<Button>("PulseTestButton").IsEnabled && path.Visibility == Visibility.Collapsed, "Disabling motion did not stop the effect or disable preview.");
            dynamic tray = Get<object>("tray");
            tray.ContextMenuStrip.Items[0].PerformClick(); await Task.Delay(100);
            Check(!window.IsVisible && (bool)tray.Visible, "Tray menu did not hide the panel while retaining its icon.");
            tray.ContextMenuStrip.Items[1].PerformClick(); await Task.Delay(100);
            Check(window.IsVisible && (string)prefs.GetType().GetProperty("Module")!.GetValue(prefs)! == "settings", "Tray settings menu did not restore the panel.");
            Console.WriteLine("PASS actual WPF RGB sliders, saved style, test button, toggle, finite animation and motion-off behavior");
            Console.WriteLine("PASS actual tray menu hide and restore settings callbacks");
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); Environment.ExitCode = 1; }
        finally
        {
            if (window != null)
            {
                typeof(MainWindow).GetField("closing", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(window, true);
                window.Close();
            }
            if (backup != null) File.WriteAllBytes(layoutFile, backup); else if (File.Exists(layoutFile)) File.Delete(layoutFile);
            if (informationBackup != null) File.WriteAllBytes(informationFile, informationBackup); else if (File.Exists(informationFile)) File.Delete(informationFile);
            Shutdown();
        }
    }
}
