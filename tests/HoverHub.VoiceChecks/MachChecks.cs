using HoverHub.Core;

internal static class MachChecks
{
    internal static void Run()
    {
        void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        var registry=BlackboardRegistry.Flight();var epoch=DateTimeOffset.UtcNow;var monitor=new AircraftAlertMonitor();var profile=new AircraftAlertProfile();
        BoardSnapshot B(double t,double? mach,bool valid=true)=>registry.Snapshot(epoch.AddSeconds(t),("telemetry.valid",valid,"test",BoardValidity.Valid),("aircraft.type","test","test",BoardValidity.Valid),("flight.mach",mach,"test",BoardValidity.Valid));
        var bank=new CopilotVoiceBank();
        monitor.Update(B(0,.95),profile,0);
        for(int step=10;step<=100;step++)
        {
            double time=step*2,number=step/10d;monitor.Update(B(time,number),profile,time);
            var result=monitor.Update(B(time+.6,number),profile,time+.6);string id=MachCallouts.PhraseId(step);
            Check(result.Events.Count(e=>e.Id=="mach_callout")==1&&result.Events.Any(e=>e.Phrase==id),"Missing 0.1 Mach step: "+number);
            Check(bank.Create(id,"en-US",epoch)?.Text.StartsWith("Mach ")==true&&bank.Create(id,"zh-CN",epoch)!=null,"Missing bilingual phrase: "+id);
            Check(!monitor.Update(B(time+.8,number),profile,time+.8).Events.Any(e=>e.Id=="mach_callout"),"Stable value repeated");
        }
        monitor=new();monitor.Update(B(0,2.45),profile,0);Check(!monitor.Update(B(1,2.45),profile,1).Events.Any(e=>e.Id=="mach_callout"),"Initial high Mach retro-announced");
        monitor.Update(B(2,2.51),profile,2);Check(monitor.Update(B(2.6,2.51),profile,2.6).Events.Any(e=>e.Phrase=="flight.mach2_5"),"First later threshold missing");
        monitor=new();monitor.Update(B(0,.95),profile,0);monitor.Update(B(1,2.45),profile,1);var r=monitor.Update(B(1.6,2.45),profile,1.6);
        Check(r.Events.Count(e=>e.Id=="mach_callout")==1&&r.Events.Any(e=>e.Phrase=="flight.mach2_4"),"Fast jump queues outdated levels");
        monitor=new();monitor.Update(B(0,.95),profile,0);monitor.Update(B(1,1),profile,1);monitor.Update(B(1.6,1),profile,1.6);
        monitor.Update(B(70,.99),profile,70);monitor.Update(B(71,1.01),profile,71);Check(!monitor.Update(B(71.6,1.01),profile,71.6).Events.Any(e=>e.Id=="mach_callout"),"Threshold jitter rearmed");
        monitor.Update(B(72,.96),profile,72);monitor.Update(B(73,1.01),profile,73);Check(monitor.Update(B(73.6,1.01),profile,73.6).Events.Any(e=>e.Phrase=="flight.mach1"),"Real recross not rearmed");
        monitor.Update(B(74,.96),profile,74);monitor.Update(B(75,1.01),profile,75);monitor.Update(B(75.6,1.01),profile,75.6);
        Check(!monitor.Update(B(140,1.01),profile,140).Events.Any(e=>e.Id=="mach_callout"),"Suppressed recross replayed after cooldown while holding");
        Check(!monitor.Update(B(141,99),profile,141).Events.Any(e=>e.Id=="mach_callout"),"Invalid Mach announced");
        Check(!monitor.Update(B(142,2.5,false),profile,142).Events.Any(e=>e.Id=="mach_callout"),"Invalid telemetry announced");
        var queue=new CopilotQueue(()=>0);var cue=bank.Create("flight.mach1_4","en-US",DateTimeOffset.UtcNow)! with{Channel="aircraft:mach_callout"};queue.Submit(cue);queue.Take(DateTimeOffset.UtcNow,true,false,"natural");
        queue.Submit(bank.Create("flight.mach1_5","en-US",DateTimeOffset.UtcNow)! with{Channel="aircraft:mach_callout"});Check(!queue.IsCancelled(cue.Id)&&queue.Count==1,"Next Mach cut the current voice");
        Check(CopilotVoiceBank.Phrases.Select(p=>p.Id).Distinct().Count()==CopilotVoiceBank.Phrases.Count,"Duplicate phrase IDs");
        Console.WriteLine("PASS Mach 1.0–10.0 every 0.1: all bilingual IDs, confirmation, per-step cooldown/hysteresis, no retroactive/invalid calls, latest-only jumps and uninterrupted current speech.");
    }
}
