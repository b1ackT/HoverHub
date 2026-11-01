using HoverHub.Core;
using System.Net;
using System.Text.Json;

void Check(bool value,string message) { if(!value) throw new Exception(message); }
var now=DateTimeOffset.UtcNow;
WarThunderSnapshot Snapshot(params WarThunderHudEvent[] events)=>new(now,new(true,"fixture","air",1000,null,null,null,100),null,[],"test-map",true,false,"running",0,0,[new("hudmsg","available",[])],events);
WarThunderHudEvent Kill(int id)=>new("damage",id,id,"=TEST= Pilot (苏-30SM2) 击\u200b落\u200b了 Enemy (F-16)");
var engine=new CopilotEvents { ResetRule="death" };
Check(engine.Apply(Snapshot(Kill(1)),"=TEST= Pilot",now)==null && engine.Count==0,"Startup replayed existing kills.");
var cue=engine.Apply(Snapshot(Kill(2)),"=TEST= Pilot",now);
Check(cue!=null && engine.Count==1 && !engine.StreakKnown,"First event invented a confirmed streak.");
Check(engine.Apply(Snapshot(Kill(2)),"=TEST= Pilot",now)==null && engine.Count==1,"Repeated event counted twice.");
engine.Apply(Snapshot(new WarThunderHudEvent("damage",3,3,"Attacker (Tank) 击毁了 =TEST= Pilot (Tank)")),"=TEST= Pilot",now);
Check(engine.StreakKnown && engine.Streak==0,"Exact own death did not reset configured streak.");
engine.Apply(Snapshot(Kill(4)),"=TEST= Pilot",now);
Check(engine.Streak==1 && engine.Count==2,"Kill following death used wrong counters.");
engine.Apply(Snapshot(new WarThunderHudEvent("damage",5,5,"Impostor =TEST= Pilot (Plane) 击落了 Other (Plane)")),"=TEST= Pilot",now);
Check(engine.Count==2,"Substring actor was accepted.");
var context=engine.Context(now,"最近发生了什么");
string minimal=JsonSerializer.Serialize(context);
Check(!minimal.Contains("Enemy") && !minimal.Contains("Pilot") && !minimal.Contains("Attacker") && context.RecentKills==2,"Cloud context leaked raw identities or wrong recent facts.");
engine.Apply(Snapshot(Kill(6)) with { MapKey="next-map" },"=TEST= Pilot",now);
Check(engine.Count==0 && !engine.StreakKnown,"Map switch retained old session statistics.");
var queue=new CopilotQueue();
for(int i=0;i<10;i++) queue.Submit(new("kill:"+i,"kill","击毁"+i,100,now.AddSeconds(8)));
Check(queue.Count==1 && queue.Dropped==9,"Burst created FIFO of old voices.");
Check(queue.Take(now,false,false,"natural")?.Id=="kill:9","Latest aggregate did not win.");
queue.Submit(new("chat","chat","闲聊",20,now.AddSeconds(3)));
queue.Submit(new("answer","answer","回答",80,now.AddSeconds(8)));
Check(queue.Take(now,false,false,"natural")?.Id=="answer" && queue.Take(now,false,false,"natural")==null,"Passive speech interrupted busy game.");
Check(queue.Take(now.AddSeconds(4),true,false,"natural")==null && queue.Count==0,"Expired praise was spoken late.");
queue.Submit(new("mic","answer","回答",80,now.AddSeconds(8))); Check(queue.Take(now,true,true,"natural")==null,"Microphone did not preempt speech."); queue.Clear();
var options=new CopilotProviderOptions(DailyTokenLimit:5000,RequestsPerMinute:1);
Check(options.Valid && !(options with { BaseUrl="http://api.deepseek.com" }).Valid && !(options with { Temperature=double.NaN }).Valid,"Provider config allowed unsafe/invalid values.");
var budget=new CopilotBudget(); Check(budget.Reserve(now,4000,options) && !budget.Reserve(now,1,options),"RPM was not enforced.");
Check(!budget.Reserve(now.AddMinutes(2),2000,options),"Daily budget was not enforced.");
var restored=new CopilotBudget(); restored.Restore(budget.Day,budget.ReservedTokens); Check(!restored.Reserve(now,2000,options),"Restart reset token budget.");
Check(restored.Reserve(now.AddDays(1),2000,options),"Next UTC budget day failed to reset.");
const string good="""{"intent":"answer","text":"稳住节奏。","mood":"calm","needs_speech":true,"fact_ids":["recent_kills"],"priority":999}""";
Check(DeepSeekCopilotProvider.ParseReply(good,context)!=null,"Valid structured reply rejected.");
foreach(string bad in new[] { good.Replace("稳住节奏。","左前方500米有敌人！"),good.Replace("recent_kills","hidden_enemy"),good.Replace("true","\"true\""),"{}","[]" })
    Check(DeepSeekCopilotProvider.ParseReply(bad,context)==null,"Unverified model output accepted.");
string? capturedBody=null;
using(var provider=new DeepSeekCopilotProvider(options,()=>"test-only-key",new Fake(async (request,ct)=>
{
    Check(request.RequestUri==new Uri("https://api.deepseek.com/chat/completions"),"Wrong provider endpoint.");
    Check(request.Headers.Authorization?.Parameter=="test-only-key","Key missing from Authorization header.");
    capturedBody=await request.Content!.ReadAsStringAsync(ct);
    return new(HttpStatusCode.OK) { Content=new StringContent(JsonSerializer.Serialize(new { choices=new[] { new { message=new { content=good } } } })) };
})))
{
    var result=await provider.CompleteAsync(context,CancellationToken.None);
    Check(result.State=="ok" && result.Reply!=null && DeepSeekCopilotProvider.Render(result.Reply,context).Contains("2次"),"Provider or deterministic fact rendering failed.");
    Check(!capturedBody!.Contains("test-only-key") && !capturedBody.Contains("Pilot"),"Prompt contained key or username.");
}
foreach(var status in new[] { HttpStatusCode.Unauthorized,HttpStatusCode.TooManyRequests,HttpStatusCode.PaymentRequired })
{
    using var provider=new DeepSeekCopilotProvider(options,()=>"secret",new Fake((r,c)=>Task.FromResult(new HttpResponseMessage(status) { Content=new StringContent("secret-error-body") })));
    var result=await provider.CompleteAsync(context,CancellationToken.None); Check(result.Reply==null && !result.State.Contains("secret"),"Failure leaked response/key or did not degrade.");
}
using(var provider=new DeepSeekCopilotProvider(options with { TimeoutSeconds=2 },()=>"key",new Fake(async (r,c)=> { await Task.Delay(5000,c); return new(HttpStatusCode.OK); })))
    Check((await provider.CompleteAsync(context,CancellationToken.None)).State=="timeout","Request did not time out.");
using(var provider=new DeepSeekCopilotProvider(options,()=>"key",new Fake(async (r,c)=> { await Task.Delay(5000,c); return new(HttpStatusCode.OK); })))
{
    using var cancel=new CancellationTokenSource(30); bool cancelled=false;
    try { await provider.CompleteAsync(context,cancel.Token); } catch(OperationCanceledException) { cancelled=true; }
    Check(cancelled,"User cancellation did not stop cloud work.");
}
Console.WriteLine("PASS event baseline/dedup/exact identity/death/map boundary, no-identity context, bounded voice scheduling, budget/RPM, strict fact rendering, HTTP errors/timeout/cancellation and header-only keys.");

sealed class Fake(Func<HttpRequestMessage,CancellationToken,Task<HttpResponseMessage>> handler):HttpMessageHandler
{ protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)=>handler(request,ct); }
