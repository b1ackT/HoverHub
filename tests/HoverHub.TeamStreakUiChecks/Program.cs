using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Xml.Linq;
using HoverHub.App;
using HoverHub.Core;

sealed class Checks:Application
{
    [STAThread] public static void Main()
    {
        var app=new Checks(); XNamespace ns="http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        var source=XDocument.Load(Path.Combine(AppContext.BaseDirectory,"AppResources.source.xaml"));
        app.Resources=(ResourceDictionary)XamlReader.Parse(new XElement(ns+"ResourceDictionary",new XAttribute(XNamespace.Xmlns+"x","http://schemas.microsoft.com/winfx/2006/xaml"),source.Root!.Element(ns+"Application.Resources")!.Elements()).ToString());
        app.Run();
    }
    protected override async void OnStartup(StartupEventArgs e)
    {
        string data=Path.Combine(Path.GetTempPath(),"HoverHub-streak-ui-"+Guid.NewGuid().ToString("N")); Directory.CreateDirectory(data);
        typeof(MainWindow).Assembly.GetType("HoverHub.App.FileLog")!.GetProperty("TestDirectoryOverride",BindingFlags.Static|BindingFlags.NonPublic)!.SetValue(null,data);
        MainWindow? window=null;
        try
        {
            void Check(bool value,string text) { if(!value) throw new Exception(text); }
            window=new MainWindow(new CommandRouter());
            FieldInfo Field(string name)=>typeof(MainWindow).GetField(name,BindingFlags.Instance|BindingFlags.NonPublic)!;
            object Get(string name)=>Field(name).GetValue(window)!;
            object? Invoke(string name,params object?[] arguments)=>typeof(MainWindow).GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(window,arguments);
            var preferences=Get("preferences");
            preferences.GetType().GetProperty("WarThunderPlayerName")!.SetValue(preferences,"Me");
            preferences.GetType().GetProperty("InformationQuiet")!.SetValue(preferences,true);
            if(Field("teamStreakJournal").GetValue(window)==null) Invoke("InitializeTeamStreaks");
            window.Show(); window.Left=-20000; window.Top=-20000; await Task.Delay(150);
            var now=DateTimeOffset.UtcNow;
            WarThunderSnapshot Frame(params WarThunderHudEvent[] events)=>new(now,new(true,"fixture","tank",800,10,3,3,0),null,[],"test",true,false,"running",0,0,[new("hudmsg","available",[])],events);
            Invoke("ProcessTeamStreaks",Frame());
            Invoke("SetTeamStreakSide","Enemy",TeamStreakSide.Enemy);
            for(int i=1;i<=4;i++) Invoke("ProcessTeamStreaks",Frame(new WarThunderHudEvent("damage",i,i,$"Enemy (Tank) 击毁了 Victim{i} (Tank)")));
            Invoke("ProcessTeamStreaks",Frame(new WarThunderHudEvent("damage",5,5,"Other (Tank) 击毁了 Enemy (Tank)")));
            var engine=(TeamStreakEngine)Get("teamStreakEngine");
            Check(engine.Players.Single(x=>x.Name=="Enemy") is { Streak:0,Deaths:1,BestStreak:4 },"UI integration failed to record/reset enemy streak.");
            Check(((StackPanel)Get("teamStreakRows")).Children.Count>=6,"Player rows were not rendered.");
            var information=(InformationCenter)Get("information");
            Check(information.History.Count(x=>x.Source=="team-streak:possible_air_spawn")==1,"Possible-air rule did not use existing information channel.");
            Check(!Windows.Cast<Window>().Any(x=>x!=window && x.IsVisible),"Quiet synthetic UI test displayed a separate notification window.");
            long saved=new TeamStreakJournal(Path.Combine(data,"team-streak-history.jsonl")).Total;
            Check(saved==10,"Observed kill/death records were not persisted.");
            Invoke("ResetTeamStreakSession");
            Check(engine.Players.Length==0 && new TeamStreakJournal(Path.Combine(data,"team-streak-history.jsonl")).Total==saved,"Session reset deleted historical records.");
            var panel=(StackPanel)Get("WarThunderPanel");
            Check(panel.Children.OfType<Expander>().Any(x=>x.Header?.ToString()?.Contains("敌我连杀")==true),"Streak settings were not added to War Thunder module.");
            Console.WriteLine("PASS isolated WPF team-streak rows, session-only enemy labeling, one coalesced information alert, durable records and history-preserving reset; no game polling/audio/input.");
        }
        catch(Exception ex) { Console.Error.WriteLine(ex); Environment.ExitCode=1; }
        finally
        {
            if(window!=null) { typeof(MainWindow).GetField("closing",BindingFlags.Instance|BindingFlags.NonPublic)!.SetValue(window,true); window.Close(); }
            Shutdown();
        }
    }
}
