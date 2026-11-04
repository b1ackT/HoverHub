using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Xml.Linq;
using HoverHub.App;
using HoverHub.Core;

sealed class PlayerStatsUiChecks:Application
{
    [STAThread]
    static void Main()
    {
        var app=new PlayerStatsUiChecks(); XNamespace ns="http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        var source=XDocument.Load(System.IO.Path.Combine(AppContext.BaseDirectory,"AppResources.source.xaml"));
        app.Resources=(ResourceDictionary)XamlReader.Parse(new XElement(ns+"ResourceDictionary",new XAttribute(XNamespace.Xmlns+"x","http://schemas.microsoft.com/winfx/2006/xaml"),source.Root!.Element(ns+"Application.Resources")!.Elements()).ToString());
        app.Run();
    }
    protected override async void OnStartup(StartupEventArgs e)
    {
        MainWindow? window=null;
        void Check(bool ok,string message) { if(!ok) throw new Exception(message); }
        try
        {
            string data=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"HoverHub-StatsUi-"+Guid.NewGuid().ToString("N"));
            typeof(MainWindow).Assembly.GetType("HoverHub.App.FileLog")!.GetProperty("TestDirectoryOverride",BindingFlags.NonPublic|BindingFlags.Static)!.SetValue(null,data);
            var router=new CommandRouter(); window=new MainWindow(router);
            object? Get(string name)=>typeof(MainWindow).GetField(name,BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(window);
            object? Invoke(string name,params object[] args)=>typeof(MainWindow).GetMethod(name,BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(window,args);
            var panel=(StackPanel)Get("WarThunderPanel")!;
            if(!panel.Children.OfType<Expander>().Any(x=>x.Header?.ToString()?.StartsWith("击杀者战绩")==true)) Invoke("InitializePlayerStats");
            var prefs=Get("preferences")!; prefs.GetType().GetProperty("WarThunderPlayerName")!.SetValue(prefs,"=OWN= Pilot");
            window.Show(); window.Left=window.Top=-20000; await Task.Delay(100);
            int count=Windows.Count;
            WarThunderSnapshot Frame(int id)=>new(DateTimeOffset.UtcNow,new(true,"fixture","tank",0,0,0,0,0),null,[],"stats-ui",true,false,"running",0,0,[new("hudmsg","available",[])],[new("damage",id,id,"-TAG- Enemy (Tank) 击毁了 =OWN= Pilot (Tank)")]);
            Invoke("ProcessPlayerStats",Frame(1)); Check(!(bool)((Button)Get("playerStatsQueryButton")!).IsEnabled,"Initial historical death became query target.");
            Invoke("ProcessPlayerStats",Frame(2)); Check(((Button)Get("playerStatsQueryButton")!).IsEnabled,"New exact own death did not enable query.");
            ((ThunderSkillClient)Get("playerStatsClient")!).Dispose(); typeof(MainWindow).GetField("playerStatsClient",BindingFlags.NonPublic|BindingFlags.Instance)!.SetValue(window,new ThunderSkillClient(handler:new Fake()));
            await (Task)Invoke("LookupPlayerStats","-TAG- Enemy")!;
            string caption=(string)typeof(MainWindow).GetProperty("PlayerStatsCapsuleCaption",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(window)!;
            Check(caption.Contains("71.5") && caption.Contains("3.2") && caption.Contains("存档"),"Capsule lost genuine source metrics or archive label.");
            Check(((TextBlock)Get("playerStatsDetails")!).Text.Contains("2020-01-01") && ((TextBlock)Get("playerStatsDetails")!).Text.Contains("30天"),"Old source timestamp warning missing.");
            Check(Windows.Count==count,"Death or lookup created a popup window.");
            Invoke("ProcessPlayerStats",Frame(3) with { MapKey="next" });
            Check((string)typeof(MainWindow).GetProperty("PlayerStatsCapsuleCaption",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(window)! == "","Map boundary kept old capsule opponent.");
            Console.WriteLine("PASS isolated stats UI: startup baseline, exact killer/button, mocked public metrics, archive age, capsule result, no popup and new-map reset. No game, browser, microphone or external request.");
        }
        catch(Exception ex) { Console.Error.WriteLine(ex); Environment.ExitCode=1; }
        finally
        {
            if(window!=null) { typeof(MainWindow).GetField("closing",BindingFlags.NonPublic|BindingFlags.Instance)!.SetValue(window,true); window.Close(); }
            Shutdown();
        }
    }
}
sealed class Fake:HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)=>Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
    { Content=new StringContent("""{"stats":{"nick":"Enemy","last_stat":"2020-01-01 00:00:00","r":{"winrate":71.5,"kd":3.2,"mission":100}}}""") });
}
