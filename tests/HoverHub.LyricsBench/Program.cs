using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Markup;
using System.Xml.Linq;
using HoverHub.App;
using HoverHub.Core;

// Measures the actual WPF lyric renderer with original synthetic text. No music playback or HTTP.
internal sealed class BenchApplication : Application
{
    [STAThread]
    public static void Main()
    {
        if (Process.GetProcessesByName("HoverHub.App").Length != 0) throw new InvalidOperationException("请先退出 HoverHub。");
        var app = new BenchApplication();
        XNamespace ns = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        var source = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "AppResources.source.xaml"));
        var dictionary = new XElement(ns + "ResourceDictionary", new XAttribute(XNamespace.Xmlns + "x", "http://schemas.microsoft.com/winfx/2006/xaml"), source.Root!.Element(ns + "Application.Resources")!.Elements());
        app.Resources = (ResourceDictionary)XamlReader.Parse(dictionary.ToString()); app.Run();
    }
    protected override async void OnStartup(StartupEventArgs e)
    {
        string layoutFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HoverHub", "layout.json");
        byte[]? backup = File.Exists(layoutFile) ? File.ReadAllBytes(layoutFile) : null;
        MainWindow? window = null;
        try
        {
            window = new MainWindow(new CommandRouter());
            void Set(string name, object value) => typeof(MainWindow).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(window, value);
            void Invoke(string name, params object[] args) => typeof(MainWindow).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, args);
            object prefs = typeof(MainWindow).GetField("preferences", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(window)!;
            void Preference(string name, object value) => prefs.GetType().GetProperty(name)!.SetValue(prefs, value);
            Set("closing", true); // Suppress production polling; both phases share the same native window.
            Preference("ShowLyrics", false); Preference("ShowMetrics", false);
            Invoke("SetModule", "media", false); Invoke("SetView", "expanded", false);
            window.Width = 340; window.Height = 380; window.Left = 80; window.Top = 80;
            window.Show(); await Task.Delay(1200);
            var lines = Enumerable.Range(0, 500).Select(i => new LyricLine(i * .5, $"原创测试文字 {i:D3} · synthetic renderer sample")).ToArray();
            var results = new List<object>();
            using var process = Process.GetCurrentProcess();
            foreach (bool enabled in new[] { false, true, true, false })
            {
                Preference("ShowLyrics", enabled);
                Set("lyricsDocument", new LyricsDocument(enabled ? "synced" : "off", enabled ? lines : []));
                Set("lyricsTimeline", new MediaTimeline(0, 300, true, 1, DateTimeOffset.UtcNow));
                Invoke("RenderLyricsDocument"); Invoke("UpdateSummary");
                await Task.Delay(1800); // Warm JIT and WPF resources before measuring.
                GC.Collect(); GC.WaitForPendingFinalizers();
                process.Refresh(); double cpu = process.TotalProcessorTime.TotalMilliseconds;
                long managed = GC.GetTotalMemory(false), workingSet = process.WorkingSet64;
                var watch = Stopwatch.StartNew();
                await Task.Delay(6000);
                process.Refresh();
                double cpuMs = process.TotalProcessorTime.TotalMilliseconds - cpu;
                results.Add(new { enabled, elapsedMs = watch.Elapsed.TotalMilliseconds, cpuMs,
                    cpuPercentTotalMachine = cpuMs / watch.Elapsed.TotalMilliseconds / Environment.ProcessorCount * 100,
                    workingSetBytes = process.WorkingSet64, workingSetDelta = process.WorkingSet64 - workingSet,
                    managedBytes = GC.GetTotalMemory(false), managedDelta = GC.GetTotalMemory(false) - managed });
            }
            Console.WriteLine(JsonSerializer.Serialize(new { processorCount = Environment.ProcessorCount, syntheticLines = lines.Length,
                networkRequests = 0, note = "Actual WPF renderer only; excludes production polling and network. Two lines/second stress case.", results }, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); Environment.ExitCode = 1; }
        finally
        {
            window?.Close();
            if (backup != null) File.WriteAllBytes(layoutFile, backup);
            else if (File.Exists(layoutFile)) File.Delete(layoutFile);
            Shutdown();
        }
    }
}
