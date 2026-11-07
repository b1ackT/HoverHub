using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using HoverHub.Core;
namespace HoverHub.App;

internal sealed class MediaSessionViewModel : INotifyPropertyChanged,IDisposable
{
    private readonly IMediaSessionAdapter adapter;
    private MediaState? state;
    private readonly CancellationTokenSource lifetime=new();
    private CancellationTokenSource? artworkCancellation;
    private Task artworkTask=Task.CompletedTask;
    private string track="";
    private long artworkGeneration;
    private bool disposed,busy;
    private ImageSource? artwork;
    private HoverHub.Core.MediaTimeline? timeline;
    private string controlMessage="";
    public event PropertyChangedEventHandler? PropertyChanged;
    internal MediaSessionViewModel(IMediaSessionAdapter adapter)
    {
        this.adapter=adapter;
        ToggleCommand=new MediaActionCommand(()=>Execute(ToggleOperation),()=>CanToggle);
        NextCommand=new MediaActionCommand(()=>Execute("media.next"),()=>CanNext);
        PreviousCommand=new MediaActionCommand(()=>Execute("media.previous"),()=>CanPrevious);
    }
    public string SessionId=>state?.Id??"";
    public string Title=>state?.Music.DisplayTitle??"等待播放器";
    public string Artist=>state?.Music.Artist??"";
    public string Source=>state?.Music.Source??"系统媒体";
    public string Playback=>state?.Playback??"Closed";
    public bool Available=>!disposed && state!=null && Playback!="Closed";
    public bool Playing=>Playback=="Playing";
    public string PlayLabel=>Playing?"暂停":"播放";
    private static readonly Geometry playShape=Shape("M 4,2 L 12,7 L 4,12 Z"),pauseShape=Shape("M 3,2 L 6,2 L 6,12 L 3,12 Z M 9,2 L 12,2 L 12,12 L 9,12 Z");
    private static Geometry Shape(string data){var shape=Geometry.Parse(data);shape.Freeze();return shape;}
    public Geometry PlayGeometry=>Playing?pauseShape:playShape;
    public string PlayGlyph=>Playing?"Ⅱ":"▶";
    public string ControlMessage=>controlMessage;
    public bool HasControlMessage=>!string.IsNullOrWhiteSpace(controlMessage);
    private string ToggleOperation=>state==null?"":Playing && state.CanPause?"media.pause":!Playing && state.CanPlay?"media.play":state.CanToggle?"media.toggle":"";
    public bool CanToggle=>Available && !busy && ToggleOperation.Length>0;
    public bool CanNext=>Available && !busy && state?.CanNext==true;
    public bool CanPrevious=>Available && !busy && state?.CanPrevious==true;
    public ImageSource? Artwork=>artwork;
    public bool HasArtwork=>artwork!=null;
    public bool HasProgress=>Available && MusicSessionState.ValidTimeline(timeline);
    public double Progress=>HasProgress?timeline!.At(DateTimeOffset.UtcNow)/timeline.Duration:0;
    public string TimeText=>HasProgress?$"{Clock(timeline!.At(DateTimeOffset.UtcNow))} / {Clock(timeline.Duration)}":"";
    public ICommand ToggleCommand {get;}
    public ICommand NextCommand {get;}
    public ICommand PreviousCommand {get;}
    private static string Clock(double seconds)=>TimeSpan.FromSeconds(Math.Clamp(seconds,0,604800)).ToString(seconds>=3600?@"h\:mm\:ss":@"m\:ss");
    internal void Apply(MediaState? next)
    {
        if(disposed)return;
        state=next;timeline=MusicSessionState.ValidTimeline(next?.Timeline)?next!.Timeline:null;
        string key=next==null?"":string.Join('\u001f',next.Id,next.Title,next.Artist,next.Album);
        if(key!=track)
        {
            track=key;artworkGeneration++;artworkCancellation?.Cancel();artworkCancellation?.Dispose();artworkCancellation=null;
            artwork=null;controlMessage="";
            if(next!=null){artworkCancellation=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);artworkCancellation.CancelAfter(TimeSpan.FromSeconds(4));artworkTask=LoadArtwork(next,artworkGeneration,artworkCancellation.Token);}
        }
        Notify();CommandsChanged();
    }
    internal void SetPreviewArtwork(ImageSource image){artwork=image;Notify(nameof(Artwork));Notify(nameof(HasArtwork));}
    internal Task ArtworkReady=>artworkTask;
    private async Task LoadArtwork(MediaState expected,long generation,CancellationToken token)
    {
        try
        {
            var bytes=expected.Cover??await adapter.ReadArtworkAsync(expected.Id,expected.Title,expected.Artist,token);
            if(bytes is not{Length:>0 and <=2*1024*1024} || token.IsCancellationRequested)return;
            var image=await Task.Run(()=>
            {
                using var stream=new MemoryStream(bytes);var bitmap=new BitmapImage();bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;
                bitmap.DecodePixelWidth=96;bitmap.StreamSource=stream;bitmap.EndInit();bitmap.Freeze();return bitmap;
            },token);
            if(disposed || token.IsCancellationRequested || generation!=artworkGeneration)return;
            artwork=image;Notify(nameof(Artwork));Notify(nameof(HasArtwork));
        }
        catch(Exception ex) when(ex is OperationCanceledException or IOException or ArgumentException or InvalidOperationException or System.Runtime.InteropServices.COMException or NotSupportedException or UnauthorizedAccessException or System.Runtime.InteropServices.InvalidComObjectException)
        {if(ex is not OperationCanceledException)FileLog.Write("media.artwork",ex.GetType().Name);}
    }
    internal void UpdateTimeline(HoverHub.Core.MediaTimeline? value)
    {if(disposed)return;timeline=MusicSessionState.ValidTimeline(value)?value:null;Notify(nameof(HasProgress));Notify(nameof(Progress));Notify(nameof(TimeText));}
    private async Task Execute(string operation)
    {
        if(disposed || busy || state==null || operation.Length==0)return;
        var expected=state;string expectedTrack=track;busy=true;CommandsChanged();
        using var request=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);request.CancelAfter(TimeSpan.FromSeconds(3));
        try
        {
            var result=await adapter.ExecuteAsync(CommandRequest.Create(operation,new{session=expected.Id}),request.Token);
            if(!disposed && state?.Id==expected.Id && track==expectedTrack){controlMessage=result.Success?"":result.Message;Notify(nameof(ControlMessage));Notify(nameof(HasControlMessage));}
            // Never predict playback state; wait for the adapter's next observation.
        }
        catch(OperationCanceledException){if(!disposed && track==expectedTrack){controlMessage="播放器响应超时，请稍后重试";Notify(nameof(ControlMessage));Notify(nameof(HasControlMessage));}}
        catch(Exception ex) when(ex is System.Runtime.InteropServices.COMException or InvalidOperationException)
        {if(!disposed && track==expectedTrack){controlMessage="播放器已退出或暂时不可控制";Notify(nameof(ControlMessage));Notify(nameof(HasControlMessage));}}
        finally{busy=false;CommandsChanged();}
    }
    private void CommandsChanged()
    {
        Notify(nameof(CanToggle));Notify(nameof(CanNext));Notify(nameof(CanPrevious));
        foreach(var command in new[]{ToggleCommand,NextCommand,PreviousCommand})((MediaActionCommand)command).Refresh();
    }
    private void Notify([CallerMemberName]string? name=null)=>PropertyChanged?.Invoke(this,new(name));
    private void Notify()
    {foreach(string name in new[]{nameof(Title),nameof(Artist),nameof(Source),nameof(Playback),nameof(Playing),nameof(PlayLabel),nameof(PlayGlyph),nameof(PlayGeometry),nameof(Available),nameof(HasProgress),nameof(Progress),nameof(TimeText),nameof(Artwork),nameof(HasArtwork),nameof(ControlMessage),nameof(HasControlMessage)})Notify(name);}
    public void Dispose()
    {if(disposed)return;disposed=true;timeline=null;artworkGeneration++;artworkCancellation?.Cancel();lifetime.Cancel();artworkCancellation?.Dispose();lifetime.Dispose();Notify();CommandsChanged();}
}

internal sealed class MediaActionCommand(Func<Task> execute,Func<bool> canExecute) : ICommand
{
    public event EventHandler? CanExecuteChanged;
    public bool CanExecute(object? parameter)=>canExecute();
    public async void Execute(object? parameter){if(CanExecute(parameter))await execute();}
    internal void Refresh()=>CanExecuteChanged?.Invoke(this,EventArgs.Empty);
}
