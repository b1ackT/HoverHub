using System.Net;
using System.Text.Json;
using HoverHub.Core;
void Check(bool ok,string why){if(!ok)throw new Exception(why);}
void Near(double a,double b,string why)=>Check(Math.Abs(a-b)<.00001,why+$" {a} != {b}");
using var objects=JsonDocument.Parse("""[{"type":"airfield","sx":-0.1,"sy":0.2,"ex":1.2,"ey":0.2},{"type":"airfield","sx":0,"sy":0,"ex":0,"ey":0},{"type":"airfield","sx":0,"sy":0,"ex":1},{"type":1,"sx":0,"sy":0,"ex":1,"ey":1},{"type":"aircraft","icon":"Player","x":0.5,"y":0.5}]""");
var segments=RunwayApproach.ParseRunways(objects.RootElement);
Check(segments.Length==1 && segments[0].Sx==-.1 && segments[0].Ex==1.2,"Runway segment clamped, missing or malformed geometry accepted.");
Check(WarThunderClient.ParseObjects(objects.RootElement).Length==1,"Runway treated as a point.");
using var map=JsonDocument.Parse("""{"valid":true,"map_min":[-1000,2000],"map_max":[9000,22000]}""");
var bounds=RunwayApproach.ParseBounds(map.RootElement)!;
Near(bounds.Meters(.5,.5).X,4000,"Nonzero X origin");Near(bounds.Meters(.5,.5).Y,12000,"Non-square Y range");
var runway=new RunwaySegment(.5,.5,.5,.4); // Northbound, entry at (4000,12000)
double expected=2000*Math.Tan(3*Math.PI/180);
var centered=RunwayApproach.Read(runway,bounds,.5,.6,false,300+expected,300)!;
Near(centered.Distance,2000,"Distance to entry");Near(centered.Lateral,0,"Centerline");Near(centered.HeightError!.Value,0,"3 degree slope");
var left=RunwayApproach.Read(runway,bounds,.49,.6,false,300+expected,300)!;
Near(left.Lateral,-100,"Left signed offset");
var rightHigh=RunwayApproach.Read(runway,bounds,.51,.6,false,400+expected,300)!;
var low=RunwayApproach.Read(runway,bounds,.5,.6,false,200+expected,300)!;
var reverse=RunwayApproach.Read(runway,bounds,.51,.3,true,null,null)!;
Near(reverse.Distance,2000,"Reverse entry distance");Near(reverse.Lateral,-100,"Reverse lateral sign");
Check(reverse.HeightError==null,"Uncalibrated height invented.");
Check(RunwayApproach.Read(runway,bounds,double.NaN,.5,false,null,null)==null,"Invalid player position accepted.");
Check(RunwayApproach.Read(new(.5,.5,.5,.5),bounds,.5,.6,false,null,null)==null,"Degenerate runway accepted.");
Check(RunwayApproach.Read(runway,new(0,0,0,1),.5,.5,false,null,null)==null,"Invalid map extent accepted.");
var handler=new Fake((r,ct)=>Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(r.RequestUri!.AbsolutePath switch
{
    "/map_obj.json"=>objects.RootElement.GetRawText(),"/map_info.json"=>map.RootElement.GetRawText(),
    "/state"=>"""{"valid":true,"H, m":123.5}""",_=>"{}"
})}));
using var client=new WarThunderClient(handler);var snapshot=await client.PollAsync();
Check(snapshot.Runways.Length==1 && snapshot.RunwayBounds==bounds && snapshot.Player!=null,"Snapshot wiring lost runway/bounds/player.");
Near(RunwayApproach.Altitude(snapshot)!.Value,123.5,"State altitude");
Check(RunwayApproach.Altitude(snapshot with{StateValid=false})==null,"Invalid state leaked altitude.");
var path=AircraftLandingGuidance.Path(runway,bounds,false,300)!;
var fixedPoint=path.At(5000);
WarThunderSnapshot Aircraft(double x,double y,double heading,double height)=>snapshot with
{Player=new("aircraft","Player","",x,y,Math.Sin(heading*Math.PI/180),-Math.Cos(heading*Math.PI/180)),RunwayBounds=bounds,StateValid=true,StateValues=new Dictionary<string,string>{{"H, m",height.ToString(System.Globalization.CultureInfo.InvariantCulture)}}};
var north=AircraftLandingGuidance.Read(Aircraft(.49,.6,0,505),path)!;
var east=AircraftLandingGuidance.Read(Aircraft(.49,.6,90,505),path)!;
Check(east.Runway.Display.X<north.Runway.Display.X,"Turning right did not move fixed runway marker left.");
Check(east.Aim.WorldX==north.Aim.WorldX && east.Aim.WorldY==north.Aim.WorldY,"Stationary yaw moved the world-space join point.");
var closer=AircraftLandingGuidance.Read(Aircraft(.49,.55,0,450),path)!;
Check(closer.Runway.Distance<north.Runway.Distance,"Distance to airport did not decrease while moving toward it.");
Check(north.Reading!.Lateral<0 && north.Runway.Right>0 && north.Aim.Display.X>0,"Left-of-axis aircraft must receive right correction.");
Check(north.Reading.HeightError>0 && north.Aim.Display.Y>0,"High aircraft must receive downward indication.");
var passed=AircraftLandingGuidance.Read(Aircraft(.5,.48,0,300),path)!;
Check(passed.Runway.Behind && passed.Aim.Behind && passed.Phase.Contains("已越入口"),"Passed target shown in front.");
Check(path.At(5000)==fixedPoint,"Aircraft movement changed world-space standard approach path.");
Near(north.HeadingError!.Value,0,"Runway heading error");Near(east.HeadingError!.Value,-90,"Heading error must request left turn");
var noHeight=AircraftLandingGuidance.Read(Aircraft(.49,.6,0,505),path with{Elevation=null})!;
Check(noHeight.Aim.ElevationAngle==null && noHeight.Reading!.HeightError==null,"Uncalibrated vertical guidance invented.");
Check(AircraftLandingGuidance.Read(Aircraft(.49,.6,0,505) with{Player=snapshot.Player},path)==null,"Missing heading guessed.");
var airport=AircraftLandingGuidance.Read(Aircraft(.49,.6,0,505),null,(4000d,12000d))!;
Check(airport.Reading==null && airport.HeadingError==null && airport.Aim.WorldHeight==null,"Point-only airport fabricated a runway/altitude.");
Near(AircraftLandingGuidance.Wrap(359-1),-2,"Heading wrap");
var motion=new RadarMotion();var now=DateTimeOffset.UtcNow;motion.Observe("cue",0,0,now,100,true);motion.Observe("cue",1,0,now,100,true);
Near(motion.Position("cue",now.AddMilliseconds(50),default).X,.5,"Lightweight interpolation");Check(!motion.Active(now.AddMilliseconds(110)),"Interpolation never stopped.");
using var pointJson=JsonDocument.Parse("""[{"type":"airfield","x":1.2,"y":0.6}]""");Check(WarThunderClient.ParseAirfields(pointJson.RootElement).Single().X==1.2,"Point-only airport fallback missing/clamped.");
var routeSample=Aircraft(.49,.6,0,505) with{Runways=[runway,new(.9,.9,.9,.8)]};var nearest=FlightRouteGuide.Nearest(routeSample)!;Check(nearest.Runway==runway && !nearest.Reverse,"Wrong nearest airport/entry direction.");
var route=FlightRouteGuide.Landing(path,6000,18000,900,90);Check(route.Points[0].X>6000 && route.Points[^1].X==path.EntryX && route.Points[^1].Y==path.EntryY,"Feeder ignores entry angle or moves fixed runway endpoint.");
int progress=0;var routed=FlightRouteGuide.Follow(north,route,routeSample,ref progress);Check(routed.PathCues.Count>0 && routed.PathCues.All(x=>double.IsFinite(x.Bearing)),"Route points were not transformed into body-relative HUD cues.");
var bombing=FlightRouteGuide.BombingIngress(0,0,1000,90,new(10000,5000,1000),90);Check(bombing.Purpose=="BombingIngress" && bombing.Points[^1]==new GuideWaypoint(10000,5000,1000),"Bombing navigation extension changed target coordinates.");
progress=0;Check(FlightRouteGuide.Read(bombing,routeSample with{Runways=[]},ref progress)?.Phase.Contains("Bombing ingress")==true,"Shared bombing route reader still requires an airport.");
Console.WriteLine("PASS runway parsing/metres, body-relative turn/move/cross-track/high/passed-target scenarios, fixed world path, heading wrap/error, point-only/unknown-height/unknown-heading fallbacks and finite interpolation.");
var gate=new ApproachRangeGate();Check(!gate.Update(20000,10000) && gate.Update(9900,10000) && gate.Update(11000,10000) && !gate.Update(11600,10000),"Landing distance gate/hysteresis wrong.");
var entry=new RunwayEntrySelector();var flight=Aircraft(.5,.65,0,1000) with{Vehicle=new(true,"pose-air","air",0,0,0,0,0),StateValues=new Dictionary<string,string>{{"H, m","1000"},{"TAS, km/h","250"},{"IAS, km/h","230"},{"Vy, m/s","10"}}};
Check(!entry.Update(flight,runway,false,true,0,300),"Closer southern entry was not selected.");var over=flight with{Player=flight.Player! with{Y=.35}};Check(!entry.Update(over,runway,false,true,9,300) && entry.Update(over,runway,false,true,10.1,300) && entry.Update(over,runway,true,true,10.2,300),"Overflight entry reversal or anti-flapping wrong.");
entry=new();entry.Update(flight,runway,false,true,0,300);var ground=over with{StateValues=new Dictionary<string,string>{{"H, m","300"},{"TAS, km/h","5"}}};Check(!entry.Update(ground,runway,false,true,20,300),"Ground roll forced runway reversal.");
var estimator=new AircraftAttitudeEstimator();var first=flight with{Time=DateTimeOffset.UtcNow,IndicatorValues=new Dictionary<string,string>{{"aviahorizon_pitch","-10"},{"aviahorizon_roll","-20"}}};var pose=estimator.Observe(first);Check(pose.Pitch==10 && pose.Roll==20 && pose.TrackHeading==null,"Instrument convention or first track sample wrong.");
var second=first with{Time=first.Time.AddSeconds(.5),Player=first.Player! with{X=.51}};pose=estimator.Observe(second);Near(pose.Heading!.Value,0,"Nose heading changed with ground track");Near(pose.TrackHeading!.Value,90,"Ground course not independent of nose");Near(pose.GroundSpeed!.Value,200,"Position delta speed wrong");Check(pose.TrackElevation>0,"Vertical flight path missing.");
pose=estimator.Observe(second with{Time=second.Time.AddSeconds(.5)});Check(pose.TrackHeading==null && pose.TrackReason.Contains("静止"),"Stationary data fabricated a course.");
pose=estimator.Observe(second with{Time=second.Time.AddSeconds(4),Player=second.Player! with{X=.7}});Check(pose.TrackHeading==null,"Gap extrapolated a flight path.");
pose=estimator.Observe(second with{MapKey="new-map",Time=second.Time.AddSeconds(4.1)});Check(pose.TrackHeading==null,"Map switch reused last track.");
pose=estimator.Observe(second with{Player=null,MapValid=false,IndicatorValues=null});Check(pose.Heading==null && pose.Pitch==null && pose.Roll==null && pose.TrackHeading==null,"Missing attitude/track became zero/nose direction.");
Console.WriteLine("PASS landing range hysteresis, closest-end/overflight reversal, ground-roll suppression, independent nose and measured track, signed attitude, invalid/static/gap/map-change track clearing.");
if(args.Contains("--live-attitude"))
{
    using var live=new WarThunderClient();using var cancel=new CancellationTokenSource(TimeSpan.FromSeconds(8));var tracker=new AircraftAttitudeEstimator();AircraftAttitudeFrame? actual=null;
    for(int i=0;i<3;i++){actual=tracker.Observe(await live.PollAsync(cancel.Token));if(i<2)await Task.Delay(400,cancel.Token);}
    Console.WriteLine(JsonSerializer.Serialize(new{actual!.Heading,actual.Pitch,actual.Roll,actual.TrackHeading,actual.TrackElevation,actual.GroundSpeed,actual.TrackReason}));
}
sealed class Fake(Func<HttpRequestMessage,CancellationToken,Task<HttpResponseMessage>> f):HttpMessageHandler
{protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r,CancellationToken ct)=>f(r,ct);}
