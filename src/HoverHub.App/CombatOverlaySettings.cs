using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using HoverHub.Core;

namespace HoverHub.App;
public partial class MainWindow
{
    private CombatOverlayOptions CombatOptions => preferences.CombatOverlay is {} p && CombatOverlayOptions.Validate(p).Length==0?p:new();
    private void InitializeCombatLayerControls(StackPanel body)
    {
        var status=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,4)};
        bool Save(CombatOverlayOptions value)
        {
            var errors=CombatOverlayOptions.Validate(value);if(errors.Length>0){status.Text=string.Join("；",errors);return false;}
            var previous=preferences.CombatOverlay;preferences.CombatOverlay=value;
            if(!preferences.TrySave()){preferences.CombatOverlay=previous;status.Text="保存失败，请重试";return false;}
            combatFeedbackWindow?.Hide();status.Text="已保存，下次击杀或预览生效";return true;
        }
        void Layer(bool marker)
        {
            var enabled=new CheckBox{Content=marker?"显示中心击中标记":"显示旁侧击杀信息",IsChecked=marker?CombatOptions.ShowMarker:CombatOptions.ShowInfo,Margin=new Thickness(0,8,0,2)};
            enabled.Click+=(_,_)=>Save(marker?CombatOptions with{ShowMarker=enabled.IsChecked==true}:CombatOptions with{ShowInfo=enabled.IsChecked==true});body.Children.Add(enabled);
            var label=new TextBlock();body.Children.Add(label);
            var duration=new Slider{Minimum=marker?.1:.4,Maximum=marker?5:10,TickFrequency=.05,IsSnapToTickEnabled=true,Value=marker?CombatOptions.MarkerSeconds:CombatOptions.InfoSeconds};
            void Label()=>label.Text=$"{(marker?"准星":"信息")}停留：{duration.Value:0.00} 秒";Label();
            duration.ValueChanged+=(_,_)=>{Label();Save(marker?CombatOptions with{MarkerSeconds=duration.Value}:CombatOptions with{InfoSeconds=duration.Value});};body.Children.Add(duration);
            var styles=new ComboBox{Margin=new Thickness(0,4,0,4)};
            var choices=new[]{("x","斜十字"),("cross","正十字"),("diamond","菱形"),("dot","圆点"),("star","星形"),("none","无图标"),("custom","自定义 PNG")};
            foreach(var (id,name) in choices)styles.Items.Add(new ComboBoxItem{Content=name,Tag=id});
            styles.SelectedIndex=Array.FindIndex(choices,x=>x.Item1==(marker?CombatOptions.MarkerStyle:CombatOptions.InfoStyle));
            styles.SelectionChanged+=(_,_)=>{if(styles.SelectedItem is ComboBoxItem item){var value=(string)item.Tag;if(value=="custom"&&string.IsNullOrEmpty(marker?CombatOptions.MarkerImage:CombatOptions.InfoImage)){status.Text="请先点击下方按钮导入 PNG";return;}Save(marker?CombatOptions with{MarkerStyle=value}:CombatOptions with{InfoStyle=value});}};body.Children.Add(styles);
            var browse=new Button{Content=marker?"导入准星 PNG…":"导入信息图标 PNG…",HorizontalAlignment=HorizontalAlignment.Left};
            browse.Click+=(_,_)=>{
                var dialog=new Microsoft.Win32.OpenFileDialog{Filter="PNG 图标|*.png",CheckFileExists=true};if(dialog.ShowDialog()!=true)return;
                try{string path=CombatIconRenderer.Import(dialog.FileName);if(Save(marker?CombatOptions with{MarkerImage=path,MarkerStyle="custom"}:CombatOptions with{InfoImage=path,InfoStyle="custom"}))styles.SelectedIndex=6;}
                catch(Exception e){status.Text="图标导入失败："+e.Message;}
            };body.Children.Add(browse);
        }
        Layer(true);Layer(false);
        body.Children.Add(new TextBlock{Text="准星大小"});var size=new Slider{Minimum=16,Maximum=96,Value=CombatOptions.MarkerSize,TickFrequency=2,IsSnapToTickEnabled=true};size.ValueChanged+=(_,_)=>Save(CombatOptions with{MarkerSize=size.Value});body.Children.Add(size);
        body.Children.Add(new TextBlock{Text="两层分别计时；PNG 保留自身透明度，最大 2 MiB / 2048×2048。主 HUD 的即时提示时长仍单独设置。",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,4)});body.Children.Add(status);
        router.Register("hud.combat.configure","设置击杀准星与信息独立时长、图标",(r,ct)=>OnUi(r,()=>{
            try{
                string? Arg(string key)=>r.Arguments.TryGetProperty(key,out var v)?v.ToString():null;
                double Number(string key,double fallback)=>Arg(key) is {} s?double.Parse(s,CultureInfo.InvariantCulture):fallback;
                bool Flag(string key,bool fallback)=>Arg(key) is {} s?s.ToLowerInvariant() switch{"true" or "on"=>true,"false" or "off"=>false,_=>throw new FormatException(key+" 应为 on/off")}:fallback;
                var old=CombatOptions;string markerImage=Arg("markerImage") is {} mi?CombatIconRenderer.Import(mi):old.MarkerImage;string infoImage=Arg("infoImage") is {} ii?CombatIconRenderer.Import(ii):old.InfoImage;
                var p=old with{MarkerSeconds=Number("markerSeconds",old.MarkerSeconds),InfoSeconds=Number("infoSeconds",old.InfoSeconds),MarkerSize=Number("markerSize",old.MarkerSize),ShowMarker=Flag("showMarker",old.ShowMarker),ShowInfo=Flag("showInfo",old.ShowInfo),MarkerStyle=Arg("marker")??(Arg("markerImage")!=null?"custom":old.MarkerStyle),InfoStyle=Arg("infoIcon")??(Arg("infoImage")!=null?"custom":old.InfoStyle),MarkerImage=markerImage,InfoImage=infoImage};
                return Save(p)?CommandResult.Ok(r,"击杀反馈设置已保存",p):CommandResult.Fail(r,"invalid_options",status.Text);
            }catch(Exception e){return CommandResult.Fail(r,"invalid_options",e.Message);}
        },ct));
    }
}
