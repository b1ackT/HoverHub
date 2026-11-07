using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using HoverHub.Core;

namespace HoverHub.App;
public partial class MainWindow
{
    private TerrainContours? terrainContours;
    private string terrainMapBinding="";
    private bool terrainFlipY;
    private readonly TextBlock terrainStatus=new(){Text="未载入地形等高线",FontSize=10,TextWrapping=TextWrapping.Wrap};
    private TerrainContours? BoundTerrain=>terrainContours!=null && warThunderEnabled && warThunderSnapshot?.MapKey==terrainMapBinding && terrainContours.MatchesBounds(warThunderSnapshot)?terrainContours:null;
    private void InitializeTerrainContours()
    {
        var body=new StackPanel{Margin=new Thickness(0,8,0,0)};
        body.Children.Add(new TextBlock{Text="兼容 WT-MAP-ANALYZE 的 replay-world-meters 等高线。可显示带高程的 3D 等高线；连续高度网格需另行生成，当前不提供精确离地高度或碰撞判断。",TextWrapping=TextWrapping.Wrap,FontSize=10});
        var name=new TextBox{MaxLength=80,ToolTip="关卡文件名，例如 air_afghan；不是 map_generation",Margin=new Thickness(0,6,0,6)};body.Children.Add(name);
        var download=new Button{Content="按地图名下载单张等高线",Margin=new Thickness(0,0,0,6)};
        download.Click+=async(_,_)=>
        {
            string map=name.Text.Trim();if(!TerrainContours.ValidMapName(map)){terrainStatus.Text="请输入关卡文件名，只接受字母、数字、下划线。";return;}
            download.IsEnabled=false;
            try
            {
                using var client=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false}){Timeout=TimeSpan.FromSeconds(15)};
                using var response=await client.GetAsync("https://raw.githubusercontent.com/ShioUmiusi/WT-MAP-ANALYZE/main/dataset/contours/"+map+"_contours.json",HttpCompletionOption.ResponseHeadersRead,lifetime.Token);
                if(!response.IsSuccessStatusCode){terrainStatus.Text="等高线下载失败：HTTP "+(int)response.StatusCode;return;}
                const int limit=16*1024*1024;if(response.Content.Headers.ContentLength>limit){terrainStatus.Text="地图文件过大";return;}
                await using var input=await response.Content.ReadAsStreamAsync(lifetime.Token);using var output=new MemoryStream();byte[] buffer=new byte[8192];int count;
                while((count=await input.ReadAsync(buffer,lifetime.Token))>0){if(output.Length+count>limit)throw new ArgumentException("地图文件过大");output.Write(buffer,0,count);}
                terrainContours=await Task.Run(()=>TerrainContours.Parse(output.ToArray(),map));terrainMapBinding="";
                terrainStatus.Text=$"已载入 {map} · {terrainContours.Lines.Length} 条等高线，等高距 {terrainContours.Interval:0.#}m；请核对后绑定。";UpdateTacticalMaps();
            }
            catch(Exception ex) when(ex is IOException or HttpRequestException or OperationCanceledException or ArgumentException or System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException){terrainStatus.Text="不能载入该地图："+ex.Message;}
            finally{download.IsEnabled=true;}
        };body.Children.Add(download);
        var local=new Button{Content="导入本机 *_contours.json",Margin=new Thickness(0,0,0,6)};
        local.Click+=async(_,_)=>
        {
            var picker=new Microsoft.Win32.OpenFileDialog{Title="导入 WT-MAP-ANALYZE 等高线",Filter="等高线 JSON|*_contours.json|JSON|*.json"};if(picker.ShowDialog()!=true)return;
            try
            {
                if(new FileInfo(picker.FileName).Length>16*1024*1024)throw new ArgumentException("文件过大");
                terrainContours=await Task.Run(()=>TerrainContours.Parse(File.ReadAllBytes(picker.FileName)));terrainMapBinding="";name.Text=terrainContours.Map;
                terrainStatus.Text="已载入 "+terrainContours.Map+"；请核对后绑定。";UpdateTacticalMaps();
            }
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException or System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException){terrainStatus.Text="文件无法载入："+ex.Message;}
        };body.Children.Add(local);
        var flip=new CheckBox{Content="南北翻转（仅用于手动坐标校准）",Margin=new Thickness(0,0,0,6)};flip.Click+=(_,_)=>{terrainFlipY=flip.IsChecked==true;terrainMapBinding="";terrainStatus.Text="方向已改变，请重新核对并绑定。";UpdateTacticalMaps();};body.Children.Add(flip);
        var bind=new Button{Content="已核对地图名／北向／海岸线，绑定当前地图",Margin=new Thickness(0,0,0,6)};
        bind.Click+=(_,_)=>
        {
            if(terrainContours==null || warThunderSnapshot?.MapKey is not {Length:>0} key || !terrainContours.MatchesBounds(warThunderSnapshot)){terrainStatus.Text="当前地图无效或世界边界不匹配，未叠加地形。";return;}
            terrainMapBinding=key;terrainStatus.Text="已绑定 "+terrainContours.Map+" · 切换地图后自动停用；等高线不能补出目标高度。";UpdateTacticalMaps();
        };body.Children.Add(bind);
        var clear=new Button{Content="移除地形层",Margin=new Thickness(0,0,0,6)};clear.Click+=(_,_)=>{terrainContours=null;terrainMapBinding="";terrainStatus.Text="地形层已移除";UpdateTacticalMaps();};body.Children.Add(clear);
        body.Children.Add(terrainStatus);body.Children.Add(new TextBlock{Text="来源：github.com/ShioUmiusi/WT-MAP-ANALYZE。数据版本与当前关卡可能不同；边界相同不代表地图相同，因此不会自动猜地图名。",TextWrapping=TextWrapping.Wrap,FontSize=10,Margin=new Thickness(0,6,0,0)});
        WarThunderPanel.Children.Add(new Expander{Header="离线地形 · WT-MAP-ANALYZE 等高线",Content=body,Margin=new Thickness(0,0,0,14)});
    }
}
