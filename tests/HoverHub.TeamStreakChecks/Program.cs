using HoverHub.Core;

void Check(bool condition,string message) { if(!condition) throw new Exception(message); }
var now=DateTimeOffset.UtcNow;
WarThunderHudEvent Event(int id,string actor,string victim,string word="击毁了")=>new("damage",id,id,$"{actor} (Tank) {word} {victim} (Tank)");
WarThunderSnapshot Frame(params WarThunderHudEvent[] events)=>new(now,new(true,"fixture","tank",800,10,3,3,0),null,[],"map-one",true,false,"running",0,0,[new("hudmsg","available",[])],events);
var parsed=WarThunderCombatParser.Parse(new("damage",1,2,"=SQUAD= Full Name (Vehicle (late)) 击\u200b毁\u200b了 Victim Name (Target)"));
Check(parsed is { Actor:"=SQUAD= Full Name",ActorVehicle:"Vehicle (late)",Victim:"Victim Name",VictimVehicle:"Target" },"Full-name/Unicode/balanced vehicle parsing failed.");
Check(WarThunderCombatParser.Parse(new("damage",1,2,"Pilot (Plane) 击毁了 AI战车"))==null,"Trial NPC without player vehicle form parsed as player.");
Check(WarThunderCombatParser.Parse(new("events",1,2,"Pilot (Plane) 击落了 Enemy (Plane)"))==null,"Wrong event channel accepted.");
Check(WarThunderCombatParser.ParseStandaloneDeath(new("damage",3,3,"Full Name (Plane) 已坠毁。"))?.Player=="Full Name","Standalone observed crash not parsed.");
var options=new TeamStreakOptions();
var engine=new TeamStreakEngine();
Check(!engine.Apply(Frame(Event(1,"Old","Other")),"Me",now,options).Changed && engine.Players.Length==0,"Startup counted historical events.");
engine.SetSide("Enemy",TeamStreakSide.Enemy,now);
int id=2;
TeamStreakBatch Kill(string actor,string victim="Victim")=>engine.Apply(Frame(Event(id++,actor,victim)),"Me",now,options);
for(int i=0;i<3;i++) Check(Kill("Enemy","Victim"+i).Alerts.Length==0,"Three kills triggered >3 rule early.");
var deathAtThree=Kill("Someone","Enemy");
Check(deathAtThree.Alerts.All(x=>x.Kind!="possible_air_spawn"),"Death after exactly3 should not trigger air possibility.");
for(int i=0;i<4;i++) Kill("Enemy","Victim"+i);
var deathAtFour=Kill("Someone","Enemy");
Check(deathAtFour.Alerts.Count(x=>x.Kind=="possible_air_spawn")==1 && deathAtFour.Alerts[0].ObservedStreak==4,"Death after4 did not trigger one possible-air alert.");
Check(engine.Players.Single(x=>x.Name=="Enemy") is { Streak:0,Deaths:2,StartedAfterKnownDeath:true },"Own player's death failed to reset streak.");
var repeated=engine.Apply(Frame(Event(id-1,"Someone","Enemy")),"Me",now,options);
Check(!repeated.Changed && repeated.Alerts.Length==0,"Duplicate death replayed warning.");
engine.SetSide("Ally",TeamStreakSide.Ally,now);
for(int i=0;i<8;i++) Check(Kill("Ally","Target"+i).Alerts.All(x=>x.Kind!="possible_nuke"),"Eight kills triggered >8 rule early.");
Check(Kill("Ally","Target8").Alerts.Single(x=>x.Kind=="possible_nuke").Side==TeamStreakSide.Ally,"Ally ninth kill missing possible-nuke alert.");
Check(Kill("Ally","Target9").Alerts.All(x=>x.Kind!="possible_nuke"),"Nuke warning repeated in same observed life.");
Kill("Other","Ally");
for(int i=0;i<8;i++) Kill("Ally","Again"+i);
Check(Kill("Ally","Again8").Alerts.Any(x=>x.Kind=="possible_nuke"),"Nuke warning did not rearm after observed death.");
for(int i=0;i<9;i++)
{
    var unknown=Kill("Unknown","UnknownVictim"+i);
    if(i==8) Check(unknown.Alerts.Single(x=>x.Kind=="possible_nuke").Text.Contains("阵营未知"),"Unknown team was silently classified as hostile.");
}
Check(Kill("Other","Unknown").Alerts.All(x=>x.Kind!="possible_air_spawn"),"Unknown death generated enemy air warning.");
var crashEngine=new TeamStreakEngine(); crashEngine.Apply(Frame(),"Me",now,options); crashEngine.SetSide("Crash",TeamStreakSide.Enemy,now);
for(int i=1;i<=4;i++) crashEngine.Apply(Frame(Event(i,"Crash","V"+i)),"Me",now,options);
var crash=crashEngine.Apply(Frame(new WarThunderHudEvent("damage",5,5,"Crash (Plane) 已坠毁。")),"Me",now,options);
Check(crash.Alerts.Any(x=>x.Kind=="possible_air_spawn"),"Observed crash did not end qualifying enemy streak.");
var inferEngine=new TeamStreakEngine(); inferEngine.Apply(Frame(),"Me",now,options);
inferEngine.Apply(Frame(Event(1,"Me","Unknown")),"Me",now,options);
Check(inferEngine.Players.Single(x=>x.Name=="Unknown").Side==TeamStreakSide.Unknown,"Default inferred enemy from combat without opt-in.");
inferEngine.Apply(Frame(Event(2,"Me","Enemy")),"Me",now,options with { InferEnemyFromOwnCombat=true });
Check(inferEngine.Players.Single(x=>x.Name=="Enemy").SideEvidence=="inferred_own_combat","Opt-in inference not labeled.");
inferEngine.SetSide("Enemy",TeamStreakSide.Ally,now);
inferEngine.Apply(Frame(Event(3,"Enemy","Me")),"Me",now,options with { InferEnemyFromOwnCombat=true });
Check(inferEngine.Players.Single(x=>x.Name=="Enemy").Side==TeamStreakSide.Ally,"Inference overwrote explicit correction.");
inferEngine.SetSide("Enemy",TeamStreakSide.Unknown,now);
inferEngine.Apply(Frame(Event(4,"Enemy","Me")),"Me",now,options with { InferEnemyFromOwnCombat=true });
Check(inferEngine.Players.Single(x=>x.Name=="Enemy").Side==TeamStreakSide.Unknown,"Inference overwrote manual Unknown correction.");
inferEngine.Apply(Frame(Event(5,"Me","Inferred")),"Me",now,options with { InferEnemyFromOwnCombat=true });
inferEngine.ClearInferredSides(); Check(inferEngine.Players.Single(x=>x.Name=="Inferred").Side==TeamStreakSide.Unknown,"Disabling inference did not clear inferred-only relations.");
var changed=engine.Apply(Frame(Event(999,"Enemy","Victim")) with { MapKey="map-two" },"Me",now,options);
Check(changed.Reset && engine.Players.Length==0 && changed.Alerts.Length==0,"Map change retained team labels/counters or replayed history.");
var invalid=engine.Apply(Frame(Event(1000,"Enemy","Victim")) with { Endpoints=[] },"Me",now,options);
Check(!invalid.Changed,"Unavailable HUD was treated as fresh events.");
var disabled=engine.Apply(Frame(Event(1000,"Enemy","Victim")),"Me",now,options with { Enabled=false });
Check(!disabled.Changed,"Disabled engine recorded a kill.");
string path=Path.Combine(Path.GetTempPath(),"HoverHub-team-streaks-"+Guid.NewGuid().ToString("N")+".jsonl");
try
{
    var journal=new TeamStreakJournal(path); Check(journal.Append(deathAtFour.Observations),"Journal failed to append.");
    long total=journal.Total; Check(total==2 && new TeamStreakJournal(path).Total==total,"Journal did not preserve kill/death records.");
    File.AppendAllText(path,"{incomplete"); Check(journal.Append(deathAtFour.Observations),"Journal failed after partial final line.");
    Check(new TeamStreakJournal(path).Total==4,"Truncated record hid subsequent records.");
}
finally { File.Delete(path); }
Console.WriteLine("PASS exact combat parsing, 4-after-death and9 boundaries, victim reset, duplicate suppression, standalone crash, unknown team safety, explicit/inferred relations, map/reconnect baselines and persistent journal recovery.");
