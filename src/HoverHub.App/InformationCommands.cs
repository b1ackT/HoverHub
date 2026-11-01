using System.IO;
using HoverHub.Core;

namespace HoverHub.App;

public partial class MainWindow
{
    private void RegisterInformationCommands()
    {
        router.Register("information.snapshot", "导出当前重要信息小胶囊 PNG", (r, ct) => OnUi(r, () =>
        {
            string? path = r.String("path");
            if (path == null || !Path.IsPathFullyQualified(path) || !path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) return CommandResult.Fail(r, "invalid_path", "需要 PNG 完整路径。");
            if (!IsVisible || !unifiedActive) return CommandResult.Fail(r, "not_visible", "当前没有显示重要信息。");
            UpdateLayout();
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(UnifiedHudHost.ActualWidth), (int)Math.Ceiling(UnifiedHudHost.ActualHeight), 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            bitmap.Render((System.Windows.Media.Visual?)notificationHud?.Content ?? UnifiedHudHost); var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder(); encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
            using var file = new FileStream(path, FileMode.CreateNew); encoder.Save(file); return CommandResult.Ok(r, "重要信息预览已保存。");
        }, ct));
        router.Register("information.publish", "按来源规则发布信息（本机）", (r, ct) => OnUi(r, () =>
        {
            string category = r.String("category") ?? "manual", source = r.String("source") ?? category;
            InformationRule? forced = null;
            if (r.String("level") is string level)
            {
                double seconds = preferences.InformationSeconds;
                if (r.String("seconds") != null && !TryNumber(r, "seconds", out seconds)) return CommandResult.Fail(r, "invalid_arguments", "seconds 无效。");
                forced = new(level, seconds); if (!forced.IsValid) return CommandResult.Fail(r, "invalid_arguments", "level 为 basic/important/ignore，seconds 为 1–120。");
            }
            return CommandResult.Ok(r, "信息已进入分层机制。", PublishInformation(category, source, r.String("title") ?? "HoverHub", r.String("body") ?? "", forced));
        }, ct));
        router.Register("information.rule", "设置来源或类别的分层及滞留时长", (r, ct) => OnUi(r, () =>
        {
            string? source = r.String("source");
            if (source is not { Length: > 0 and <= 160 } || !TryNumber(r, "seconds", out double seconds)) return CommandResult.Fail(r, "invalid_arguments", "请提供来源与秒数。");
            var rule = new InformationRule(r.String("level") ?? "", seconds);
            if (!rule.IsValid) return CommandResult.Fail(r, "invalid_arguments", "level 为 basic/important/ignore，seconds 为 1–120。");
            preferences.InformationRules[source] = rule; preferences.Save(); UpdateInformationControls(); return CommandResult.Ok(r, "来源规则已保存。");
        }, ct));
        router.Register("information.status", "读取信息规则、当前重要信息与队列", (r, ct) => OnUi(r, () => CommandResult.Ok(r, "信息状态", new
        { visible = 1, rules = preferences.InformationRules, active = information.History.Where(x => x.Id == unifiedNotice?.Id).ToArray(), queued = 0, unread = AmbientPending.Sum(x => x.Count), presentation = "independent_notification_and_edge", historyCount = information.History.Count,
            store = preferences.StoreInformationHistory, notificationContent = preferences.NotificationContent, overlayVisible = IsVisible && unifiedNotice != null }), ct));
        router.Register("information.history", "查阅最近 200 条本机信息，可按 level 过滤", (r, ct) => OnUi(r, () => CommandResult.Ok(r, "信息历史", information.History.Where(x => r.String("level") == null || x.Level == r.String("level")).Reverse().ToArray()), ct));
        router.Register("information.dismiss", "关闭指定重要信息", (r, ct) => OnUi(r, () =>
        { information.Dismiss(r.String("id") ?? ""); hudPresentation.Remove(r.String("id") ?? ""); hudDetail = false; RenderInformation(); QueueInformationSave(); return CommandResult.Ok(r, "信息已关闭。"); }, ct));
        router.Register("information.settings", "设置默认滞留秒数；旧 visible 参数兼容，始终一个主 HUD", (r, ct) => OnUi(r, () =>
        {
            if (!TryNumber(r, "visible", out double visible) || visible != Math.Truncate(visible) || visible is < 1 or > 5 || !TryNumber(r, "seconds", out double seconds) || seconds is < 1 or > 120)
                return CommandResult.Fail(r, "invalid_arguments", "visible 为整数 1–5，seconds 为 1–120。");
            preferences.InformationVisible = 1; preferences.InformationSeconds = seconds; preferences.Save(); UpdateInformationControls(); RenderInformation(); return CommandResult.Ok(r, "滞留时长已保存；共享 HUD 始终使用一个容器。");
        }, ct));
        foreach (string command in new[] { "information.store", "information.content" })
            router.Register(command, "开关本机信息历史或系统通知正文读取", (r, ct) => OnUi(r, () =>
            {
                if (r.String("value") is not ("on" or "off")) return CommandResult.Fail(r, "invalid_arguments", "value 为 on/off。");
                bool on = r.String("value") == "on";
                if (r.Command == "information.store")
                {
                    preferences.StoreInformationHistory = on;
                    if (!on && File.Exists(InformationHistoryPath)) File.Delete(InformationHistoryPath);
                    else if (on) SaveInformationHistory();
                }
                else { preferences.NotificationContent = on; if (notifications != null) notifications.ReadContent = on; }
                preferences.Save(); UpdateInformationControls(); return CommandResult.Ok(r, "信息偏好已保存。");
            }, ct));
        router.Register("information.clear", "清空本机信息历史与当前提示", (r, ct) => OnUi(r, () =>
        { information.Clear(); hudPresentation.Clear(); hudDetail = hudPinned = false; TickAmbient(); RenderInformation(); SaveInformationHistory(); historyRenderKey = ""; RenderInformationHistory(); return CommandResult.Ok(r, "信息历史已清空。"); }, ct));
    }
}
