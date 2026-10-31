using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

namespace HoverHub.App;

internal static class DesktopToast
{
    private const string AppId = "HoverHub.Desktop";
    internal static void SendTest()
    {
        RegisterShortcut();
        Marshal.ThrowExceptionForHR(SetCurrentProcessExplicitAppUserModelID(AppId));
        using (var key = Registry.CurrentUser.CreateSubKey(@"Software\Classes\AppUserModelId\" + AppId)) key.SetValue("DisplayName", "HoverHub");
        var xml = new XmlDocument();
        xml.LoadXml("<toast><visual><binding template='ToastGeneric'><text>HoverHub 系统通知测试</text><text>这是一条真实的 Windows 通知，用于验证通知与边缘流光连接。</text></binding></visual><audio silent='true'/></toast>");
        var notifier = ToastNotificationManager.CreateToastNotifier(AppId);
        notifier.Show(new ToastNotification(xml) { Tag = Guid.NewGuid().ToString("N")[..8], Group = "HoverHubTests", ExpirationTime = DateTimeOffset.Now.AddMinutes(2) });
    }
    private static void RegisterShortcut()
    {
        string linkPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "HoverHub.lnk");
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
        dynamic link = shell.CreateShortcut(linkPath);
        try
        {
            link.TargetPath = Environment.ProcessPath!; link.WorkingDirectory = AppContext.BaseDirectory; link.Description = "HoverHub 悬浮控制中心"; link.Save();
        }
        finally { Marshal.FinalReleaseComObject((object)link); Marshal.FinalReleaseComObject((object)shell); }
        var iid = typeof(IPropertyStore).GUID;
        Marshal.ThrowExceptionForHR(SHGetPropertyStoreFromParsingName(linkPath, 0, 2, ref iid, out var store));
        var key = new PropertyKey { Format = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), Id = 5 };
        var value = new PropVariant { Type = 31, Pointer = Marshal.StringToCoTaskMemUni(AppId) };
        try { Marshal.ThrowExceptionForHR(store.SetValue(ref key, ref value)); Marshal.ThrowExceptionForHR(store.Commit()); }
        finally { Marshal.FreeCoTaskMem(value.Pointer); Marshal.FinalReleaseComObject(store); }
    }
    [StructLayout(LayoutKind.Sequential)] private struct PropertyKey { public Guid Format; public uint Id; }
    [StructLayout(LayoutKind.Explicit, Size = 24)] private struct PropVariant
    { [FieldOffset(0)] public ushort Type; [FieldOffset(8)] public nint Pointer; }
    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
        [PreserveSig] int SetValue(ref PropertyKey key, ref PropVariant value);
        [PreserveSig] int Commit();
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHGetPropertyStoreFromParsingName(string path, nint bindContext, uint flags, ref Guid iid, out IPropertyStore store);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SetCurrentProcessExplicitAppUserModelID(string appId);
}
