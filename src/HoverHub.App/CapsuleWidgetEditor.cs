using System.Windows;
using System.Windows.Controls;
using HoverHub.Core;

namespace HoverHub.App;

public partial class MainWindow
{
    private bool syncingWidgetEditor;
    private sealed record WidgetEditorRow(string Id, string Label);
    private void UpdateWidgetEditor(string? selected = null)
    {
        if (!widgetReady) return;
        syncingWidgetEditor = true;
        selected ??= (CapsuleWidgetList.SelectedItem as WidgetEditorRow)?.Id;
        CapsuleWidgetPicker.ItemsSource = CapsuleWidgets.Catalog; if (CapsuleWidgetPicker.SelectedIndex < 0) CapsuleWidgetPicker.SelectedIndex = 0;
        CapsuleWidgetList.ItemsSource = Widgets.Select((x, i) => new WidgetEditorRow(x.Id, $"{i + 1}. {CapsuleWidgets.Catalog.First(d => d.Kind == x.Kind).Label} · 字号 ×{x.FontScale:F2} · 占 {x.Span} 列")).ToArray();
        CapsuleWidgetList.SelectedValue = selected;
        if (CapsuleWidgetList.SelectedIndex < 0 && Widgets.Count > 0) CapsuleWidgetList.SelectedIndex = 0;
        CapsuleFontSlider.Value = preferences.CapsuleBaseFont; CapsuleColumnsSlider.Value = preferences.CapsuleColumns;
        CapsuleScaleButton.Content = preferences.CapsuleScaleFont ? "字号随尺寸变化：开启" : "字号随尺寸变化：关闭";
        CapsuleHeightButton.Content = preferences.CapsuleAutoHeight ? "宽胶囊允许两行高度：开启" : "固定高度，字号适配";
        CapsuleWidgetLayoutLabel.Text = $"基础字号 {preferences.CapsuleBaseFont:F0} · {(preferences.CapsuleColumns == 0 ? "自动容量（宽度达到 480 后两行）" : preferences.CapsuleColumns + " 列")}";
        CapsuleHeightPresetLabel.Text = $"胶囊尺寸：{preferences.CapsuleWidth:F0} × {preferences.CapsuleHeight:F0} · " + (preferences.CapsuleRows == 1 ? "固定一行" : preferences.CapsuleRows == 2 ? "固定两行" : "自动行数");
        SyncSelectedWidget(); syncingWidgetEditor = false;
    }
    private void SyncSelectedWidget()
    {
        var item = Widgets.FirstOrDefault(x => x.Id == (CapsuleWidgetList.SelectedItem as WidgetEditorRow)?.Id);
        CapsuleWidgetFontSlider.IsEnabled = CapsuleWidgetSpanSlider.IsEnabled = CapsuleWidgetLabelButton.IsEnabled = item != null;
        if (item == null) { CapsuleWidgetDetailLabel.Text = "添加一个模块后可单独调整"; return; }
        CapsuleWidgetFontSlider.Value = item.FontScale; CapsuleWidgetSpanSlider.Value = item.Span;
        CapsuleWidgetLabelButton.Content = item.ShowLabel ? "此模块名称：显示" : "此模块名称：隐藏";
        CapsuleWidgetDetailLabel.Text = $"当前模块字号 ×{item.FontScale:F2}，"+(item.CustomWidth>0 ? $"手动宽度 {item.CustomWidth:F0}" : $"占 {item.Span} 列");
    }
    private void EnsureWidgetProvider(string kind)
    {
        if (kind is "download" or "upload") { preferences.ShowNetwork = true; if (kind == "download") preferences.ShowDownload = true; else preferences.ShowUpload = true; }
        if (kind is "node" or "delay") { preferences.ShowClash = true; _ = RefreshClashAsync(); }
        if (kind == "lyrics") { preferences.ShowLyrics = true; media.LyricsTracking = true; LyricsPanel.Visibility = Visibility.Visible; UpdateLyricsForMedia(); UpdatePreferenceLabels(); }
    }
    private void ApplyWidgetChanges(string? selected = null, bool save = true)
    {
        UpdateWidgetEditor(selected); RenderCapsuleWidgets(); UpdateSummary(); ResizeAppearance(true);
        if (save) preferences.Save();
    }
    private void RegisterCapsuleWidgetCommands()
    {
        router.Register("hud.widgets.resize","进入或退出逐模块拖动缩放",(r,ct)=>OnUi(r,()=>
        {
            if(r.String("value") is not ("on" or "off")) return CommandResult.Fail(r,"invalid_arguments","value 为 on/off。");
            SetWidgetResizeEditing(r.String("value")=="on");
            return CommandResult.Ok(r,"模块拖动模式已更新。",new { editing=widgetResizeEditing });
        },ct));
        router.Register("hud.widgets.open", "打开逐项模块编辑器", (r, ct) => OnUi(r, () =>
        {
            if (editingLayout) return EditInProgress(r);
            SetModule("settings"); SetView("expanded"); CapsuleWidgetExpander.IsExpanded = true; ShowWithoutActivation();
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
            {
                if (closing || !IsVisible || preferences.Module != "settings" || !CapsuleWidgetExpander.IsExpanded) return;
                double top = CapsuleWidgetExpander.TransformToAncestor(ModuleContent).Transform(new Point(0, 0)).Y;
                ContentScroll.ScrollToVerticalOffset(Math.Max(0, top - 4));
            });
            return CommandResult.Ok(r, "已打开胶囊模块编辑器。");
        }, ct));
        router.Register("hud.widgets.status", "读取逐项模块配置、布局与当前值", (r, ct) => OnUi(r, () => CommandResult.Ok(r, "模块状态", new
        { items = Widgets.Select(x => new { x.Id, x.Kind, x.FontScale, x.Span, x.ShowLabel,x.CustomWidth, value = x.Kind=="mailCode" ? "验证码仅在HUD显示" : WidgetValue(x.Kind) }), catalog = CapsuleWidgets.Catalog, layout = widgetLayout,resizeEditing=widgetResizeEditing,
            scale = preferences.CapsuleScaleFont, font = preferences.CapsuleBaseFont, columns = preferences.CapsuleColumns, autoHeight = preferences.CapsuleAutoHeight, rows = preferences.CapsuleRows, height = preferences.CapsuleHeight }), ct));
        router.Register("hud.widget.add", "添加一个数据模块，独立配置与排序", (r, ct) => OnUi(r, () =>
        {
            string kind = r.String("kind") ?? "";
            if (!CapsuleWidgets.Known(kind) || Widgets.Count >= 32) return CommandResult.Fail(r, "invalid_arguments", "请选择有效模块；最多 32 个。");
            var item = new CapsuleWidget { Kind = kind }; Widgets.Add(item); EnsureWidgetProvider(kind); ApplyWidgetChanges(item.Id);
            return CommandResult.Ok(r, "已添加模块。", item);
        }, ct));
        router.Register("hud.widget.remove", "移除指定模块实例", (r, ct) => OnUi(r, () =>
        {
            var item = Widgets.FirstOrDefault(x => x.Id == r.String("id"));
            if (item == null) return CommandResult.Fail(r, "not_found", "模块已不存在。");
            Widgets.Remove(item); ApplyWidgetChanges(); return CommandResult.Ok(r, "模块已移除。");
        }, ct));
        router.Register("hud.widget.move", "将模块移动到从 0 开始的位置", (r, ct) => OnUi(r, () =>
        {
            var item = Widgets.FirstOrDefault(x => x.Id == r.String("id"));
            if (item == null || !TryNumber(r, "index", out double index) || index != Math.Truncate(index) || index < 0 || index >= Widgets.Count) return CommandResult.Fail(r, "invalid_arguments", "请提供模块 ID 和有效 index。");
            Widgets.Remove(item); Widgets.Insert((int)index, item); ApplyWidgetChanges(item.Id); return CommandResult.Ok(r, "模块顺序已保存。");
        }, ct));
        router.Register("hud.widget.configure", "单独设置 fontScale 0.75–2、span 1–6、label on/off", (r, ct) => OnUi(r, () =>
        {
            var item = Widgets.FirstOrDefault(x => x.Id == r.String("id"));
            if (item == null) return CommandResult.Fail(r, "not_found", "模块已不存在。");
            if (r.String("fontScale") != null && (!TryNumber(r, "fontScale", out double scale) || scale is < .75 or > 2)) return CommandResult.Fail(r, "invalid_arguments", "fontScale 为 0.75–2。");
            if (r.String("span") != null && (!TryNumber(r, "span", out double span) || span != Math.Truncate(span) || span is < 1 or > 6)) return CommandResult.Fail(r, "invalid_arguments", "span 为整数 1–6。");
            if (r.String("label") is string label && label is not ("on" or "off")) return CommandResult.Fail(r, "invalid_arguments", "label 为 on/off。");
            if (TryNumber(r, "fontScale", out double font)) item.FontScale = font;
            if (TryNumber(r, "span", out double columns)) item.Span = (int)columns;
            if (r.String("label") is string show) item.ShowLabel = show == "on";
            ApplyWidgetChanges(item.Id); return CommandResult.Ok(r, "此模块配置已保存。");
        }, ct));
        router.Register("hud.height.preset", "胶囊行数、高度与配套字号预设，或恢复自动", (r, ct) => OnUi(r, () =>
        {
            if (editingLayout) return EditInProgress(r);
            string? preset = r.String("value");
            if (preset is not ("one" or "two" or "auto")) return CommandResult.Fail(r, "invalid_arguments", "value 为 one/two/auto。");
            preferences.CapsuleRows = preset == "one" ? 1 : preset == "two" ? 2 : 0;
            preferences.CapsuleHeight = preset == "two" ? 56 : 40;
            preferences.CapsuleAutoHeight = preset == "auto";
            preferences.CapsuleBaseFont = preset == "one" ? 13 : 12;
            preferences.CapsuleScaleFont = preset == "auto";
            if (preset != "auto") { preferences.CapsuleWidth = preset == "one" ? 280 : 320; preferences.AutoCapsuleWidth = false; }
            ApplyWidgetChanges();
            return CommandResult.Ok(r, "胶囊高度与配套字号已保存。", new { rows = preferences.CapsuleRows, height = preferences.CapsuleHeight, font = preferences.CapsuleBaseFont, scale = preferences.CapsuleScaleFont });
        }, ct));
        router.Register("hud.widgets.configure", "设置整体字体、自动字号、列数与内容高度", (r, ct) => OnUi(r, () =>
        {
            if (r.String("font") != null && (!TryNumber(r, "font", out double font) || font is < 10 or > 28)) return CommandResult.Fail(r, "invalid_arguments", "font 为 10–28。");
            if (r.String("columns") != null && (!TryNumber(r, "columns", out double columns) || columns != Math.Truncate(columns) || columns is < 0 or > 6)) return CommandResult.Fail(r, "invalid_arguments", "columns 为 0–6，0 自动。");
            foreach (string key in new[] { "scale", "autoHeight" }) if (r.String(key) is string value && value is not ("on" or "off")) return CommandResult.Fail(r, "invalid_arguments", key + " 为 on/off。");
            if (TryNumber(r, "font", out double number)) preferences.CapsuleBaseFont = number;
            if (TryNumber(r, "columns", out double count)) preferences.CapsuleColumns = (int)count;
            if (r.String("scale") is string scaling) preferences.CapsuleScaleFont = scaling == "on";
            if (r.String("autoHeight") is string auto) preferences.CapsuleAutoHeight = auto == "on";
            ApplyWidgetChanges(); return CommandResult.Ok(r, "模块布局设置已保存。");
        }, ct));
    }
    private async void CapsuleHeightPresetClick(object sender, RoutedEventArgs e)
    { if (sender is Button { Tag: string preset }) await ExecuteAsync("hud.height.preset", new { value = preset }); }
    private async void CapsuleWidgetAddClick(object sender, RoutedEventArgs e)
    { if (CapsuleWidgetPicker.SelectedItem is CapsuleWidgetDefinition item) await ExecuteAsync("hud.widget.add", new { kind = item.Kind }); }
    private async void CapsuleWidgetActionClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string action } || CapsuleWidgetList.SelectedItem is not WidgetEditorRow item) return;
        if (action == "remove") await ExecuteAsync("hud.widget.remove", new { id = item.Id });
        else { int index = Widgets.FindIndex(x => x.Id == item.Id) + (action == "up" ? -1 : 1); if (index >= 0 && index < Widgets.Count) await ExecuteAsync("hud.widget.move", new { id = item.Id, index = index.ToString() }); }
    }
    private void CapsuleWidgetSelected(object sender, SelectionChangedEventArgs e)
    { if (widgetReady && !syncingWidgetEditor) { syncingWidgetEditor = true; SyncSelectedWidget(); syncingWidgetEditor = false; } }
    private void CapsuleWidgetSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!widgetReady || syncingWidgetEditor || !IsLoaded) return;
        preferences.CapsuleBaseFont = CapsuleFontSlider.Value; preferences.CapsuleColumns = (int)CapsuleColumnsSlider.Value;
        if (Widgets.FirstOrDefault(x => x.Id == (CapsuleWidgetList.SelectedItem as WidgetEditorRow)?.Id) is { } item)
        { item.FontScale = CapsuleWidgetFontSlider.Value; item.Span = (int)CapsuleWidgetSpanSlider.Value; }
        ApplyWidgetChanges(save: false); QueueInformationSave();
    }
    private async void CapsuleWidgetToggleClick(object sender, RoutedEventArgs e)
    {
        if (sender == CapsuleScaleButton) await ExecuteAsync("hud.widgets.configure", new { scale = preferences.CapsuleScaleFont ? "off" : "on" });
        else if (sender == CapsuleHeightButton) await ExecuteAsync("hud.widgets.configure", new { autoHeight = preferences.CapsuleAutoHeight ? "off" : "on" });
        else if (Widgets.FirstOrDefault(x => x.Id == (CapsuleWidgetList.SelectedItem as WidgetEditorRow)?.Id) is { } item) await ExecuteAsync("hud.widget.configure", new { id = item.Id, label = item.ShowLabel ? "off" : "on" });
    }
}
