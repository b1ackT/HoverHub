using System.IO;
using System.Runtime.InteropServices;

namespace HoverHub.App;

internal static class ExplorerSelection
{
    internal static string[] Read(nint handle)
    {
        object? shell = null, windows = null;
        try
        {
            shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!); windows = ((dynamic)shell!).Windows();
            for (int i = 0; i < Math.Min(128, (int)((dynamic)windows).Count); i++)
            {
                object? window = null, document = null, selected = null;
                try
                {
                    window = ((dynamic)windows).Item(i); if ((nint)(long)((dynamic)window!).HWND != handle) continue;
                    document = ((dynamic)window!).Document; selected = ((dynamic)document!).SelectedItems();
                    var paths = new List<string>();
                    for (int j = 0; j < Math.Min(256, (int)((dynamic)selected!).Count); j++)
                    {
                        object item = ((dynamic)selected!).Item(j);
                        try { string path = (string)((dynamic)item).Path; if (Path.IsPathFullyQualified(path) && (File.Exists(path) || Directory.Exists(path))) paths.Add(path); }
                        finally { Release(item); }
                    }
                    return paths.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                }
                catch (Exception ex) when (ex is COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { }
                finally { Release(selected); Release(document); Release(window); }
            }
        }
        catch (Exception ex) when (ex is COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { }
        finally { Release(windows); Release(shell); }
        return [];
    }
    private static void Release(object? item) { if (item != null && Marshal.IsComObject(item)) Marshal.ReleaseComObject(item); }
}
