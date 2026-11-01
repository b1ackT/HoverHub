using System.IO;
using System.Windows;
using HoverHub.Core;

namespace HoverHub.App;

public partial class App : Application
{
    private Mutex? instance;
    private PipeServer? server;
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        instance = new Mutex(false, @"Local\" + LocalEndpoint.PipeName);
        bool owns;
        try { owns = instance.WaitOne(0); } catch (AbandonedMutexException) { owns = true; }
        if (!owns)
        {
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                await LocalEndpoint.SendAsync(CommandRequest.Create("overlay.show"), timeout.Token);
            }
            catch (Exception ex) when (ex is IOException or OperationCanceledException or UnauthorizedAccessException)
            { FileLog.Write("startup", ex.Message); }
            instance.Dispose(); instance = null; Shutdown(); return;
        }
        var router = new CommandRouter();
        var window = new MainWindow(router);
        MainWindow = window;
        server = new PipeServer(router);
        server.TransportError += message => FileLog.Write("transport", message);
        window.Show();
        server.Start();
        DispatcherUnhandledException += (_, args) =>
        {
            FileLog.Write("unhandled", args.Exception.ToString());
            // Leave unexpected UI exceptions visible to diagnostics rather than swallowing corrupt state.
        };
    }

    public async Task ExitAsync()
    {
        if (server != null) { await server.DisposeAsync(); server = null; }
        Shutdown();
    }
    protected override void OnExit(ExitEventArgs e)
    {
        if (instance != null) { instance.ReleaseMutex(); instance.Dispose(); }
        base.OnExit(e);
    }
}

internal static class FileLog
{
    internal static string? TestDirectoryOverride { get; set; }
    internal static string DirectoryPath => TestDirectoryOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HoverHub");
    private static readonly object Gate = new();
    internal static void Write(string category, string message)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(DirectoryPath);
                var path = Path.Combine(DirectoryPath, "diagnostics.log");
                if (File.Exists(path) && new FileInfo(path).Length > 2 * 1024 * 1024) File.Move(path, path + ".previous", true);
                File.AppendAllText(path, $"{DateTimeOffset.Now:O} [{category}] {message}{Environment.NewLine}");
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
