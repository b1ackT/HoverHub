using System.IO;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using HoverHub.App;
using HoverHub.Core;

static class Checks
{
    static void Check(bool value,string message){if(!value)throw new Exception(message);}
    [STAThread] static void Main(string[] args)
    {
        var own=new WarThunderMapObject("aircraft","Player","",.5,.5,0,-1);
        var snapshot=new WarThunderSnapshot(DateTimeOffset.UtcNow,new(true,"fixture","air",1000,null,null,null,100),own,[own],"fixture",true,true,"running",0,0,[],[],null,
            new Dictionary<string,string>{{"map_min","[-20000,-20000]"},{"map_max","[20000,20000]"}},new Dictionary<string,string>{{"H, m","1000"}});
        var calibration=new AirRadarCalibration();var detection=new VisualMapDetection(.5,.5,8,.02,.01);
        var north=AirRadarProjection.Project(detection,calibration,snapshot)!;
        Check(Math.Abs(north.X-.5)<.00001 && Math.Abs(north.Y-.25)<.00001 && north.SlantRangeMeters==10000,"North projection/units or slant range failed.");
        Check(north.HorizontalMinMeters<1 && north.AltitudeMin==-9000 && north.AltitudeMax==11000 && !north.ElevationCalibrated,"Unknown elevation was assigned a false exact height.");
        var east=AirRadarProjection.Project(detection,calibration,snapshot with{Player=own with{Dx=1,Dy=0}})!;
        Check(Math.Abs(east.X-.75)<.00001 && Math.Abs(east.Y-.5)<.00001,"Heading rotation failed.");
        var elevated=AirRadarProjection.Project(detection,calibration with{ElevationCalibrated=true,ElevationCenterDegrees=30,ElevationHalfWidthDegrees=0},snapshot)!;
        Check(Math.Abs(elevated.EstimatedAltitude!.Value-6000)<.001 && Math.Abs((.5-elevated.Y)*40000-8660.254)<.01,"Slant/elevation conversion was treated as horizontal range.");
        Check(AirRadarProjection.Project(detection,calibration,snapshot with{Vehicle=snapshot.Vehicle with{Army="tank"}})==null,"Tank data was projected as aircraft radar.");
        Check(AirRadarProjection.Project(detection,calibration,snapshot with{MapValues=null})==null,"Missing map scale produced plausible metres.");
        byte[] pixels=new byte[128*128*4];
        for(int y=40;y<42;y++)for(int x=40;x<45;x++){int i=(y*128+x)*4;pixels[i]=10;pixels[i+1]=230;pixels[i+2]=10;pixels[i+3]=255;}
        for(int x=10;x<115;x++){int i=(10*128+x)*4;pixels[i+1]=230;}
        Check(AirRadarProjection.DetectGreen(pixels,128,128).Length==1,"Green contact detector accepted a long grid line.");
        Check(AirRadarProjection.DetectGreen(pixels,128,128,[new(.2,.2,.2,.2)]).Length==0,"Static radar exclusion failed.");
        var observed=calibration with{RangeMeters=74000,AzimuthDegrees=120,ScanAzimuthDegrees=60,ScanElevationDegrees=15};
        var offCenter=AirRadarProjection.Project(detection with{X=.75},observed,snapshot)!;
        Check(Math.Abs(offCenter.SlantRangeMeters-37000)<.001 && Math.Abs(offCenter.BearingDegrees-30)<.001,"Display axis was confused with antenna scan width.");
        var coverage=AirRadarProjection.Coverage(observed,snapshot,true)!;
        Check(coverage.DisplayAzimuthDegrees==120 && coverage.ScanAzimuthDegrees==60 && coverage.RangeMeters==74000,"Scale/scan coverage metadata lost.");
        var tracks=new AirRadarTracks();var time=DateTimeOffset.UtcNow;AirRadarContact[] moving=[];
        for(int i=0;i<8;i++)moving=tracks.Observe([north with{X=.5+i*150d/40000,UncertaintyDegrees=1}],time.AddSeconds(i*.5),40000,40000);
        Check(moving[0].VelocityEast is double speed && Math.Abs(speed-300)<.01,"Continuous motion failed metres/second regression.");
        Check(tracks.Observe([],time.AddSeconds(4),40000,40000).Length==0,"Lost targets were extrapolated as observed positions.");
        tracks.Clear();
        for(int i=0;i<8;i++)moving=tracks.Observe([north with{X=.5+(i%2)*5d/40000}],time.AddSeconds(i*.5),40000,40000);
        Check(moving[0].VelocityEast==null,"Static jitter generated a velocity.");
        byte[] rwr=new byte[128*128*4];
        for(int y=21;y<25;y++)for(int x=62;x<66;x++){int i=(y*128+x)*4;rwr[i+2]=240;rwr[i+1]=120;}
        var headUp=RwrProjection.Detect(rwr,128,128,90,false);var northUp=RwrProjection.Detect(rwr,128,128,90,true);
        Check(headUp.Length==1 && Math.Abs(headUp[0].BearingDegrees-90)<6 && northUp.Length==1 && (northUp[0].BearingDegrees<6 || northUp[0].BearingDegrees>354),"RWR north-up/head-up conversion failed.");
        Check(headUp[0].RangeMeters==null && !headUp[0].MissileConfirmed,"RWR radius invented distance or classified an emitter as a missile.");
        Check(RwrProjection.Detect(rwr,128,128,90,false,[new(.4,.1,.2,.2)]).Length==0,"RWR static mask failed.");
        var now=DateTimeOffset.UtcNow;
        var validTimeline=new HoverHub.Core.MediaTimeline(30,100,true,1,now);
        Check(MusicSessionState.Create("m","cloudmusic.exe","歌曲","歌手","Playing",validTimeline).Progress(now)==.3,"Music progress semantics failed.");
        Check(MusicSessionState.Create("m","cloudmusic.exe","music:cloudmusic.exe","{}","Playing",validTimeline with{Position=-1}).MetadataValid==false,"Raw payload leaked as a music title.");
        Check(MusicSessionState.Text("[Live] Song")=="[Live] Song" && MusicSessionState.Text("[1,2]")=="", "Music title filtering confused display text with raw JSON.");
        Check(!MusicSessionState.ValidTimeline(validTimeline with{Duration=double.NaN}) && !MusicSessionState.ValidTimeline(validTimeline with{Position=1010}) && !MusicSessionState.ValidTimeline(validTimeline with{Rate=-1}),"Invalid timelines were accepted.");
        Check((validTimeline with{Playing=false}).At(now.AddSeconds(30))==30,"Paused progress advanced.");
        Check(MediaPriority.Select([new("paused","preferred",false,false),new("playing","other",true,true)],"preferred")=="playing","Paused preferred app displaced active playback.");
        const string terrainJson="""{"meta":{"map":"fixture","crs":"replay-world-meters","source":"hm2","bounds":{"minX":-20000,"minY":-20000,"maxX":20000,"maxY":20000},"contourIntervalM":200},"contours":[{"elev":200,"lines":[[-12000,-12000,12000,-12000,12000,12000,-12000,12000,-12000,-12000]]},{"elev":1000,"lines":[[-4000,-4000,4000,-4000,4000,4000,-4000,4000,-4000,-4000]]}]}""";
        var terrain=TerrainContours.Parse(Encoding.UTF8.GetBytes(terrainJson),"fixture");
        Check(terrain.MatchesBounds(snapshot) && terrain.Lines[0].Points[0].Y==.8,"Terrain bounds/north-up coordinates failed.");
        bool rejected=false;try{TerrainContours.Parse(Encoding.UTF8.GetBytes(terrainJson),"wrong_map");}catch(ArgumentException){rejected=true;}Check(rejected,"Different map terrain was accepted.");
        Check(!terrain.MatchesBounds(snapshot with{MapValues=new Dictionary<string,string>{{"map_min","[0,0]"},{"map_max","[40000,40000]"}}}),"Same-size/different-origin terrain was accepted.");
        if(args.Contains("--sample"))
        {
            string file=Path.Combine(Environment.CurrentDirectory,"artifacts","avg_berlin_contours.json");
            var sample=TerrainContours.Parse(File.ReadAllBytes(file),"avg_berlin");Check(sample.Lines.Length>0,"Published contour sample had no lines.");
            Console.WriteLine("PASS real WT-MAP-ANALYZE avg_berlin sample; contours="+sample.Lines.Length+"; interval="+sample.Interval);
        }
        var type=typeof(MainWindow).Assembly.GetType("HoverHub.App.TacticalMap3DSurface")!;var surface=(FrameworkElement)Activator.CreateInstance(type,true)!;
        var anchor=typeof(MainWindow).GetMethod("AnchoredX",BindingFlags.Static|BindingFlags.NonPublic)!;
        var work=new Rect(0,0,1000,800);
        Check((double)anchor.Invoke(null,[new Rect(0,0,280,40),380d,work])! == 0 && (double)anchor.Invoke(null,[new Rect(720,0,280,40),380d,work])! == 620,"Docked container did not preserve its left/right edge.");
        var camera=new TacticalCamera(2,135,-20,75);
        var pivot=camera.Project(120,250,1000,120,250,1000,1,320,240);
        Check(pivot.X==320 && pivot.Y==240,"Three-axis orbit/zoom moved the own-position anchor.");
        var p1=(camera with{Zoom=1}).Project(220,350,1500,120,250,1000,1,320,240);
        var p2=camera.Project(220,350,1500,120,250,1000,1,320,240);
        Check(Math.Abs((p2.X-320)-2*(p1.X-320))<.000001 && Math.Abs((p2.Y-240)-2*(p1.Y-240))<.000001,"Zoom did not scale around the own-position pivot.");
        Check(new TacticalCamera(100,370,-100,200).Normalized()==new TacticalCamera(12,10,-89,180),"Camera bounds were not enforced.");
        var update=type.GetMethod("Update",BindingFlags.Instance|BindingFlags.NonPublic)!;
        update.Invoke(surface,[snapshot with{Player=own with{X=.2,Y=.8}},null,new[]{north,elevated},135d,-20d,terrain,false,2d,75d,true]);
        var projected=(RadarPoint)type.GetMethod("ProjectWorld",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(surface,[.2,.8,1000d,40000d,40000d,.01,640d,480d])!;
        Check(Math.Abs(projected.X-320)<.001 && Math.Abs(projected.Y-480*.56)<.001,"Renderer used map center rather than the moving player's position/altitude.");
        update.Invoke(surface,[snapshot,null,new[]{north,elevated},25d,45d,terrain,false,1d,0d,true]);
        type.GetProperty("RwrBearings",BindingFlags.Instance|BindingFlags.NonPublic)!.SetValue(surface,headUp);
        type.GetMethod("ConfigureRadarView",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(surface,[coverage,true,true,true]);
        surface.Measure(new Size(640,480));surface.Arrange(new Rect(0,0,640,480));surface.UpdateLayout();
        var image=new RenderTargetBitmap(640,480,96,96,PixelFormats.Pbgra32);image.Render(surface);
        byte[] rendered=new byte[640*480*4];image.CopyPixels(rendered,640*4,0);
        Check(Enumerable.Range(0,640*480).Count(i=>rendered[i*4+1]>120 && rendered[i*4+2]>70)>100,"3D contour/altitude rendering produced no visible geometry.");
        Directory.CreateDirectory("artifacts");var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));using(var file=File.Create(Path.Combine("artifacts","tactical-3d-radar.png")))encoder.Save(file);
        Console.WriteLine("PASS display/scan scale, motion regression/loss/jitter, RWR bearing-only/masks, music timeline/selection guards, radar bearing/range/elevation/uncertainty/map guards, green components/static masks, terrain coordinates/map binding, orthographic 3D rendering; no game capture or input.");
    }
}
