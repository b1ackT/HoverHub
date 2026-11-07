using HoverHub.Core;
using System.IO;
using HoverHub.App;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

static class Checks
{
    static void Check(bool value,string message) { if(!value)throw new Exception(message); }
    [STAThread] static void Main(string[] args)
    {
        if(args.Contains("--live-roi")) { Live();return; }
        byte[] pixels=new byte[100*100*4];
        void Dot(int x,int y,int radius,byte r,byte g,byte b)
        { for(int dy=-radius;dy<=radius;dy++)for(int dx=-radius;dx<=radius;dx++){int i=((y+dy)*100+x+dx)*4;pixels[i]=b;pixels[i+1]=g;pixels[i+2]=r;pixels[i+3]=255;} }
        Dot(30,40,2,240,20,20);Dot(70,70,2,30,80,250);Dot(80,20,1,250,20,20);
        var found=VisualMapDetector.Detect(pixels,100,100,400,new());
        Check(found.Length==2 && found.Any(x=>Math.Abs(x.X-.3)<.001 && Math.Abs(x.Y-.4)<.001),"Visual detector lost red components or accepted blue.");
        var masked=VisualMapDetector.Detect(pixels,100,100,400,new(),[new(.2,.3,.2,.2)]);
        Check(masked.Length==1 && Math.Abs(masked[0].X-.8)<.001,"Static icon exclusion failed.");
        Check(VisualMapDetector.Detect(pixels,100,100,400,new(MaximumDiameter:3)).Length==1,"Maximum icon size ignored.");
        bool invalid=false;try { VisualMapDetector.Detect([],100,100,400,new()); }catch(ArgumentException){invalid=true;} Check(invalid,"Invalid image buffer accepted.");
        Check(new NormalizedArea(.78,.62,.21,.37).Valid && !new NormalizedArea(0,0,1,1).Valid,"Capture bounds allowed the whole desktop/game.");
        var tracker=new VisualMapTracker();var now=DateTimeOffset.UtcNow;
        tracker.Observe([found[0]],now,8); string id=tracker.Contacts[0].Id;
        tracker.Observe([found[0] with { X=found[0].X+.01 }],now.AddSeconds(1),8);Check(tracker.Contacts.Count==1 && tracker.Contacts[0].Id==id,"Observed candidate did not associate.");
        tracker.Observe([],now.AddSeconds(2),8);Check(tracker.Contacts[0].Lost!=null,"Missing candidate did not become last-known ghost.");
        tracker.Observe([found[0]],now.AddSeconds(3),8);Check(tracker.Contacts.Count==1 && tracker.Contacts[0].Lost==null,"Reappearance did not merge.");
        tracker.Observe([],now.AddSeconds(4),8);tracker.Observe([],now.AddSeconds(12),8);Check(tracker.Contacts.Count==0,"Expired visual ghost remained.");
        var assembly=typeof(MainWindow).Assembly;
        var surfaceType=assembly.GetType("HoverHub.App.RadarSurface")!;
        var presentationType=assembly.GetType("HoverHub.App.VisualGhostPresentation")!;
        var surface=(FrameworkElement)Activator.CreateInstance(surfaceType,true)!;
        var image=BitmapSource.Create(100,100,96,96,PixelFormats.Bgra32,null,pixels,400); image.Freeze();
        var frame=Activator.CreateInstance(presentationType,[image,new VisualMapContact[]{new() { Id="test",X=.3,Y=.4,Seen=now }},true,"fixture",now,8d])!;
        surfaceType.GetProperty("ShowVisual",BindingFlags.Instance|BindingFlags.NonPublic)!.SetValue(surface,true);
        surfaceType.GetProperty("Visual",BindingFlags.Instance|BindingFlags.NonPublic)!.SetValue(surface,frame);
        surface.Measure(new Size(440,220));surface.Arrange(new Rect(0,0,440,220));surface.UpdateLayout();
        var bitmap=new RenderTargetBitmap(440,220,96,96,PixelFormats.Pbgra32);bitmap.Render(surface);
        byte[] rendered=new byte[440*220*4];bitmap.CopyPixels(rendered,440*4,0);
        Check(Enumerable.Range(0,220).Any(y=>Enumerable.Range(220,220).Any(x=>rendered[(y*440+x)*4+3]>0)),"Additive visual panel did not render.");
        string output=Path.Combine(Environment.CurrentDirectory,"artifacts","visual-ghost-check.png");Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using(var file=File.Create(output))encoder.Save(file);
        Console.WriteLine("PASS visual red components, static masks, icon size, image/ROI bounds, track/reappearance/expiry, additive WPF rendering; no game capture or audio used.");
    }
    static void Live()
    {
        var type=typeof(MainWindow).Assembly.GetType("HoverHub.App.GameMapCapture")!;
        object?[] values=[(nint)0,null];
        bool available=(bool)type.GetMethod("TryGame",BindingFlags.NonPublic|BindingFlags.Static)!.Invoke(null,values)!;
        if(!available) { Console.WriteLine("LIVE: no visible game client; captured nothing.");return; }
        nint hwnd=(nint)values[0]!;
        bool foreground=(bool)type.GetMethod("Foreground",BindingFlags.NonPublic|BindingFlags.Static)!.Invoke(null,[hwnd])!;
        if(!foreground) { Console.WriteLine("LIVE: game not foreground; captured nothing.");return; }
        var area=type.GetMethod("Region",BindingFlags.NonPublic|BindingFlags.Static)!.Invoke(null,[values[1],new NormalizedArea(.78,.62,.21,.37)]);
        var frame=type.GetMethod("Capture",BindingFlags.NonPublic|BindingFlags.Static)!.Invoke(null,[area])!;
        // Explicit one-shot developer validation; product defaults never persist screenshots.
        var image=(BitmapSource)frame.GetType().GetProperty("Image")!.GetValue(frame)!;
        string path=Path.Combine(Environment.CurrentDirectory,"artifacts","visual-live-default-roi.png");Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));using(var file=File.Create(path))encoder.Save(file);
        Console.WriteLine($"LIVE: user-requested minimap ROI only {image.PixelWidth}x{image.PixelHeight}; saved ignored local artifact, no network/upload.");
    }
}
