using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using HoverHub.App;
using HoverHub.Core;

sealed class Checks : Application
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
        MainWindow? window=null; string data=Path.Combine(Path.GetTempPath(),"HoverHub-map-guide-ui-"+Guid.NewGuid().ToString("N")); Directory.CreateDirectory(data);
        typeof(MainWindow).Assembly.GetType("HoverHub.App.FileLog")!.GetProperty("TestDirectoryOverride",BindingFlags.Static|BindingFlags.NonPublic)!.SetValue(null,data);
        try
        {
            var router=new CommandRouter(); window=new MainWindow(router);
            FieldInfo Field(string name)=>typeof(MainWindow).GetField(name,BindingFlags.Instance|BindingFlags.NonPublic)!;
            T Get<T>(string name)=>(T)Field(name).GetValue(window)!;
            MethodInfo Method(string name)=>typeof(MainWindow).GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic)!;
            void Check(bool ok,string message) { if(!ok) throw new Exception(message); }
            async Task Call(string command,object? args=null) { var result=await router.ExecuteAsync(CommandRequest.Create(command,args)); Check(result.Success,result.Message); }
            window.Loaded+=(_,_)=> { window.Left=-20000; window.Top=-20000; }; window.Show(); await Task.Delay(150);
            Get<WarThunderClient>("warThunder").Dispose(); var http=new NoNetwork(); Field("warThunder").SetValue(window,new WarThunderClient(http));
            Field("warThunderEnabled").SetValue(window,true);
            var sample=new WarThunderSnapshot(DateTimeOffset.UtcNow,new(true,"test","tank",800,10,3,3,0),new("ground_model","Player","",.5,.5,1,0),[],"manual-map",true,false,"running",0,0,[new("map_obj.json","available",[])],[]);
            Field("warThunderSnapshot").SetValue(window,sample);
            await Call("ui.module",new { value="warthunder" });
            await Call("minimap.configure",new { value="on",size="300" });
            var mini=Get<Window>("minimapWindow"); mini.Left=-20000; mini.Top=-20000;
            await Call("minimap.guide.select",new { value="poland" }); await Call("minimap.guide.bind"); await Call("minimap.study.add",new { x="0.2",y="0.3",label="测试学习点" }); await Task.Delay(50);
            var notebook=Get<MapGuideNotebook>("mapGuideNotebook"); Check(notebook.Visible("manual-map").Length==1,"Manual guide binding or study pin failed.");
            object surface=mini.GetType().GetProperty("Surface",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(mini)!;
            var normalized=(Point?)surface.GetType().GetMethod("MapPoint",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(surface,[new Point(75,105)]);
            Check(normalized is Point point && Math.Abs(point.X-.2)<.001 && Math.Abs(point.Y-.3)<.001,"Study mouse coordinates diverged from rendered map.");
            Method("SetMapStudyEditing").Invoke(window,[true]);
            long Style()=>NativeTest.GetWindowLongPtrW(new System.Windows.Interop.WindowInteropHelper(mini).Handle,-20).ToInt64();
            Check(mini.IsHitTestVisible && (Style()&0x20)==0 && (Style()&0x08000000)!=0,"Study editing changed noactivate semantics.");
            Method("PickMapStudyPoint").Invoke(window,[new Point(.4,.4),false]); Method("SetMapStudyEditing").Invoke(window,[false]);
            Check(notebook.Visible("manual-map").Length==2 && (Style()&0x20)!=0,"Study point edit/finish did not persist or restore click-through.");
            var open=mini.GetType().GetMethod("OpenGuideAsync",BindingFlags.Instance|BindingFlags.NonPublic)!;
            await (Task)open.Invoke(mini,[MapGuideCatalog.Find("poland")!,false])!;
            Check((bool)mini.GetType().GetProperty("GuideMode",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(mini)! && mini.Width>=460 && (Style()&0x20)==0,"Minimap did not enter its own embedded guide frame.");
            mini.GetType().GetMethod("CloseGuide",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(mini,null);
            Check(mini.Width==300 && mini.Height==300 && (Style()&0x08000020)==0x08000020,"Returning from guide failed to restore minimap size/noactivate/click-through.");
            mini.Left=-20000; mini.Top=-20000; await Task.Delay(50);
            var bitmap=new RenderTargetBitmap(300,300,96,96,PixelFormats.Pbgra32); bitmap.Render(mini); byte[] pixels=new byte[300*300*4]; bitmap.CopyPixels(pixels,300*4,0); int offset=(105*300+75)*4;
            Check(pixels[offset]>pixels[offset+1]+40 && pixels[offset+2]>pixels[offset+1]+25,"Purple study pin did not render on the map.");
            string image=Path.Combine(Environment.CurrentDirectory,"artifacts","map-guide-study-pins.png"); Directory.CreateDirectory(Path.GetDirectoryName(image)!); var png=new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap)); using(var file=File.Create(image)) png.Save(file);
            Check(new MapGuideNotebook(Path.Combine(data,"map-study-pins.json")).Pins.Count==2,"UI study points did not reload.");
            Check(http.Requests<=1,"Guide frame initialized unwanted network requests.");
            await Call("ui.module",new { value="media" });
            Check(!mini.IsVisible,"Leaving War Thunder kept Minimap visible.");
            Method("UpdateMinimap").Invoke(window,null);
            Check(!mini.IsVisible,"Background update reopened Minimap outside War Thunder.");
            await Call("ui.module",new { value="warthunder" });
            Check(mini.IsVisible,"Returning to active War Thunder failed to restore enabled Minimap.");
            Method("StopWarThunder").Invoke(window,null);
            Check(!mini.IsVisible,"Stopping live mode kept Minimap visible.");
            Method("UpdateMinimap").Invoke(window,null);
            Check(!mini.IsVisible,"Background update reopened stopped Minimap.");
            Console.WriteLine("PASS isolated Minimap guide frame, explicit manual identity, interactive pin coordinates/purple pixels, local persistence and restoring size/noactivate/click-through. No external page, game polling, input or capture. Snapshot: "+image);
        }
        catch(Exception ex) { Console.Error.WriteLine(ex); Environment.ExitCode=1; }
        finally { if(window!=null) { typeof(MainWindow).GetField("closing",BindingFlags.Instance|BindingFlags.NonPublic)!.SetValue(window,true); window.Close(); } Shutdown(); }
    }
}
sealed class NoNetwork : System.Net.Http.HttpMessageHandler
{
    internal int Requests;
    protected override Task<System.Net.Http.HttpResponseMessage> SendAsync(System.Net.Http.HttpRequestMessage request,CancellationToken ct)
    {
        if(request.RequestUri!.Host!="127.0.0.1" || request.RequestUri.AbsolutePath!="/map.img") throw new Exception("Unexpected request in isolated map guide test.");
        Requests++; return Task.FromResult(new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.NotFound));
    }
}
static class NativeTest
{ [DllImport("user32.dll")] internal static extern nint GetWindowLongPtrW(nint hwnd,int index); }
