using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using System.Diagnostics;
using HoverHub.Core;
namespace HoverHub.App;

// A real, self-relative 3D navigation scene. This is our own virtual camera,
// not the game's camera. Distances share a fixed scale; no 2D perspective boxes.
internal sealed class LandingRoute3DView : Grid
{
    internal Viewport3D Viewport{get;}=new();
    private readonly ModelVisual3D aircraft=new(),direction=new(),corridor=new();
    private readonly Model3D plane=AircraftAttitudeWindow.Airplane(),arrow=AircraftAttitudeWindow.Arrow(Colors.LimeGreen);
    private readonly QuaternionRotation3D pose=new(),steering=new();
    private readonly MeshGeometry3D gateMesh=new();
    private readonly GeometryModel3D gates;
    private readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(33)};
    private LandingGuidance? from,to,shown;
    private long started;
    private bool hadFrame;
    internal int GateCount{get;private set;}
    internal LandingRoute3DView()
    {
        IsHitTestVisible=false;Children.Add(Viewport);
        Viewport.Camera=new PerspectiveCamera(new Point3D(0,1.5,4.5),new Vector3D(0,-1.5,-4.5),new Vector3D(0,1,0),55);
        var light=new Model3DGroup();light.Children.Add(new AmbientLight(Color.FromRgb(150,150,150)));light.Children.Add(new DirectionalLight(Colors.White,new(-1,-2,-3)));Viewport.Children.Add(new ModelVisual3D{Content=light});
        var p=new Transform3DGroup();p.Children.Add(new ScaleTransform3D(.4,.4,.4));p.Children.Add(new RotateTransform3D(pose));plane.Transform=p;
        var a=new Transform3DGroup();a.Children.Add(new ScaleTransform3D(.55,.55,.55));a.Children.Add(new RotateTransform3D(steering));a.Children.Add(new TranslateTransform3D(0,.4,0));arrow.Transform=a;
        var material=new EmissiveMaterial(new SolidColorBrush(Color.FromRgb(20,95,235)));material.Freeze();gates=new(gateMesh,material){BackMaterial=material};
        Viewport.Children.Add(aircraft);Viewport.Children.Add(direction);Viewport.Children.Add(corridor);
        timer.Tick+=(_,_)=>Interpolate();Unloaded+=(_,_)=>timer.Stop();IsVisibleChanged+=(_,_)=>{if(!IsVisible)timer.Stop();};
    }
    private static void Rotate(QuaternionRotation3D rotation,Quaternion target,bool animate)
    {
        var from=rotation.Quaternion;if(Math.Abs(from.X*target.X+from.Y*target.Y+from.Z*target.Z+from.W*target.W)>.999999)return;
        rotation.BeginAnimation(QuaternionRotation3D.QuaternionProperty,null);rotation.Quaternion=from;
        if(animate)rotation.BeginAnimation(QuaternionRotation3D.QuaternionProperty,new QuaternionAnimation(from,target,TimeSpan.FromMilliseconds(110)){UseShortestPath=true});else rotation.Quaternion=target;
    }
    internal void Update(LandingGuidance? frame,AircraftAttitudeFrame? attitude,bool showFrames,bool animate)
    {
        if(frame==null){aircraft.Content=direction.Content=corridor.Content=null;GateCount=0;timer.Stop();from=to=shown=null;hadFrame=false;return;}
        bool smoothPose=animate && hadFrame;hadFrame=true;
        aircraft.Content=plane;direction.Content=arrow;
        Rotate(pose,AircraftAttitudeWindow.WorldRotation(0,attitude?.Pitch??0,attitude?.Roll??0),smoothPose);
        Rotate(steering,AircraftAttitudeWindow.WorldRotation(frame.Aim.Bearing,frame.Aim.ElevationAngle??0,0),smoothPose);
        if(!showFrames){corridor.Content=null;GateCount=0;timer.Stop();to=shown=null;return;}
        bool moved=shown==null || shown.PathCues.Count!=frame.PathCues.Count || shown.PathCues.Zip(frame.PathCues).Any(p=>Math.Abs(p.First.Right-p.Second.Right)+Math.Abs(p.First.Forward-p.Second.Forward)+Math.Abs((p.First.Up??0)-(p.Second.Up??0))>.05);
        if(!moved)return;
        from=shown;to=frame;started=Stopwatch.GetTimestamp();
        if(animate && from!=null){timer.Start();Interpolate();}else{timer.Stop();DrawGates(frame);}
    }
    private void Interpolate()
    {
        if(to==null){timer.Stop();return;}double t=Math.Clamp(Stopwatch.GetElapsedTime(started).TotalMilliseconds/110,0,1);
        if(t>=1 || from==null || !IsVisible){timer.Stop();DrawGates(to);return;}
        var old=from.PathCues.GroupBy(c=>(c.WorldX,c.WorldY,c.WorldHeight)).ToDictionary(g=>g.Key,g=>g.First());
        var cues=to.PathCues.Select(c=>{if(!old.TryGetValue((c.WorldX,c.WorldY,c.WorldHeight),out var a))return c;return c with{Right=a.Right+(c.Right-a.Right)*t,Forward=a.Forward+(c.Forward-a.Forward)*t,Up=a.Up is double y && c.Up is double z?y+(z-y)*t:null};}).ToArray();DrawGates(to with{PathCues=cues});
    }
    private void DrawGates(LandingGuidance frame)
    {
        shown=frame;
        // 1 scene unit = 500 world metres. The avatar and gate corridor width are
        // illustrative, not an asserted aircraft size or actual runway width.
        var cues=frame.PathCues.Take(Math.Max(0,frame.PathCues.Count-1)).Where(c=>!c.Behind && c.Distance>=100 && c.Distance<=16000).Take(20).ToArray();
        var positions=new Point3DCollection();var indices=new Int32Collection();GateCount=cues.Length;
        void Bar(Point3D start,Point3D end,Vector3D normal)
        {
            var along=end-start;if(along.Length<.0001)return;along.Normalize();var side=Vector3D.CrossProduct(along,normal);if(side.Length<.0001)return;side.Normalize();side*=.012;normal.Normalize();normal*=.012;
            Point3D[] corners=[start-side-normal,start+side-normal,start+side+normal,start-side+normal,end-side-normal,end+side-normal,end+side+normal,end-side+normal];int first=positions.Count;foreach(var point in corners)positions.Add(point);
            foreach(int i in new[]{0,1,2,0,2,3,4,6,5,4,7,6,0,4,5,0,5,1,1,5,6,1,6,2,2,6,7,2,7,3,3,7,4,3,4,0})indices.Add(first+i);
        }
        for(int i=0;i<cues.Length;i++)
        {
            var cue=cues[i];var center=new Point3D(cue.Right/500,(cue.Up??0)/500,-cue.Forward/500);
            Vector3D tangent=i+1<cues.Length?new(cues[i+1].Right-cue.Right,(cues[i+1].Up??0)-(cue.Up??0),-(cues[i+1].Forward-cue.Forward)):new(cue.Right,cue.Up??0,-cue.Forward);
            if(tangent.Length<1)tangent=new(0,0,1);tangent.Normalize();var right=Vector3D.CrossProduct(new(0,1,0),tangent);if(right.Length<.001)right=new(1,0,0);right.Normalize();var up=Vector3D.CrossProduct(tangent,right);up.Normalize();
            right*=1.1;up*=.7;Point3D[] corners=[center-right-up,center+right-up,center+right+up,center-right+up];for(int edge=0;edge<4;edge++)Bar(corners[edge],corners[(edge+1)%4],tangent);
        }
        gateMesh.Positions=positions;gateMesh.TriangleIndices=indices;corridor.Content=gates;
    }
}
