using System.Text.Json;
using HoverHub.Core;

void Check(bool c,string error){if(!c)throw new Exception(error);}
if(args.Contains("--notification-text")){NotificationTextChecks.Run();FollowupChecks.Run();return;}
if(args.Contains("--adaptive-hud")){AdaptiveHudChecks.Run();CommandWheelChecks.Run();return;}
if(args.Contains("--session")){SessionEvidenceChecks.Run();return;}
if(args.Contains("--map-voice")){FollowupChecks.Run();return;}
if(args.Contains("--ground")){GroundCopilotChecks.Run();return;}
if(args.Contains("--combat-audio")){CombatAudioChecks.Run();return;}
if(args.Contains("--return")){ReturnNavigationChecks.Run();CommandWheelChecks.Run();return;}
if(args.Contains("--wheel")){CommandWheelChecks.Run();return;}
if(args.Contains("--tactics")){EngagementChecks.Run();BattlefieldChecks.Run();return;}
if(args.Contains("--combat-feedback")){await CombatFeedbackChecks.Run();return;}
if(args.Contains("--mach")){MachChecks.Run();return;}
if(args.Contains("--state-lane")){await StateLaneChecks.Run();return;}
if(args.Contains("--authoring")){await AuthoringChecks.Run(args);return;}
AircraftPerformanceChecks.Run();
if(args.Contains("--export-aircraft"))File.WriteAllText(args[Array.IndexOf(args,"--export-aircraft")+1],AircraftPerformanceCatalog.Export(AircraftPerformanceCatalog.BuiltIn));
if(args.Contains("--aircraft-data"))return;
var now=DateTimeOffset.UtcNow;var board=BlackboardRegistry.Flight();
AircraftAlertChecks.Run();
EngagementChecks.Run();
BattlefieldChecks.Run();
ReturnNavigationChecks.Run();
CommandWheelChecks.Run();
CombatAudioChecks.Run();
GroundCopilotChecks.Run();
SessionEvidenceChecks.Run();
AdaptiveHudChecks.Run();
NotificationTextChecks.Run();
FollowupChecks.Run();
RecordedVoiceChecks.Run(args);
BoardSnapshot Snapshot(double? fuel=15,bool valid=true)=>board.Snapshot(now,("telemetry.valid",valid,"状态机",BoardValidity.Valid),("aircraft.fuel_percent",fuel,"计算",BoardValidity.Valid),("flight.altitude",valid?1234d:null,"8111",BoardValidity.Valid),("copilot.assistance","Normal","状态机",BoardValidity.Valid));
foreach(var (intent,aliases) in LocalVoiceCommandRouter.Aliases)foreach(var alias in aliases)Check(LocalVoiceCommandRouter.Match(alias,1).Command==intent,"Alias failed: "+alias);
Check(!LocalVoiceCommandRouter.Match("RTB",.84).Accepted,"Low-confidence mutation");Check(!LocalVoiceCommandRouter.Match("检查燃油",.4).Accepted,"Low-confidence query");
Check(LocalVoiceCommandRouter.Match("ＲＴＢ",.99).Command==VoiceCommand.Unknown,"Unexpected fuzzy command");Check(!LocalVoiceCommandRouter.Match("please execute this script",1).Accepted,"Unlisted intent");
var interaction=new CopilotInteractionState();interaction.Change(AssistanceState.RTB);interaction.Change(radio:RadioState.Silent);Check(interaction.Current.Assistance==AssistanceState.RTB,"Radio changed assistance");interaction.Change(AssistanceState.Landing);interaction.Change(AssistanceState.Normal);Check(interaction.Current.Radio==RadioState.Silent,"Cancel changed radio");
long revision=interaction.Current.Revision;interaction.Change(AssistanceState.Normal);Check(interaction.Current.Revision==revision,"State not idempotent");
Check(Snapshot(null).Get("aircraft.fuel_percent") is{Value:null,Validity:BoardValidity.Unknown},"Unknown coerced to zero");Check(Snapshot().Get("aircraft.fuel_percent")!.Provenance==BoardSource.Derived,"Missing provenance");
string offline=LocalCopilotReport.Build(VoiceCommand.Status,Snapshot(valid:false));Check(!offline.Contains("1234")&&offline.Contains("不可用"),"Stale flight report");
Check(LocalCopilotReport.Build(VoiceCommand.Status,Snapshot()).Contains("1234"),"Live report omitted data");
Check(LocalCopilotReport.Build(VoiceCommand.Fuel,Snapshot(null)).Contains("未知"),"Missing fuel fabricated");
var bank=new CopilotVoiceBank();Check(bank.Create("landing.smooth","en-US",now)==null,"Unverified touchdown claim");
var first=bank.Create("fuel.low","en-US",now)!;var second=bank.Create("fuel.low","en-US",now)!;Check(first.Text!=second.Text,"Repeated adjacent variation");
double clock=10;var queue=new CopilotQueue(()=>clock){Silent=true};queue.Submit(first);Check(queue.Count==0,"Silence allowed auto voice");
var request=new CopilotCue("request","query","fuel report",70,now.AddSeconds(10)){PlayerRequest=true};queue.Submit(request);Check(queue.Take(now,false,false,"natural")?.Id==request.Id,"Silence or game suppressed explicit query");
queue.CriticalBreaksSilence=false;queue.Submit(bank.Create("fuel.critical","en-US",now)!);Check(queue.Count==0,"Critical bypass setting ignored");
queue.CriticalBreaksSilence=true;var critical=bank.Create("fuel.critical","en-US",now)!;queue.Submit(critical);Check(queue.Take(now,false,false,"natural")?.Critical==true,"Critical priority bypass failed");
queue.Silent=false;queue.Clear();queue.Submit(first);queue.Submit(second);Check(queue.Count==1,"Automatic cooldown ignored");queue.Submit(request);Check(queue.Take(now,true,false,"natural")?.Priority==80,"Priority order incorrect");Check(queue.Take(now,true,false,"natural")?.Id==request.Id,"User query blocked by auto cooldown");
queue.Clear();queue.Submit(first with{Expires=now.AddSeconds(-1)});Check(queue.Count==0,"Expired accepted");queue.Submit(first);queue.Prune(now,false);Check(queue.Count==0,"Stale telemetry voice survived");
var tracked=request with{Id="tracked"};var task=queue.SubmitTracked(tracked,CancellationToken.None);Check(queue.Take(now,false,false,"natural")?.Id=="tracked","Tracked queue missing");queue.Complete("tracked",true);Check(await task,"Speech completion lost");
using(var ct=new CancellationTokenSource()){task=queue.SubmitTracked(request with{Id="cancel"},ct.Token);queue.Take(now,false,false,"natural");ct.Cancel();Check(!await task&&queue.IsCancelled("cancel"),"Cancellation not visible to sink");}
queue.Submit(request with{Id="recovered",Channel="aircraft:overspeed"});queue.Take(now,false,false,"natural");queue.CancelChannel("aircraft:overspeed");Check(queue.IsCancelled("recovered"),"Recovered alert continued speaking");

BehaviorNode N(BehaviorNodeType type,object? p=null,params BehaviorNode[] children)=>new(){Type=type,Name=type.ToString(),Parameters=p==null?[]:JsonSerializer.Deserialize<Dictionary<string,JsonElement>>(JsonSerializer.Serialize(p))!,Children=children.Select(x=>x.Id).ToList()};
BehaviorTreeDefinition Tree(params BehaviorNode[] nodes)=>new(){Nodes=nodes.ToList()};
var dispatcher=new CopilotActionDispatcher();int calls=0;
foreach(var id in new[]{"Speak","ShowAirportGuidance","SaveSample","ShowNotification","ShowFeedback"})dispatcher.Register(new(id,id,"",CopilotActionLifetime.Instant,false),(_,_)=>{Interlocked.Increment(ref calls);return Task.FromResult(new CopilotActionResult(true));});
foreach(var name in CopilotPresets.Names)Check(BehaviorTreeValidator.Validate(CopilotPresets.Create(name),board,dispatcher.Definitions).Length==0,"Invalid preset: "+name);
using var runtime=new BehaviorTreeRuntime(board,dispatcher);
var action=N(BehaviorNodeType.Action,new{action="Speak",phrase="telemetry.restored",cooldown=0});var evt=N(BehaviorNodeType.OnTelemetryRestored,null,action);var root=N(BehaviorNodeType.Root,null,evt);Check(runtime.Replace(Tree(root,evt,action),out _),"Event tree rejected");
var sample=Snapshot() with{Events=new[]{new CopilotEvent(1,"OnTelemetryRestored",now,now.AddSeconds(5))}};
for(int i=0;i<15;i++){runtime.Tick(sample,i*.2);await Task.Delay(2);}Check(calls==1,"Event repeated across ticks");
sample=sample with{Events=new[]{new CopilotEvent(2,"OnTelemetryRestored",now,now.AddSeconds(5))}};for(int i=0;i<8;i++){runtime.Tick(sample,5+i*.2);await Task.Delay(2);}Check(calls==2,"Next event not rearmed");
var comparison=N(BehaviorNodeType.Compare,new{variable="aircraft.fuel_percent",@operator="LessThan",value=20});root=N(BehaviorNodeType.Root,null,comparison);Check(runtime.Replace(Tree(root,comparison),out _),"Compare invalid");Check(runtime.Tick(Snapshot(null),0)==BehaviorStatus.Failure,"Unknown numeric comparison passed");
var duration=N(BehaviorNodeType.Duration,new{seconds=2},comparison);root=N(BehaviorNodeType.Root,null,duration);Check(runtime.Replace(Tree(root,duration,comparison),out _),"Duration invalid");Check(runtime.Tick(Snapshot(),0)==BehaviorStatus.Running&&runtime.Tick(Snapshot(),1)==BehaviorStatus.Running&&runtime.Tick(Snapshot(),2)==BehaviorStatus.Success,"Duration not monotonic");
Check(runtime.Tick(Snapshot(50),3)==BehaviorStatus.Failure&&runtime.Tick(Snapshot(),4)==BehaviorStatus.Running&&runtime.Tick(Snapshot(),5.9)==BehaviorStatus.Running&&runtime.Tick(Snapshot(),6)==BehaviorStatus.Success,"Interrupted duration failed to restart");
var change=N(BehaviorNodeType.StateChanged,new{variable="aircraft.fuel_percent"});root=N(BehaviorNodeType.Root,null,change);runtime.Replace(Tree(root,change),out _);Check(runtime.Tick(Snapshot(15),0)==BehaviorStatus.Failure&&runtime.Tick(Snapshot(14),1)==BehaviorStatus.Success&&runtime.Tick(Snapshot(14),2)==BehaviorStatus.Failure,"StateChanged repeated or fabricated initial event");
var capability=N(BehaviorNodeType.IsAvailable,new{variable="telemetry.valid"});var capabilityRoot=N(BehaviorNodeType.Root,null,capability);using(var capabilityRuntime=new BehaviorTreeRuntime(board,dispatcher)){capabilityRuntime.Replace(Tree(capabilityRoot,capability),out _);Check(capabilityRuntime.Tick(Snapshot(valid:false),0)==BehaviorStatus.Failure,"Unavailable boolean passed capability check");}
var invalid=CopilotPresets.Create("Minimal Monitor");invalid.Nodes.First(x=>x.Type==BehaviorNodeType.Action).Parameters["phrase"]=JsonSerializer.SerializeToElement("landing.smooth");Check(!runtime.Replace(invalid,out _)&&runtime.Tick(Snapshot(13),3)==BehaviorStatus.Success,"Invalid edit replaced running tree");
var journal=new CopilotEventJournal();journal.Publish("OnMapChanged",now);Check(journal.Snapshot(now).Length==1&&journal.Snapshot(now.AddSeconds(6)).Length==0,"Event TTL");
string directory=Path.Combine(Path.GetTempPath(),"HoverHub-VoiceChecks-"+Guid.NewGuid().ToString("N"));
await using(var recorder=new CopilotFlightRecorder(directory)){recorder.Observe(Snapshot(),true);recorder.Observe(Snapshot() with{Time=now.AddMilliseconds(200)},true);Check(recorder.ValidSeconds>.19,"Recorder not independent");recorder.Mark("test","no private identity",now);}
var lines=File.ReadAllLines(Directory.GetFiles(directory,"*.jsonl").Single());var replay=CopilotFlightRecorder.Replay(lines[0],board);Check(replay.Simulated&&replay.Get("flight.altitude")?.Value is double value&&value==1234,"Offline replay failed");
int export=Array.IndexOf(args,"--export");if(export>=0&&export+1<args.Length){Directory.CreateDirectory(args[export+1]);foreach(var name in CopilotPresets.Names)File.WriteAllText(Path.Combine(args[export+1],name+".json"),JsonSerializer.Serialize(CopilotPresets.Create(name),BehaviorTreeDefinition.Json));File.WriteAllText(Path.Combine(args[export+1],"voice-bank.json"),JsonSerializer.Serialize(CopilotVoiceBank.Phrases,BehaviorTreeDefinition.Json));}
Console.WriteLine("PASS V0.3 bilingual fixed aliases, confidence, independent states, Unknown/provenance, truthful reports, voice variants/silence/priority/TTL/cooldown/cancellation, event lifecycle, duration/state change, four presets, atomic validation, async recorder and dry-run replay.");
runtime.Replace(CopilotPresets.Create("Flight Assistant"),out _);var perfBoard=Snapshot(50);for(int i=0;i<100;i++)runtime.Tick(perfBoard,100+i*.2);
long allocated=GC.GetAllocatedBytesForCurrentThread();var watch=System.Diagnostics.Stopwatch.StartNew();for(int i=0;i<5000;i++)runtime.Tick(perfBoard,200+i*.2);watch.Stop();allocated=GC.GetAllocatedBytesForCurrentThread()-allocated;
Console.WriteLine($"MEASURE default tree without actions: {watch.Elapsed.TotalMilliseconds/5000:0.0000} ms/tick, {allocated/5000} B/tick; 5 Hz estimated runtime allocation {allocated/1000.0:0.0} B/s. This is a runtime microbenchmark, not in-game CPU/GPU or FPS.");
