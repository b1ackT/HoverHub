using System.Windows;
using HoverHub.Core;
using Forms = System.Windows.Forms;

namespace HoverHub.App;

public partial class MainWindow
{
    private SystemNotificationService? notifications;
    private Forms.NotifyIcon? tray;
    private System.Drawing.Icon? trayIcon;
    private long unreadNotifications;
    private bool pendingNotificationPulse;

    private void InitializeNotifications()
    {
        notifications = new SystemNotificationService(Dispatcher);
        notifications.DetailsAdded += NotificationsReceived;
        notifications.ReadContent = preferences.NotificationContent;
        notifications.Changed += UpdateNotificationControls;
        notifications.Probe();
    }
    private void InitializeTray()
    {
        if (tray != null) return;
        var menu = new Forms.ContextMenuStrip();
        void Item(string title, string command, object? args = null) => menu.Items.Add(title, null,
            (_, _) => Dispatcher.BeginInvoke(async () => await ExecuteAsync(command, args)));
        Item("显示 / 隐藏", "overlay.toggle"); Item("偏好设置", "tray.settings");
        menu.Items.Add(new Forms.ToolStripSeparator()); Item("退出 HoverHub", "app.exit");
        trayIcon = CreateTrayIcon();
        tray = new Forms.NotifyIcon { Icon = trayIcon, Text = "HoverHub", Visible = true, ContextMenuStrip = menu };
        tray.MouseClick += (_, args) =>
        {
            if (args.Button == Forms.MouseButtons.Left) Dispatcher.BeginInvoke(async () => await ExecuteAsync("overlay.show"));
        };
    }
    private void RegisterNotificationCommands()
    {
        router.Register("notifications.status", "读取系统通知权限、监听状态和新通知计数", (r, ct) => OnUi(r, () =>
            CommandResult.Ok(r, "通知状态", new
            {
                enabled = preferences.ListenToNotifications, state = notifications?.State, access = notifications?.Access,
                transport = notifications?.Transport, received = notifications?.Received ?? 0, unread = unreadNotifications,
                syncs = notifications?.Syncs ?? 0, pendingPulse = pendingNotificationPulse, trayAvailable = tray?.Visible == true
            }), ct));
        router.Register("notifications.enable", "开关 Windows 新通知流光（首次需要系统授权）", async (r, ct) =>
        {
            if (r.String("value") is not ("on" or "off")) return CommandResult.Fail(r, "invalid_arguments", "value 应为 on 或 off。");
            return await Dispatcher.InvokeAsync(async () =>
            {
                preferences.ListenToNotifications = r.String("value") == "on"; preferences.Save();
                if (preferences.ListenToNotifications) await notifications!.StartAsync(true); else notifications!.Stop();
                UpdateNotificationControls();
                return preferences.ListenToNotifications && notifications!.State != "listening"
                    ? CommandResult.Fail(r, notifications.State, "系统通知尚未连接，请查看偏好页的权限说明。")
                    : CommandResult.Ok(r, preferences.ListenToNotifications ? "系统新通知已绑定边缘流光。" : "系统通知监听已关闭。");
            }).Task.Unwrap();
        });
        router.Register("notifications.refresh", "重新检查系统通知权限，不弹出授权请求", async (r, ct) =>
        {
            await Dispatcher.InvokeAsync(async () =>
            {
                if (preferences.ListenToNotifications) await notifications!.StartAsync(false); else notifications!.Probe();
            }).Task.Unwrap();
            return CommandResult.Ok(r, "已重新检查通知权限。");
        });
        router.Register("tray.settings", "从托盘打开偏好页", (r, ct) => OnUi(r, () =>
        { FinishLayoutEdit(false); SetModule("settings"); SetView("expanded"); ShowWithoutActivation(); return CommandResult.Ok(r, "已打开偏好。"); }, ct));
        router.Register("notifications.test", "发送一条 HoverHub 静音系统通知，验证通知到流光链路", (r, ct) => OnUi(r, () =>
        {
            try { DesktopToast.SendTest(); }
            catch (Exception ex) { FileLog.Write("toast.test", ex.ToString()); return CommandResult.Fail(r, "toast_unavailable", $"系统测试通知未发送（0x{ex.HResult:X8}）：{ex.Message}"); }
            return CommandResult.Ok(r, "已向 Windows 提交测试通知；由系统通知监听触发流光。");
        }, ct));
    }
    private void UpdateNotificationControls()
    {
        if (notifications == null || closing) return;
        NotificationToggleButton.Content = preferences.ListenToNotifications ? "关闭监听" : "连接系统通知";
        NotificationToggleButton.IsEnabled = notifications.State != "connecting";
        NotificationHint.Text = notifications.State switch
        {
            "listening" => $"已连接 Windows 通知 · 新通知 {notifications.Received} 条\n"+(preferences.NotificationContent?"已允许读取标题和正文。":"当前仅读取应用来源；需要消息内容时开启“读取通知标题和正文”。")+"启动前的旧通知不提醒。",
            "connecting" => "正在连接，请完成 Windows 通知访问授权…",
            "denied" => "Windows 未授权。请在系统通知访问设置中允许 HoverHub 后，点击重新检查。",
            "permission_required" => "需要 Windows 通知访问授权，请关闭监听后重新连接。",
            "identity_or_permission_required" => "系统未允许通知访问，或此环境要求带应用身份的安装包；当前尚未连接。",
            "unavailable" => "系统通知接口暂不可用，请点击重新检查；其他功能仍可使用。",
            _ => "连接后仅新通知触发流光，不读取正文，不上传、不清除系统通知。首次授权请在桌面完成。"
        };
    }
    private void NotificationsReceived(NotificationDetail[] details)
    {
        if (closing || !preferences.ListenToNotifications) return;
        foreach (var detail in details)
        {
            var entry = PublishInformation("system", detail.Source, detail.Title, detail.Body);
            if (entry.Level != "ignore") unreadNotifications++;
        }
        if (tray != null) tray.Text = unreadNotifications > 0 ? $"HoverHub · {unreadNotifications} 条新通知" : "HoverHub";
        UpdateSummary(); UpdateNotificationControls();
    }
    private void AcknowledgeNotifications()
    {
        unreadNotifications = 0; pendingNotificationPulse = false; if (tray != null) tray.Text = "HoverHub";
    }
    private static System.Drawing.Icon CreateTrayIcon()
    {
        using var bitmap = new System.Drawing.Bitmap(32, 32);
        using var graphics = System.Drawing.Graphics.FromImage(bitmap);
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        graphics.Clear(System.Drawing.Color.Transparent);
        using var surface = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(23, 25, 29));
        using var accent = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(122, 167, 255));
        using var font = new System.Drawing.Font("Segoe UI", 21, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Pixel);
        using var format = new System.Drawing.StringFormat { Alignment = System.Drawing.StringAlignment.Center, LineAlignment = System.Drawing.StringAlignment.Center };
        graphics.FillEllipse(surface, 0, 0, 32, 32); graphics.DrawString("H", font, accent, new System.Drawing.RectangleF(0, 0, 32, 32), format);
        nint handle = bitmap.GetHicon();
        try { return (System.Drawing.Icon)System.Drawing.Icon.FromHandle(handle).Clone(); }
        finally { DestroyIcon(handle); }
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool DestroyIcon(nint handle);
    private async void NotificationToggleClick(object sender, RoutedEventArgs e) =>
        await ExecuteAsync("notifications.enable", new { value = preferences.ListenToNotifications ? "off" : "on" });
    private void CleanupNotificationsAndTray()
    {
        notifications?.Dispose();
        if (tray != null) { tray.Visible = false; tray.ContextMenuStrip?.Dispose(); tray.Dispose(); tray = null; }
        trayIcon?.Dispose(); trayIcon = null;
    }
}
