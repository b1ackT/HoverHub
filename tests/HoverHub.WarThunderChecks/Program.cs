using System.Net;
using System.Text;
using System.Text.Json;
using HoverHub.Core;

void Check(bool condition,string message) { if (!condition) throw new Exception(message); }
// Presentation dictionary must not reinterpret unverified enums or convert units by guesswork.
Check(WarThunderFieldCatalog.Describe("indicator","rpm").Label=="发动机转速","RPM label missing.");
Check(WarThunderFieldCatalog.Format("indicator","rpm","700")=="700 转/分","RPM unit incorrect.");
Check(WarThunderFieldCatalog.Format("indicator","first_stage_ammo","15")=="15 发","Ready rack count incorrect.");
Check(WarThunderFieldCatalog.Format("indicator","crew_current","-1").StartsWith("不可用"),"Negative crew became a real count.");
Check(WarThunderFieldCatalog.Format("indicator","gear","4",new Dictionary<string,string>{{"gear_neutral","4"}}).Contains("疑似空挡"),"Neutral-relative inference missing.");
Check(WarThunderFieldCatalog.Format("indicator","gear","7",new Dictionary<string,string>{{"gear_neutral","4"}})=="档位编码 7","Uncalibrated forward gear invented.");
Check(WarThunderFieldCatalog.Format("indicator","gunner_state","0")=="状态码 0","Gunner enum became health/death.");
Check(WarThunderFieldCatalog.Format("indicator","crew_distance","1")=="1" && WarThunderFieldCatalog.Describe("indicator","crew_distance").Unit=="","Crew distance got invented metres.");
Check(WarThunderFieldCatalog.Format("indicator","lws","-1")=="不可用（-1）","LWS unavailable status lost.");
Check(WarThunderFieldCatalog.Describe("state","gear, %").Label=="起落架位置" && WarThunderFieldCatalog.Describe("indicator","gear").Label=="当前档位编码","Ground/air gear collided.");
Check(WarThunderFieldCatalog.Format("state","flaps, %","0.5")=="0.5 %","Percent was rescaled.");
Check(WarThunderFieldCatalog.Format("state","Vy, m/s","-3.5")=="-3.5 m/s","Valid descent value was hidden.");
Check(WarThunderFieldCatalog.Describe("state","RPM 2").Label.Contains("2 号发动机"),"Engine index lost.");
Check(WarThunderFieldCatalog.Format("state","custom, %","42")=="42","Unknown field was transformed.");
Check(WarThunderFieldCatalog.Format("indicator","rpm","NaN")=="不可用" && WarThunderFieldCatalog.Format("indicator","rpm","null")=="—","Missing/nonfinite values leaked.");
Check(WarThunderFieldCatalog.Format("indicator","repair_time","11.487895")=="11.5 秒","Captured repair duration lost its measured seconds.");
Check(WarThunderFieldCatalog.Format("indicator","is_repairing","1")=="正在维修（1）","Captured repair state was not translated.");
Check(WarThunderFieldCatalog.Describe("indicator","repair_time").Confidence.StartsWith("本机实测"),"Measured repair semantics still marked guessed.");
Console.WriteLine("PASS 8111 Chinese labels, explicit units, ground/air namespaces, cautious enums, neutral inference and unknown-value preservation.");
var paths = new List<string>(); int generation = 1; bool badPlayers = false;
var repair=new WarThunderRepairTracker();
var repairNow=DateTimeOffset.UtcNow;
WarThunderSnapshot RepairSample(int tick,double? seconds,bool valid=true,string type="tank")=>new(repairNow.AddSeconds(tick),new(valid,type,"tank",0,0,0,0,0),null,[],"map",true,false,"running",0,0,[new("indicators","available",[])],[],seconds.HasValue?new Dictionary<string,string>{{"is_repairing","1"},{"repair_time",seconds.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)}}:new Dictionary<string,string>());
Check(!repair.Observe(RepairSample(0,10)) && !repair.Observe(RepairSample(1,null)),"Cancelled repair notified.");
Check(!repair.Observe(RepairSample(2,1)) && repair.Observe(RepairSample(3,null)) && !repair.Observe(RepairSample(4,null)),"Repair completion not detected once.");
repair.Observe(RepairSample(5,1));Check(!repair.Observe(RepairSample(6,null,false)),"Invalid vehicle notified.");
repair.Observe(RepairSample(7,1));Check(!repair.Observe(RepairSample(8,null,true,"new-tank")),"Vehicle switch notified.");
repair.Observe(RepairSample(9,1));Check(!repair.Observe(RepairSample(15,null)),"Stale countdown notified.");
var numericRepair=new WarThunderRepairTracker();
var decimalFlag=RepairSample(20,7) with{IndicatorValues=new Dictionary<string,string>{{"is_repairing","1.000000"},{"repair_time","7.0"}}};
Check(!numericRepair.Observe(decimalFlag)&&numericRepair.Observe(RepairSample(21,0)),"Decimal flag or explicit zero after skipped countdown failed");
Check(!numericRepair.Observe(RepairSample(22,0)),"Explicit zero repeated completion");
numericRepair.Observe(RepairSample(23,3));Check(numericRepair.Observe(RepairSample(25,null)),"Polling gap near completion lost event");
numericRepair.Observe(RepairSample(26,8));Check(!numericRepair.Observe(RepairSample(27,null)),"Early cancellation fabricated completion");
numericRepair.Observe(RepairSample(28,1));Check(!numericRepair.Observe(RepairSample(29,null) with{MissionStatus="success"}),"Mission end fabricated completion");
Console.WriteLine("PASS repair completion, deduplication, cancellation, invalid vehicle, vehicle switch and stale sample suppression.");
var handler = new Fake(async (request, ct) =>
{
    await Task.Yield();
    lock(paths) paths.Add(request.RequestUri!.ToString());
    string path = request.RequestUri!.AbsolutePath;
    string json = path switch
    {
        "/indicators" => """{"valid":true,"type":"tankModels/ussr_t_90m_2020","army":"tank","rpm":800,"first_stage_ammo":17,"crew_current":3,"crew_total":3,"speed":0}""",
        "/state" => """{"valid":false}""",
        "/map_info.json" => $$"""{"valid":true,"map_generation":{{generation}},"map_min":[0,0],"map_max":[4096,4096]}""",
        "/map_obj.json" => badPlayers ? """[{"icon":"Player","x":0.1,"y":0.2},{"icon":"Player","x":0.3,"y":0.4}]""" : """[{"type":"ground_model","icon":"Player","x":0.421074,"y":0.563430,"dx":0.939695,"dy":-0.342013},{"type":"ground_model","icon":"MediumTank","color":"#fa0C00","x":0.476035,"y":0.564365}]""",
        "/mission.json" => """{"status":"running"}""",
        "/hudmsg" => generation == 1 ? """{"events":[{"id":5,"msg":"not a verified player kill"}],"damage":[{"id":7,"msg":"damage"}]}""" : """{"events":[{"id":"string id"}],"damage":[]}""",
        _ => "{}"
    };
    return new(HttpStatusCode.OK) { Content = new StringContent(json,Encoding.UTF8,"application/json") };
});
using (var client = new WarThunderClient(handler))
{
    var first = await client.PollAsync();
    Check(first.Vehicle.Valid && first.Vehicle.Rpm == 800 && first.Vehicle.ReadyAmmo == 17 && first.Vehicle.Crew == 3,"Ground indicators failed when state.valid=false.");
    Check(first.IndicatorValues?.GetValueOrDefault("rpm") == "800", "Raw indicator fields were lost before reaching the data panel.");
    Check(first.MapValues?.GetValueOrDefault("map_generation") == "1", "Map fields were lost before reaching the data panel.");
    Check(!first.StateValid && first.OwnPositionAvailable && first.Player!.Dx > .9,"Player position/direction capability failed.");
    Check(first.Objects.Length == 2 && first.EnemyCapability == "unverified_disabled" && first.KillCapability == "unverified_disabled", "Red color or HUD message enabled invented enemy/kill capability.");
    var targets = WarThunderClient.ConfirmedTestDriveTargets(first);
    Check(targets.Length == 1 && targets[0].Id == null && targets[0].ConfirmedEnemy, "Confirmed trial adapter fabricated IDs or lost the red ground target.");
    var redVariant = first with { Objects = first.Objects.Select(x => x.Icon == "MediumTank" ? x with { Color = "#FA3200" } : x).ToArray() };
    Check(WarThunderClient.ConfirmedTestDriveTargets(redVariant).Length == 1,"Reentered trial's observed red palette variant was lost.");
    var unverifiedColor = first with { Objects = first.Objects.Select(x => x with { Color = "#ff00ff" }).ToArray() };
    Check(WarThunderClient.ConfirmedTestDriveTargets(unverifiedColor).Length == 0,"Unknown colors were silently treated as enemies.");
    double worldX = targets[0].X; var ghost = new GhostRadar(); var options = new RadarOptions(); var now = first.Time;
    RadarFrame Frame(double seconds, RadarObservation[] seen, double origin = -.157852, double radius = 1) => new(now.AddSeconds(seconds), first.MapKey, true, seen, [], false, origin, .12686, radius);
    Check(ghost.Apply(Frame(0,targets),options).Count(x => x.Kind == "contact") == 1,"Trial new-contact event missing.");
    var key = ghost.Contacts[0].Key;
    Check(ghost.Apply(Frame(1,targets,origin:-.12),options).All(x => x.Kind != "contact") && ghost.Contacts[0].X == worldX,"Player movement retriggered contact or changed the last observed world position.");
    ghost.Apply(Frame(2,[],origin:-.1),options); Check(ghost.Contacts[0].Lost != null && ghost.Contacts[0].X == worldX,"Lost target did not preserve world position.");
    ghost.Apply(Frame(3,targets),options); Check(ghost.Contacts.Count == 1 && ghost.Contacts[0].Key == key && ghost.Contacts[0].Lost == null,"No-ID target reappearance produced a duplicate Ghost.");
    ghost.Apply(Frame(4,targets,origin:-.9,radius:.1),options); Check(ghost.Contacts[0].Lost == null && !ghost.Contacts[0].Near,"Leaving display range was falsely treated as target disappearance/near.");
    ghost.Apply(Frame(5,[]),options); ghost.Apply(Frame(13,[]),options); Check(ghost.Contacts.Count == 0,"Trial Ghost TTL failed.");
    await client.PollAsync();
    Check(paths.Any(x => x.EndsWith("hudmsg?lastEvt=5&lastDmg=7")),"HUD cursors were not advanced.");
    badPlayers = true; generation = 2; var ambiguous = await client.PollAsync();
    Check(!ambiguous.OwnPositionAvailable && ambiguous.Player == null,"Ambiguous self markers were guessed.");
    await client.PollAsync(); Check(paths.Last(x => x.Contains("hudmsg")).EndsWith("lastEvt=0&lastDmg=0"),"Map transition did not reset HUD cursors.");
    Check(paths.All(x => x.StartsWith("http://127.0.0.1:8111/")) && !paths.Any(x => x.Contains("gamechat")),"Unexpected request target.");
}
using(var imageClient=new WarThunderClient(new Fake((r,c)=>Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content=new ByteArrayContent([1,2,3]) }))))
{ Check((await imageClient.ReadMapImageAsync())?.Length==3,"Map image bytes were lost."); }
using(var imageClient=new WarThunderClient(new Fake((r,c)=>Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content=new ByteArrayContent(new byte[4*1024*1024+1]) }))))
{ Check(await imageClient.ReadMapImageAsync()==null,"Oversized map image was accepted."); }
var markerPlayer=new WarThunderMapObject("ground_model","Player","#fac81e",.5,.5,1,0);
var markerFixture=new WarThunderSnapshot(DateTimeOffset.UtcNow,new(true,"fixture","tank",800,10,3,3,0),markerPlayer,
    [markerPlayer,new("ground_model","MediumTank","#174DFF",.6,.5,null,null),new("ground_model","TankDestroyer","#56D7D7",.4,.5,null,null),new("aircraft","Fighter","#FA0C00",.5,.6,0,1),new("respawn_base_tank","respawn_base_tank","#fa0C00",.5,.4,null,null),new("capture_zone","capture_zone","#fa0C00",.3,.3,null,null)],
    "markers",true,false,"running",0,0,[],[]);
var markers=WarThunderMapMarkers.Read(markerFixture);
Check(markers.Length==3 && markers.Count(x=>x.Side==WarThunderMarkerSide.Blue)==1 && markers.Count(x=>x.Side==WarThunderMarkerSide.Red)==1 && markers.Count(x=>x.Side==WarThunderMarkerSide.Unknown)==1,"Map marker filter confused source vehicles/colors with bases, zones or self.");
Check(WarThunderMapMarkers.Read(markerFixture with { MapValid=false }).Length==0,"Invalid map retained vehicle markers.");
Check(WarThunderMapMarkers.Project(markers[0].Object,markerPlayer,.2) is { X: var projectedX,Y:0 } && Math.Abs(projectedX-.5)<.0001,"Ground marker relative projection failed.");
Check(WarThunderMapMarkers.Project(markers[0].Object,markerPlayer,.02)==null && WarThunderMapMarkers.Project(markers[0].Object,null,.2)==null,"Off-range/no-player markers invented a location.");
var dogtagEvent=new WarThunderHudEvent("damage",10,100,"=TEST= Pilot (T-90M) 击\u200b毁\u200b了 Victim_One (M1A2)");
var dogtag=WarThunderDogtagParser.Parse(dogtagEvent,"=TEST= Pilot","fixture",DateTimeOffset.UtcNow);
Check(dogtag is { Victim:"Victim_One",VictimVehicle:"M1A2",PlayerVehicle:"T-90M",Kind:"击毁" },"Dogtag full-actor Unicode parsing failed.");
Check(WarThunderDogtagParser.Parse(dogtagEvent,"Pilot","fixture",DateTimeOffset.UtcNow)==null,"Dogtag accepted a nickname substring.");
Check(WarThunderDogtagParser.Parse(dogtagEvent with { Message="=TEST= Pilot (T-90M) 击毁了 M1A2" },"=TEST= Pilot","fixture",DateTimeOffset.UtcNow)==null,"Trial NPC became a player dogtag.");
Check(WarThunderDogtagParser.Parse(dogtagEvent with { Message="Other (T-90M) 击毁了 =TEST= Pilot (M1A2)" },"=TEST= Pilot","fixture",DateTimeOffset.UtcNow)==null,"Own death became own dogtag.");
Check(WarThunderDogtagParser.Parse(dogtagEvent with { Message="=TEST= Pilot (苏-30SM2) 击落了 Flyer (F-16)" },"=TEST= Pilot","fixture",DateTimeOffset.UtcNow)?.Kind=="击落","Aircraft kill dogtag missing.");
string journalPath=Path.Combine(Path.GetTempPath(),"HoverHub-dogtags-"+Guid.NewGuid().ToString("N")+".jsonl");
try
{
    var journal=new WarThunderDogtagJournal(journalPath); Check(journal.Add(dogtag!) && !journal.Add(dogtag!) && journal.Total==1,"Dogtag journal duplicate or persistence failure.");
    var reload=new WarThunderDogtagJournal(journalPath); Check(reload.Total==1 && reload.Recent[0].Victim=="Victim_One","Dogtag reload lost history.");
    File.AppendAllText(journalPath,"{partial");
    Check(reload.Add(dogtag! with { Key="fixture-next" }),"Appending after partial record failed.");
    Check(new WarThunderDogtagJournal(journalPath).Total==2,"Partial final record hid later dogtags.");
}
finally { File.Delete(journalPath); }
var aircraft = new WarThunderSnapshot(DateTimeOffset.UtcNow,new(true,"su_30sm2","air",13662,null,null,null,206),
    new("aircraft","Player","",.5,.5,1,0),[],"air",true,true,"running",0,0,[],[],
    new Dictionary<string,string> { ["altitude_hour"]="2347",["speed"]="206" },null,
    new Dictionary<string,string> { ["IAS, km/h"]="743",["TAS, km/h"]="1475",["H, m"]="12350",["M"]="1.41",["Ny"]="1.14",["Vy, m/s"]="-9.6",["Mfuel, kg"]="4798",["AoA, deg"]="NaN" });
var flight = WarThunderFlight.Read(aircraft);
Check(flight.Ias == 743 && flight.Altitude == 12350 && flight.Tas == 1475 && flight.Climb == -9.6 && flight.Aoa == null,"Flight data mixed cockpit needles, units, negative climb or nonfinite values.");
Check(WarThunderFlight.Read(aircraft with { StateValid=false }).Ias == null,"Invalid state retained aircraft values.");
Check(WarThunderFlight.Read(aircraft with { Vehicle=aircraft.Vehicle with { Army="tank" } }).Altitude == null,"Tank data was interpreted as flight state.");
Check(WarThunderClient.ConfirmedTestDriveTargets(aircraft).Length == 0,"Ground trial mapping leaked into aircraft mode.");
using (var parsed = JsonDocument.Parse("""[{"icon":"Player","x":2,"y":0},{"x":"bad","y":0},{"x":0.4,"y":0.5,"dx":1e300}]"""))
{
    var valid = WarThunderClient.ParseObjects(parsed.RootElement);
    Check(valid.Length == 1 && valid[0].Dx == null,"Invalid coordinates/direction escaped validation.");
}
using (var client = new WarThunderClient(new Fake((r,c) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Redirect) { Headers = { Location = new Uri("https://example.invalid/") } }))))
{ Check((await client.PollAsync()).Endpoints.All(x => x.State == "http_302"),"Redirect was accepted as valid telemetry."); }
using (var client = new WarThunderClient(new Fake((r,c) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(new string('x',WarThunderClient.MaximumBytes+1)) }))))
{ Check((await client.PollAsync()).Endpoints.All(x => x.State == "oversized"),"Oversized reply was accepted."); }
using (var client = new WarThunderClient(new Fake((r,c) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("invalid json") }))))
{ Check((await client.PollAsync()).Endpoints.All(x => x.State == "invalid_json"),"Malformed response was accepted."); }
using (var client = new WarThunderClient(new Fake(async (r,c) => { await Task.Delay(3000,c); return new(HttpStatusCode.OK); })))
{ Check((await client.PollAsync()).Endpoints.All(x => x.State == "timeout"),"Deadline was not enforced."); }
using (var client = new WarThunderClient())
{
    using var cancel = new CancellationTokenSource(); cancel.Cancel();
    try { await client.PollAsync(cancel.Token); throw new Exception("Cancellation ignored."); } catch(OperationCanceledException) { }
}
var sample = new WarThunderHudEvent("damage",4,1146,"[C] Tester (T-90M) 击\u200b毁\u200b了 百\u200b夫\u200b长 Mk 10");
var ownKill = WarThunderClient.ParseConfirmedChinesePlayerKill(sample,"[C] Tester");
Check(ownKill?.Target == "百夫长 Mk 10","Zero-width Chinese kill text did not normalize.");
Check(WarThunderClient.ParseConfirmedChinesePlayerKill(sample,"Tester") == null && WarThunderClient.ParseConfirmedChinesePlayerKill(sample with { Message = "[C] Tester2 (T-90M) 击毁了 Target" },"[C] Tester") == null,"Player identity used substring/prefix matching.");
Check(WarThunderClient.ParseConfirmedChinesePlayerKill(sample with { Channel = "events" },"[C] Tester") == null && WarThunderClient.ParseConfirmedChinesePlayerKill(sample with { Message = "[C] Tester (T-90M) 击中了 Target" },"[C] Tester") == null,"Mission/damage event was mistaken for a kill.");
var killsModel = new GhostRadar(); var stamp = DateTimeOffset.UtcNow;
killsModel.Apply(new(stamp,"trial",true,[],[ownKill!,ownKill!]),new());
killsModel.Apply(new(stamp.AddSeconds(1),"trial",true,[],[ownKill!]),new());
Check(killsModel.Kills.Count == 1 && killsModel.Streak == 1 && !killsModel.StreakConfirmed,"Repeated event re-counted or invented a sortie baseline.");
var motion = new RadarMotion(); var motionTime = DateTimeOffset.UtcNow;
motion.Observe("a",0,0,motionTime,100,true); motion.Observe("a",1,0,motionTime,100,true);
Check(Math.Abs(motion.Position("a",motionTime.AddMilliseconds(50),default).X-.5) < .001,"Movement did not interpolate observed points.");
motion.Observe("a",.75,0,motionTime.AddMilliseconds(50),100,true);
Check(Math.Abs(motion.Position("a",motionTime.AddMilliseconds(50),default).X-.5) < .001,"Interrupted movement snapped to the old target.");
Check(motion.Position("a",motionTime.AddSeconds(1),default).X == .75 && !motion.Active(motionTime.AddSeconds(1)),"Visual movement extrapolated or failed to settle.");
Check(motion.Latest("a",default).X == .75,"Frozen view lost the last observed position.");
motion.Observe("a",.2,0,motionTime.AddSeconds(2),100,false); Check(motion.Position("a",motionTime.AddSeconds(2),default).X == .2 && !motion.Active(motionTime.AddSeconds(2)),"Reduced motion did not snap/stop.");
motion.Retain([]); Check(motion.Position("a",motionTime, new(9,9)).X == 9,"Expired movement entries were retained.");
var laneCounts = new System.Collections.Concurrent.ConcurrentDictionary<string,int>();
using (var client = new WarThunderClient(new Fake(async (request,ct) =>
{
    string path = request.RequestUri!.AbsolutePath; laneCounts.AddOrUpdate(path,1,(_,n)=>n+1);
    await Task.Delay(path == "/map_obj.json" ? 15 : 600,ct);
    return new(HttpStatusCode.OK) { Content = new StringContent(path == "/map_obj.json" ? "[]" : "{}") };
})))
{
    await client.PollRealtimeAsync();
    double longest = 0;
    for(int i=0;i<8;i++)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew(); await client.PollRealtimeAsync(); longest = Math.Max(longest,watch.Elapsed.TotalMilliseconds);
        await Task.Delay(100);
    }
    Check(longest < 250,"Slow HUD/metadata blocked the fast coordinate lane.");
    Check(laneCounts["/map_obj.json"] == 9 && laneCounts["/indicators"] <= 3,"All endpoints were polled at coordinate frequency.");
    await Task.Delay(650);
    client.ResetSession(); await client.PollRealtimeAsync(); Check(laneCounts["/indicators"] >= 3,"Session reset reused old metadata.");
    Console.WriteLine("PASS independent coordinate lane under 600ms metadata delay, longest fast poll ms=" + longest.ToString("F1"));
}
Console.WriteLine("PASS motion interpolation, interruption, no extrapolation, freeze point, reduced motion and entry cleanup.");
Console.WriteLine("PASS ground indicators with invalid state, own-marker ambiguity, red!=enemy, HUD!=kill, cursor/reset, invalid points/direction, fixed targets, redirect/size/JSON/timeout/cancel.");
if (args.Contains("--live"))
{
    using var client = new WarThunderClient(); var first = await client.PollAsync(); await Task.Delay(600); var second = await client.PollAsync();
    Check(first.Connected && second.Connected,"Live game source is unavailable.");
    Console.WriteLine(JsonSerializer.Serialize(new { second.Vehicle, second.OwnPositionAvailable, objects = second.Objects.Length, second.MissionStatus, second.StateValid, second.EnemyCapability, second.KillCapability, endpoints = second.Endpoints.Select(x => new { x.Name,x.State,x.Valid }) }));
    await client.PollRealtimeAsync(); var timings = new List<double>();
    for(int i=0;i<10;i++) { var watch = System.Diagnostics.Stopwatch.StartNew(); await client.PollRealtimeAsync(); timings.Add(watch.Elapsed.TotalMilliseconds); await Task.Delay(100); }
    Console.WriteLine("Actual coordinate read latency ms mean=" + timings.Average().ToString("F1") + " max=" + timings.Max().ToString("F1"));
    int playerArg = Array.IndexOf(args,"--player");
    if (playerArg >= 0 && playerArg + 1 < args.Length)
    {
        var parsed = second.HudRecords.Select(x => WarThunderClient.ParseConfirmedChinesePlayerKill(x,args[playerArg+1])).OfType<RadarKill>().ToArray();
        var model = new GhostRadar(); var time = DateTimeOffset.UtcNow;
        model.Apply(new(time,second.MapKey,true,[],parsed),new()); model.Apply(new(time.AddSeconds(1),second.MapKey,true,[],parsed),new());
        Check(model.Kills.Count == parsed.Select(x => x.Id).Distinct().Count(),"Actual HUD records duplicated on re-read.");
        Console.WriteLine("Actual confirmed-player Chinese kill samples parsed/deduplicated: " + model.Kills.Count);
    }
    Console.WriteLine("PASS actual loopback reads across two polls; no combat input or uncalibrated enemy assumptions.");
}
int sampleArg = Array.IndexOf(args,"--sample"), actorArg = Array.IndexOf(args,"--player");
if (sampleArg >= 0 && sampleArg + 1 < args.Length && actorArg >= 0 && actorArg + 1 < args.Length)
{
    using var document = JsonDocument.Parse(File.ReadAllText(args[sampleArg+1]));
    var data = JsonSerializer.SerializeToElement(new { damage = document.RootElement.EnumerateArray().Where(x => x.GetProperty("channel").GetString() == "damage").Select(x => x.GetProperty("event")).ToArray() });
    var parsed = WarThunderClient.ParseHudRecords(data).Select(x => WarThunderClient.ParseConfirmedChinesePlayerKill(x,args[actorArg+1])).OfType<RadarKill>().ToArray();
    Check(parsed.Length > 0,"Captured real sample did not match the confirmed player and kill event.");
    var model = new GhostRadar(); var time = DateTimeOffset.UtcNow;
    model.Apply(new(time,"captured-trial",true,[],parsed),new()); model.Apply(new(time.AddSeconds(1),"captured-trial",true,[],parsed),new());
    Check(model.Kills.Count == parsed.Select(x => x.Id).Distinct().Count(),"Captured records counted twice.");
    Console.WriteLine("PASS captured real Chinese player kill records, format characters and dedup: " + model.Kills.Count);
}
sealed class Fake(Func<HttpRequestMessage,CancellationToken,Task<HttpResponseMessage>> action) : HttpMessageHandler
{ protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancellationToken) => action(request,cancellationToken); }
