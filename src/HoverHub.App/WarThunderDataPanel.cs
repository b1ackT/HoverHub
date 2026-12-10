using System.Globalization;
using HoverHub.Core;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace HoverHub.App;
public partial class MainWindow
{
    private string warThunderRawKey = "", warThunderUiMapKey = "";
    private readonly Dictionary<string,TextBlock> warThunderRawViews=[];
    private readonly Queue<HoverHub.Core.WarThunderHudEvent> warThunderUiRecords = new();
    private bool WarThunderValuesReady => warThunderEnabled && warThunderSnapshot?.Connected == true && warThunderSnapshot.Vehicle.Valid;
    private static string WtMach(double? value) => value?.ToString("0.00",CultureInfo.InvariantCulture) ?? "—";
    private static string WtNumber(double? value) => value?.ToString("0.#",CultureInfo.InvariantCulture) ?? "—";
    private bool WtAir => warThunderEnabled && WarThunderFlight.Available(warThunderSnapshot);
    private WarThunderFlight WtFlight => WarThunderFlight.Read(warThunderEnabled ? warThunderSnapshot : null);
    private static string WtUnit(double? value, string unit) => WtNumber(value) + (value.HasValue ? " " + unit : "");
    private string WtAirSummary(bool two)
    {
        var f = WtFlight;
        return "IAS " + WtNumber(f.Ias) + " · " + WtUnit(f.Altitude, "m") + (two ? "\nM " + WtMach(f.Mach) + " · " + WtUnit(f.Load, "G") : "");
    }
    private string WtVehicle => WarThunderValuesReady ? warThunderSnapshot!.Vehicle.Type == "tankModels/ussr_t_90m_2020" ? "T‑90M" : warThunderSnapshot.Vehicle.Type.Split('/').LastOrDefault() ?? "未知载具" : WtAir?"飞行 state 可用 · 机型未知":"等待载具数据";
    private string WtConnection => !warThunderEnabled ? "已停止 · 点击连接读取当前载具" : warThunderSnapshot?.Connected != true ? "8111 暂不可用 · 等待连接" : !WarThunderValuesReady ? WtAir?"state 飞行数据可用 · indicators 无效，机型／座舱仪表不可用":"8111 已连接 · 等待有效载具数据" : warThunderTestDrive ? radar.Connected ? "当前已核对试驾 · 实时数据" : "当前试驾数据暂停 · 画面冻结" : "自身数据 · 目标提示未启用";
    private string WtCrew => WarThunderValuesReady ? WtNumber(warThunderSnapshot!.Vehicle.Crew is >=0?warThunderSnapshot.Vehicle.Crew:null) + "/" + WtNumber(warThunderSnapshot.Vehicle.TotalCrew is >=0?warThunderSnapshot.Vehicle.TotalCrew:null) : "—";
    private string WtKills => warThunderEnabled && warThunderTestDrive ? radar.Kills.Count.ToString() : "未启用";
    private void UpdateWarThunderMiniHud()
    {
        MiniMediaTitle.Text = "War Thunder · " + WtVehicle; MiniMediaArtist.Text = WtConnection;
        var v = WarThunderValuesReady ? warThunderSnapshot!.Vehicle : null;
        MiniHudMetrics.Text = "转速 " + WtNumber(v?.Rpm) + "    待发 " + WtNumber(v?.ReadyAmmo) + "\n乘员 " + WtCrew + "    击毁 " + WtKills;
        if (WtAir) MiniHudMetrics.Text = WtAirSummary(true);
        if(copilotCaption.Length>0 && DateTimeOffset.UtcNow<copilotCaptionUntil) MiniHudMetrics.Text=copilotCaption;
        if(string.IsNullOrEmpty(copilotCaption) || DateTimeOffset.UtcNow>=copilotCaptionUntil)MiniHudMetrics.Text=WtSelectedSummary(true);
        MiniHudMetrics.ToolTip = WtConnection;
    }
    private void UpdateWarThunderCapsule()
    {
        if (preferences.Module != "warthunder") return;
        CapsuleWidgetViewport.Visibility = Visibility.Collapsed; SummaryText.Visibility = Visibility.Collapsed; WarThunderCapsuleText.Visibility = Visibility.Visible;
        var v = WarThunderValuesReady ? warThunderSnapshot!.Vehicle : null;
        bool two = !miniHudActive && (preferences.CapsuleRows == 2 || preferences.CapsuleRows == 0 && (preferences.AutoCapsuleWidth ? WidgetAutomaticWidth() : preferences.CapsuleWidth) >= 480);
        WarThunderCapsuleText.FontSize = Math.Min(preferences.CapsuleBaseFont, (Math.Max(32,preferences.CapsuleHeight)-8)/(two ? 3 : 1.5));
        WarThunderCapsuleText.Text = v == null ? "WT · " + (warThunderEnabled ? "等待载具数据" : "点击连接")
            : "WT · " + WtNumber(v.Rpm) + "转 · " + WtNumber(v.ReadyAmmo) + "发" + (two ? "\n乘员 " + WtCrew + " · 击毁 " + WtKills : " · " + WtCrew);
        if (WtAir) WarThunderCapsuleText.Text = WtAirSummary(two);
        WarThunderCapsuleText.Text=WtSelectedSummary(two,true);
        WarThunderCapsuleText.Inlines.Clear();
        var selectedFields=WtCapsuleFields().Take(WtCompactFieldLimit).ToArray();
        for(int i=0;i<selectedFields.Length;i++)
        {
            if(i>0)WarThunderCapsuleText.Inlines.Add(new System.Windows.Documents.Run(two && i==(selectedFields.Length+1)/2?"\n":" · "));
            WarThunderCapsuleText.Inlines.Add(new System.Windows.Documents.Run(WtFieldCaption(selectedFields[i],true))
            { FontSize=Math.Min(WarThunderCapsuleText.FontSize*selectedFields[i].FontScale,(Math.Max(32,preferences.CapsuleHeight)-8)/(two?3:1.5)) });
        }
        if(selectedFields.Length==0)WarThunderCapsuleText.Text="WT · 未添加胶囊组件";
        if(PlayerStatsCapsuleCaption.Length>0) WarThunderCapsuleText.Text=PlayerStatsCapsuleCaption;
        if(copilotCaption.Length>0 && DateTimeOffset.UtcNow<copilotCaptionUntil) WarThunderCapsuleText.Text=copilotCaption.Split(['。','！','？'])[0];
        WarThunderCapsuleText.ToolTip = copilotCaption.Length>0 && DateTimeOffset.UtcNow<copilotCaptionUntil ? copilotCaption : PlayerStatsCapsuleCaption.Length>0 ? PlayerStatsCapsuleToolTip : WtConnection + "\n" + WtVehicle+"\n"+WtSelectedSummary(true);
        QuickAction.IsEnabled = true; QuickAction.ToolTip = warThunderEnabled ? "停止 War Thunder 数据" : "连接 War Thunder 自身数据";
        QuickGlyph.Data = Geometry.Parse(warThunderEnabled ? "M 3,2 L 6,2 L 6,12 L 3,12 Z M 9,2 L 12,2 L 12,12 L 9,12 Z" : "M 4,2 L 12,7 L 4,12 Z");
    }
    private void UpdateWarThunderPanel()
    {
        if (WarThunderPanel == null) return;
        var snapshot = warThunderSnapshot; var vehicle = WarThunderValuesReady ? snapshot!.Vehicle : null;
        RememberWarThunderFields(snapshot);
        if (!warThunderEnabled || snapshot?.MapKey is { Length: > 0 } mapKey && mapKey != warThunderUiMapKey)
        { warThunderUiRecords.Clear(); warThunderUiMapKey = snapshot?.MapKey ?? ""; }
        if (warThunderEnabled && snapshot != null)
            foreach(var record in snapshot.HudRecords)
            {
                if (warThunderUiRecords.Any(x => x.Channel == record.Channel && x.Id == record.Id && x.ServerTime == record.ServerTime)) continue;
                warThunderUiRecords.Enqueue(record); while(warThunderUiRecords.Count > 20) warThunderUiRecords.Dequeue();
            }
        // Hidden diagnostics must not format hundreds of fields on each live poll.
        if(preferences.Compact || !WarThunderPanel.IsVisible)
        {
            if(UiDue("wt-compact",100,250))
            {UpdateWarThunderCapsule();if(miniHudActive&&preferences.Module=="warthunder")UpdateWarThunderMiniHud();UpdateMinimap();}
            return;
        }
        if(!UiDue("wt-details",150,500)){UpdateMinimap();UpdateWarThunderCapsule();return;}

        CopilotSharedSubtitle.Text=copilotCaption; CopilotSharedSubtitle.Visibility=copilotCaption.Length>0 && DateTimeOffset.UtcNow<copilotCaptionUntil ? Visibility.Visible : Visibility.Collapsed;
        WarThunderReadButton.Content = warThunderEnabled ? "停止数据" : "连接数据";
        WarThunderConnectionText.Text = WtConnection; WarThunderVehicleText.Text = WtVehicle;
        WarThunderRpmText.Text = WtNumber(vehicle?.Rpm) + (vehicle == null ? "" : " RPM");
        WarThunderAmmoText.Text = WtNumber(vehicle?.ReadyAmmo) + (vehicle == null ? "" : " 发"); WarThunderCrewText.Text = WtCrew; WarThunderKillsText.Text = WtKills;
        var flight = WtFlight;
        WarThunderGroundMetrics.Visibility = !WtAir && (vehicle == null || vehicle.Army == "tank") ? Visibility.Visible : Visibility.Collapsed;
        WarThunderAirMetrics.Visibility = WarThunderFlightDetails.Visibility = WtAir ? Visibility.Visible : Visibility.Collapsed;
        WarThunderIasText.Text = WtUnit(flight.Ias, "km/h"); WarThunderAltitudeText.Text = WtUnit(flight.Altitude, "m");
        WarThunderMachText.Text = WtMach(flight.Mach); WarThunderLoadText.Text = WtUnit(flight.Load, "G");
        WarThunderClimbText.Text = WtUnit(flight.Climb, "m/s"); WarThunderFuelText.Text = WtUnit(flight.Fuel, "kg");
        WarThunderFlightDetails.Text = "TAS " + WtUnit(flight.Tas, "km/h") + " · 迎角 " + WtUnit(flight.Aoa, "°")
            + "\n起落架 " + WtUnit(flight.Gear, "%") + " · 襟翼 " + WtUnit(flight.Flaps, "%") + " · 减速板 " + WtUnit(flight.Airbrake, "%")
            + "\n" + (WtAir && snapshot?.StateValid == true && snapshot.StateValues != null
                ? string.Join("\n", snapshot.StateValues.Where(x => x.Key.StartsWith("throttle ") || x.Key.StartsWith("RPM ") || x.Key.StartsWith("oil temp ") || x.Key.StartsWith("water temp ") || x.Key.StartsWith("thrust ")).Select(x => x.Key + " · " + x.Value)) : "等待有效飞行 state 数据");
        WarThunderSpeedText.Text = WtAir ? "空中载具 · IAS 指示空速 / TAS 真空速；飞行数据取自 state 的显式单位字段。" : "原始速度 " + WtNumber(vehicle?.RawSpeed) + " · 单位待确认";
        WarThunderStateText.Text = warThunderEnabled && snapshot?.StateValid == true && snapshot.StateValues != null ? string.Join("\n",snapshot.StateValues.Select(x => x.Key + " · " + x.Value)) : "state 当前无效或未连接。";
        var player = warThunderEnabled && snapshot?.OwnPositionAvailable == true ? snapshot.Player : null;
        WarThunderPositionText.Text = player == null ? "地图位置 —" : $"地图位置 X {player.X:F4} · Y {player.Y:F4}\n方向向量 {player.Dx:F3}, {player.Dy:F3} · 方向含义待校准";
        var mapMarkers=WarThunderMapMarkers.Read(warThunderEnabled ? snapshot : null);
        WarThunderMapText.Text = warThunderEnabled && snapshot?.MapValid == true ? snapshot.Objects.Length==0?"地图范围有效；游戏尚未返回地图对象／自身坐标。底图与单位坐标独立，暂不能绘制定位或导航。":$"载具标记：蓝▲ {mapMarkers.Count(x=>x.Side==WarThunderMarkerSide.Blue)} · 红● {mapMarkers.Count(x=>x.Side==WarThunderMarkerSide.Red)} · 未分类 {mapMarkers.Count(x=>x.Side==WarThunderMarkerSide.Unknown)}\n接口对象 {snapshot.Objects.Length}（含自身和设施） · 任务 {snapshot.MissionStatus}" : "地图对象 —";
        WarThunderRefreshText.Text = warThunderEnabled ? $"轮询 {WarThunderPositionHz:F1} / {(EffectiveLowPerformance ? 4 : 10)} Hz · 读取 {warThunderLastReadMs:F0}ms · state 年龄 {(snapshot==null?"—":Math.Max(0,(DateTimeOffset.UtcNow-(snapshot.StateTime??snapshot.Time)).TotalMilliseconds).ToString("0"))}ms" : "轮询目标 10Hz · 平滑绘制最高约 60fps";
        WarThunderMapDetailsText.Text = warThunderEnabled && snapshot?.MapValid == true && snapshot.MapValues != null ? string.Join("\n",snapshot.MapValues.Select(x => x.Key + " · " + x.Value)) : "等待地图参数。";
        WarThunderHudRecordsText.Text = warThunderUiRecords.Count == 0 ? "暂无接口战报。" : string.Join("\n\n",warThunderUiRecords.Reverse().Take(10).Select(x => x.Channel + " #" + x.Id + " · 接口时间 " + x.ServerTime + "\n" + HoverHub.Core.WarThunderClient.NormalizeHudText(x.Message)));
        WarThunderEndpointsText.Text = !warThunderEnabled || snapshot == null ? "连接后显示接口可用性。" : string.Join("\n",snapshot.Endpoints.Select(x => x.Name + " · " + (x.State == "available" ? x.Valid == false ? "接口已响应，但游戏声明无效" : "可用" : x.State switch{"empty_body"=>"游戏返回空响应（不是字段解析失败）","timeout"=>"本次读取超时","unavailable"=>"连接失败","pending"=>"对象读取中；飞行数据独立更新","stale"=>"对象已过期，停止绘制旧坐标",_=>x.State})));
        bool RawKey(string value)=>value.StartsWith("indicator:",StringComparison.Ordinal)||value.StartsWith("state:",StringComparison.Ordinal);
        var retainedKeys=preferences.WarThunderObservedFields.Where(RawKey)
            .Concat(WtDisplayFields(false).Concat(WtDisplayFields(true)).Select(x=>x.Key).Where(RawKey))
            .Concat(snapshot?.IndicatorValues?.Keys.Select(x=>"indicator:"+x)??[])
            .Concat(snapshot?.StateValues?.Keys.Select(x=>"state:"+x)??[])
            .Distinct().OrderBy(x=>x.StartsWith("state:",StringComparison.Ordinal)?0:1).ToArray();
        string key=string.Join('|',retainedKeys);
        if(key!=warThunderRawKey || WarThunderRawFields.Children.Count==0)
        {
            warThunderRawKey=key;WarThunderRawFields.Children.Clear();warThunderRawViews.Clear();
            if(retainedKeys.Length==0)WarThunderRawFields.Children.Add(new TextBlock{Text="等待有效载具字段；已发现的字段会保留。",FontSize=11,Foreground=(Brush)FindResource("TextSecondary")});
            foreach(string field in retainedKeys)
            {
                var text=new TextBlock{FontSize=11,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,3,0,3)};
                WarThunderRawFields.Children.Add(text);warThunderRawViews[field]=text;
            }
        }
        foreach(var (field,text) in warThunderRawViews)
        {
            var parts=field.Split(':',2);string endpoint=parts[0],name=parts[1];
            var values=endpoint=="state"?snapshot?.StateValues:snapshot?.IndicatorValues;
            bool available=warThunderEnabled&&(endpoint=="state"?snapshot?.StateValid==true:WarThunderValuesReady);
            string? raw=(available||warThunderEnabled&&name=="valid")?values?.GetValueOrDefault(name):null;
            string stamp=(raw??"\0")+(field=="indicator:gear"?"|"+snapshot?.IndicatorValues?.GetValueOrDefault("gear_neutral"):"");
            if(Equals(text.Tag,stamp))continue;text.Tag=stamp;
            var info=WarThunderFieldCatalog.Describe(endpoint,name);
            text.Text=$"[{endpoint}] "+info.Label+"  ·  "+(raw==null?"暂无数据":WarThunderFieldCatalog.Format(endpoint,name,raw,values));
            text.ToolTip=info.Tooltip(endpoint,name,raw)+(raw==null?"\n该接口当前无效或未返回此字段；历史字段仅保留名称，不沿用旧数值。":"");
        }
        UpdateWtSelectedMetrics();
        UpdateMinimap();
        UpdateWarThunderCapsule(); if (miniHudActive && preferences.Module == "warthunder") UpdateWarThunderMiniHud();
    }
    private async void WarThunderOpenClick(object sender,RoutedEventArgs e) => await ExecuteAsync("ui.module",new { value = "warthunder" });
}
