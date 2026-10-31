using System.Runtime.InteropServices;
using System.Windows.Threading;
using HoverHub.Core;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace HoverHub.App;

internal sealed record NotificationDetail(string Source, string Title, string Body);

internal sealed class SystemNotificationService : IDisposable
{
    private readonly Dispatcher dispatcher;
    private readonly DispatcherTimer timer = new();
    private readonly NotificationTracker tracker = new();
    private UserNotificationListener? listener;
    private CancellationTokenSource? cancellation;
    private bool subscribed, busy;
    private int generation;
    internal bool Enabled { get; private set; }
    internal string State { get; private set; } = "off";
    internal string Access { get; private set; } = "unknown";
    internal string Transport { get; private set; } = "none";
    internal long Received { get; private set; }
    internal long Syncs { get; private set; }
    internal event Action<int>? Added;
    internal event Action<NotificationDetail[]>? DetailsAdded;
    internal bool ReadContent { get; set; }
    internal event Action? Changed;

    internal SystemNotificationService(Dispatcher dispatcher)
    {
        this.dispatcher = dispatcher;
        timer.Tick += async (_, _) => await SyncAsync(generation);
    }
    internal void Probe()
    {
        try { listener ??= UserNotificationListener.Current; Access = listener.GetAccessStatus().ToString(); State = "off"; }
        catch (Exception ex) { State = FailureState(ex); Access = "unavailable"; }
        Changed?.Invoke();
    }
    internal async Task StartAsync(bool requestAccess)
    {
        Stop(); Enabled = true; int epoch = generation;
        cancellation = new(); State = "connecting"; Changed?.Invoke();
        try
        {
            while (busy) { await Task.Delay(10); if (epoch != generation) return; }
            listener ??= UserNotificationListener.Current;
            var access = listener.GetAccessStatus();
            if (requestAccess && access != UserNotificationListenerAccessStatus.Allowed) access = await listener.RequestAccessAsync();
            if (epoch != generation) return;
            Access = access.ToString();
            if (access != UserNotificationListenerAccessStatus.Allowed)
            { State = access == UserNotificationListenerAccessStatus.Denied ? "denied" : "permission_required"; Changed?.Invoke(); return; }
            // Unpackaged Windows apps can enumerate notifications while event subscription fails.
            try { listener.NotificationChanged += NotificationChanged; subscribed = true; Transport = "events"; }
            catch (Exception ex) when (ex is COMException or UnauthorizedAccessException or InvalidOperationException) { Transport = "polling"; }
            await SyncAsync(epoch);
            if (epoch != generation || State != "listening") return;
            timer.Interval = TimeSpan.FromSeconds(subscribed ? 10 : 2); timer.Start();
        }
        catch (Exception ex)
        {
            if (epoch != generation) return;
            State = FailureState(ex); Changed?.Invoke();
        }
    }
    private void NotificationChanged(UserNotificationListener sender, UserNotificationChangedEventArgs args) =>
        dispatcher.BeginInvoke(async () => await SyncAsync(generation));
    private async Task SyncAsync(int epoch)
    {
        if (!Enabled || busy || listener == null || cancellation == null || epoch != generation) return;
        busy = true;
        try
        {
            Access = listener.GetAccessStatus().ToString();
            if (listener.GetAccessStatus() != UserNotificationListenerAccessStatus.Allowed)
            { State = "denied"; timer.Stop(); tracker.Reset(); Changed?.Invoke(); return; }
            var snapshot = await listener.GetNotificationsAsync(NotificationKinds.Toast).AsTask(cancellation.Token)
                .WaitAsync(TimeSpan.FromSeconds(5), cancellation.Token);
            if (!Enabled || epoch != generation) return;
            var stamps = new List<NotificationStamp>();
            foreach (var notification in snapshot)
            {
                try { stamps.Add(new(notification.Id, notification.CreationTime.UtcTicks)); }
                catch (Exception) { /* A notification can disappear while being enumerated. */ }
            }
            Syncs++; var added = tracker.ObserveNew(stamps); int count = added.Length;
            State = "listening";
            if (count > 0)
            {
                var details = new List<NotificationDetail>();
                foreach (var notification in snapshot)
                {
                    try
                    {
                        if (!added.Contains(new(notification.Id, notification.CreationTime.UtcTicks))) continue;
                        string app = notification.AppInfo.DisplayInfo.DisplayName;
                        string source = "system:" + notification.AppInfo.AppUserModelId;
                        string title = app + " · 新通知", body = "收到 Windows 通知";
                        if (ReadContent)
                        {
                            var binding = notification.Notification.Visual.GetBinding(KnownNotificationBindings.ToastGeneric);
                            var lines = binding?.GetTextElements().Select(x => x.Text).ToArray() ?? [];
                            if (lines.Length > 0) title = app + " · " + lines[0];
                            body = string.Join("\n", lines.Skip(1));
                        }
                        details.Add(new(source, title, body));
                    }
                    catch (Exception) { details.Add(new("system:unknown", "Windows 新通知", "通知内容不可读取")); }
                }
                Received += count; Added?.Invoke(count); DetailsAdded?.Invoke(details.ToArray());
            }
            Changed?.Invoke();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (epoch != generation) return;
            timer.Stop(); State = FailureState(ex); Changed?.Invoke();
        }
        finally { busy = false; }
    }
    private static string FailureState(Exception ex) => ex.HResult is unchecked((int)0x80073D54) or unchecked((int)0x80070005)
        ? "identity_or_permission_required" : "unavailable";
    internal void Stop()
    {
        generation++; timer.Stop(); Enabled = false; cancellation?.Cancel(); cancellation?.Dispose(); cancellation = null;
        if (subscribed && listener != null) { try { listener.NotificationChanged -= NotificationChanged; } catch (Exception) { } }
        subscribed = false; Transport = "none"; tracker.Reset(); State = "off"; Changed?.Invoke();
    }
    public void Dispose() => Stop();
}
