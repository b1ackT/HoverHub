using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using HoverHub.App;
using MediaState=HoverHub.App.MediaState;
using HoverHub.Core;

sealed class FakeAdapter : IMediaSessionAdapter
{
    public event Action? Changed;
    public event Action? TimelineChanged;
    public void Raise(){Changed?.Invoke();TimelineChanged?.Invoke();}
    public bool LyricsTracking{get;set;}
    internal MediaState[] States=[];
    internal readonly List<CommandRequest> Requests=[];
    internal TaskCompletionSource? ControlGate;
    internal bool Reject;
    internal Func<string,string,Task<byte[]?>> Artwork=(_,_)=>Task.FromResult<byte[]?>(null);
    public Task InitializeAsync()=>Task.CompletedTask;
    public Task<MediaState[]> ReadAsync(CancellationToken token=default)=>Task.FromResult(States);
    public async Task<CommandResult> ExecuteAsync(CommandRequest request,CancellationToken token)
    {
        Requests.Add(request);if(ControlGate!=null)await ControlGate.Task.WaitAsync(token);
        var state=States.FirstOrDefault(x=>x.Id==request.String("session"));
        if(state==null || state.Playback=="Closed")return CommandResult.Fail(request,"stale_session","会话已退出");
        bool supported=request.Command switch{"media.play"=>state.CanPlay,"media.pause"=>state.CanPause,"media.toggle"=>state.CanToggle,"media.next"=>state.CanNext,"media.previous"=>state.CanPrevious,_=>false};
        return supported && !Reject?CommandResult.Ok(request,"accepted"):CommandResult.Fail(request,"unsupported","播放器暂不支持此操作");
    }
    public Task<byte[]?> ReadArtworkAsync(string id,string title,string artist,CancellationToken token)=>Artwork(id,title);
    public HoverHub.Core.MediaTimeline? ReadTimeline(string id)=>States.FirstOrDefault(x=>x.Id==id)?.Timeline;
    public void Dispose(){}
}

sealed class MediaChecks : Application
{
    [STAThread] public static void Main()
    {
        var app=new MediaChecks{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        XNamespace ns="http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        var source=XDocument.Load(Path.Combine(AppContext.BaseDirectory,"AppResources.source.xaml"));
        app.Resources=(ResourceDictionary)XamlReader.Parse(new XElement(ns+"ResourceDictionary",new XAttribute(XNamespace.Xmlns+"x","http://schemas.microsoft.com/winfx/2006/xaml"),source.Root!.Element(ns+"Application.Resources")!.Elements()).ToString());
        app.Run();
    }
    static void Check(bool condition,string message){if(!condition)throw new Exception(message);}
    static MediaState Song(string title="歌曲",string playback="Playing",string id="a")=>new(id,"cloudmusic.exe",title,"歌手",playback,true,true,true,true,true,"专辑",120);
    static byte[] Cover(byte red,byte blue)
    {
        var image=BitmapSource.Create(1,1,96,96,PixelFormats.Bgra32,null,new byte[]{blue,0,red,255},4);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));using var stream=new MemoryStream();encoder.Save(stream);return stream.ToArray();
    }
    protected override async void OnStartup(StartupEventArgs e)
    {
        int code=0;
        try
        {
            FileLog.TestDirectoryOverride=Path.Combine(Environment.CurrentDirectory,"artifacts","media-checks");
            using var adapter=new FakeAdapter();using var vm=new MediaSessionViewModel(adapter);
            var song=Song() with{CanPause=false,CanNext=false,CanPrevious=false};adapter.States=[song];vm.Apply(song);
            Check(!vm.CanToggle && !vm.CanNext && !vm.CanPrevious,"Playing + play-only incorrectly enabled pause/skip.");
            var view=new MusicCardView{DataContext=vm,LayoutMode=MusicCardLayout.Expanded,Width=380,ExpandCommand=new MediaActionCommand(()=>Task.CompletedTask,()=>true)};
            void Layout(){view.Measure(new Size(380,200));view.Arrange(new Rect(0,0,380,200));view.UpdateLayout();}
            Layout();await Task.Delay(40);
            Check(!((Button)view.FindName("HeaderPlay")).IsEnabled && !((Button)view.FindName("NextButton")).IsEnabled,"Bound controls ignored command capabilities.");
            song=song with{CanToggle=true,CanNext=true};adapter.States=[song];vm.Apply(song);await Task.Delay(40);
            var originalButton=(Button)view.FindName("HeaderPlay");
            Check(originalButton.IsEnabled && ((Button)view.FindName("NextButton")).IsEnabled,"Live capability changes did not reach existing controls.");
            vm.ToggleCommand.Execute(null);await Task.Delay(40);
            Check(adapter.Requests.Count==1 && adapter.Requests[0].Command=="media.toggle" && adapter.Requests[0].String("session")=="a","Toggle-only command was misrouted or implicit-current.");
            Check(vm.Playing,"Command acceptance invented a playback change.");
            song=song with{Playback="Paused",CanToggle=false,CanNext=false};adapter.States=[song];vm.Apply(song);await Task.Delay(40);
            Check(vm.PlayLabel=="播放" && ReferenceEquals(originalButton,view.FindName("HeaderPlay")) && !((Button)view.FindName("NextButton")).IsEnabled,"Pause rebuilt the view or retained stale next capability.");
            vm.UpdateTimeline(new(25,100,false,1,DateTimeOffset.UtcNow));double progress=vm.Progress;await Task.Delay(60);
            Check(vm.HasProgress && progress==vm.Progress && progress==.25,"Paused timeline advanced.");
            vm.UpdateTimeline(new(-1,100,true,1,DateTimeOffset.UtcNow));await Task.Delay(30);
            Check(!vm.HasProgress && vm.TimeText=="","Invalid timeline rendered progress/time.");
            vm.Apply(Song("music:cloudmusic.exe") with{Artist="{\"debug\":1}"});await Task.Delay(30);
            Check(vm.Title=="媒体已连接" && vm.Artist=="" && !vm.Source.Contains(".exe"),"Missing/invalid metadata leaked raw payload.");
            Check(MediaPriority.Select([new("preferred","cloudmusic.exe",false,false),new("active","spotify",true,true)],"cloudmusic.exe","preferred")=="active","Paused preference displaced actual playback.");

            var slow=new TaskCompletionSource<byte[]?>();var blue=Cover(0,255);var red=Cover(255,0);
            adapter.Artwork=(_,title)=>title=="旧歌"?slow.Task:Task.FromResult<byte[]?>(blue);
            vm.Apply(Song("旧歌"));var oldArt=vm.ArtworkReady;
            vm.Apply(Song("新歌"));await vm.ArtworkReady;var currentArt=vm.Artwork;
            Check(currentArt!=null && currentArt.IsFrozen,"Artwork was not decoded/frozen asynchronously.");
            slow.SetResult(red);await oldArt;await Task.Delay(30);
            Check(ReferenceEquals(currentArt,vm.Artwork) && vm.Title=="新歌","Late artwork crossed track boundaries.");
            vm.Apply(Song("新歌") with{CanNext=false});await vm.ArtworkReady;
            Check(ReferenceEquals(currentArt,vm.Artwork),"Capability update reloaded the same cover.");
            using var other=new MediaSessionViewModel(adapter);adapter.Artwork=(id,_)=>Task.FromResult<byte[]?>(id=="b"?red:blue);
            other.Apply(Song("另一播放器",id:"b"));await other.ArtworkReady;
            Check(other.SessionId=="b" && vm.SessionId=="a" && !ReferenceEquals(other.Artwork,vm.Artwork),"Different sessions shared state/artwork.");

            adapter.States=[Song("新歌")];adapter.ControlGate=new();adapter.Reject=true;
            vm.Apply(adapter.States[0]);vm.NextCommand.Execute(null);await Task.Delay(20);
            Check(!vm.CanNext,"In-flight command did not suppress duplicate input.");
            vm.Apply(Song("再下一首"));adapter.ControlGate.SetResult();await Task.Delay(50);
            Check(vm.ControlMessage=="","Old command result polluted the next track.");
            adapter.ControlGate=null;adapter.Reject=false;adapter.States=[];vm.ToggleCommand.Execute(null);await Task.Delay(30);
            Check(vm.ControlMessage=="会话已退出","Ended session was silently retargeted.");

            foreach(var mode in new[]{MusicCardLayout.Compact,MusicCardLayout.Preview,MusicCardLayout.Expanded})
            {view.LayoutMode=mode;Layout();Check(((StackPanel)view.FindName("Details")).Visibility==(mode==MusicCardLayout.Expanded?Visibility.Visible:Visibility.Collapsed),"Three-level layout failed.");}
            vm.Dispose();await Task.Delay(30);
            Check(!vm.Available && !vm.CanToggle && !vm.CanNext && !((Button)view.FindName("HeaderPlay")).IsEnabled,"Source exit left live controls.");
            Console.WriteLine("PASS adapter/VM binding, dynamic play/pause/toggle/skip capabilities, explicit session routing, no optimistic playback, valid/paused/missing progress, metadata fallback, multi-session selection, stale/cached/cross-session artwork, late command isolation, three layouts and source disposal. No real player commands.");
        }
        catch(Exception ex){Console.Error.WriteLine(ex);code=1;}
        finally{Shutdown(code);}
    }
}
