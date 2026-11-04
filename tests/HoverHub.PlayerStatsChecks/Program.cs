using System.Net;
using System.Text;
using HoverHub.Core;

void Check(bool condition,string message) { if(!condition) throw new Exception(message); }
const string payload="""{"stats":{"nick":"Exact_Name","last_stat":"2024-10-01 02:21:14","r":{"winrate":52.34,"kd":2.1,"kpd":68.36,"mission":1234},"a":{"winrate":null,"kd":null,"mission":0},"s":{"winrate":101,"kd":-1,"mission":-1}}}""";
Check(WarThunderPlayerIdentity.LookupName("-TAG- Exact_Name")=="Exact_Name" && WarThunderPlayerIdentity.LookupName("=TAG= Exact_Name")=="Exact_Name" && WarThunderPlayerIdentity.LookupName("[TAG] Exact_Name")=="Exact_Name","Squadron prefix normalization failed.");
Check(WarThunderPlayerIdentity.LookupName("ØExact_Name@psn")=="ØExact_Name@psn","Unicode/platform suffix was altered.");
Check(!WarThunderPlayerIdentity.Valid("../../wrong") && !WarThunderPlayerIdentity.Valid(".."),"Unsafe path nickname accepted.");
var parsed=ThunderSkillClient.Parse(Encoding.UTF8.GetBytes(payload),"Exact_Name","r");
Check(parsed.State=="ok" && parsed.Stats is { WinRate:52.34,KillDeath:2.1,Efficiency:68.36,Battles:1234,UpdatedAt:"2024-10-01 02:21:14" },"Realistic JSON values or source timestamp parsed incorrectly.");
Check(ThunderSkillClient.Parse(Encoding.UTF8.GetBytes(payload),"exact_name","r").State=="identity_mismatch","Wrong-case/different identity accepted.");
Check(ThunderSkillClient.Parse(Encoding.UTF8.GetBytes(payload),"Exact_Name","s").Stats==null,"Invalid negative/out-of-range values became real stats.");
Check(ThunderSkillClient.Parse(Encoding.UTF8.GetBytes(payload),"Exact_Name","a").Stats is { WinRate:null,KillDeath:null,Battles:0 },"Missing stats became invented zero values.");
int calls=0;
using(var client=new ThunderSkillClient(handler:new Fake((request,ct)=>
{
    calls++; Check(request.Method==HttpMethod.Get && request.RequestUri!.ToString()=="https://thunderskill.com/en/stat/Exact_Name/export/json","Lookup used wrong method or unverified route.");
    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content=new StringContent(payload) });
})))
{
    Check((await client.LookupAsync("=TAG= Exact_Name")).Stats?.Nickname=="Exact_Name","Public export lookup failed.");
    await client.LookupAsync("Exact_Name"); Check(calls==1,"Same exact nickname/mode was not cached.");
}
using(var client=new ThunderSkillClient(handler:new Fake((request,ct)=>Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden) { Content=new StringContent("private user detail") }))))
    Check((await client.LookupAsync("Exact_Name")).State=="blocked_or_private","Private/blocked response did not degrade honestly.");
using(var client=new ThunderSkillClient(handler:new Fake((request,ct)=>Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content=new ByteArrayContent(new byte[256*1024+1]) }))))
    Check((await client.LookupAsync("Exact_Name")).State=="oversized","Oversized response accepted.");
using(var client=new ThunderSkillClient(handler:new Fake(async (request,ct)=> { await Task.Delay(10000,ct); return new(HttpStatusCode.OK); })))
{
    using var cancel=new CancellationTokenSource(20); bool cancelled=false;
    try { await client.LookupAsync("Exact_Name",ct:cancel.Token); } catch(OperationCanceledException) { cancelled=true; }
    Check(cancelled,"Cancellation did not stop public lookup.");
}
WarThunderSnapshot Frame(string map,params WarThunderHudEvent[] records)=>new(DateTimeOffset.UtcNow,new(true,"fixture","tank",0,0,0,0,0),null,[],map,true,false,"running",0,0,[new("hudmsg","available",[])],records);
WarThunderHudEvent Death(int id,string victim="=OWN= Pilot")=>new("damage",id,id,"-TAG- Exact_Name (Enemy Vehicle) 击\u200b毁\u200b了 "+victim+" (Own Vehicle)");
var tracker=new WarThunderKillerTracker();
Check(tracker.Apply(Frame("map",Death(1)),"=OWN= Pilot",DateTimeOffset.UtcNow)==null,"Startup replayed old own death.");
var killer=tracker.Apply(Frame("map",Death(2)),"=OWN= Pilot",DateTimeOffset.UtcNow);
Check(killer is { Name:"-TAG- Exact_Name",Vehicle:"Enemy Vehicle",OwnVehicle:"Own Vehicle" },"Exact own death attacker identification failed.");
Check(tracker.Apply(Frame("map",Death(2)),"=OWN= Pilot",DateTimeOffset.UtcNow)==null,"Repeated death was queried twice.");
Check(tracker.Apply(Frame("map",Death(3,"Other =OWN= Pilot")),"=OWN= Pilot",DateTimeOffset.UtcNow)==null,"Victim substring matched own name.");
Check(tracker.Apply(Frame("next",Death(4)),"=OWN= Pilot",DateTimeOffset.UtcNow)==null,"New map replayed historical death.");
tracker.Apply(Frame("next",new WarThunderHudEvent("damage",5,5,"=OWN= Pilot (Plane) 已坠毁。")),"=OWN= Pilot",DateTimeOffset.UtcNow);
Check(tracker.NoKillerDeath,"Own crash kept old killer association.");
Console.WriteLine("PASS exact killer death baseline/dedup/map reset/crash, squad-prefix normalization, exact public JSON identity/mode/nulls/timestamp, bounded GET/cache/403/cancellation.");

if(args.Contains("--live"))
{
    using var client=new ThunderSkillClient(); var result=await client.LookupAsync("eZKiLlerMan");
    Check(result.Stats?.Nickname=="eZKiLlerMan","Live public JSON lookup not available: "+result.State);
    Console.WriteLine("PASS live ThunderSkill public JSON exact-nick lookup; source timestamp="+result.Stats!.UpdatedAt);
}

sealed class Fake(Func<HttpRequestMessage,CancellationToken,Task<HttpResponseMessage>> handler):HttpMessageHandler
{ protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)=>handler(request,ct); }
