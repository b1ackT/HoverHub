using HoverHub.Core;
internal static class CombatAudioChecks
{
    internal static void Run()
    {
        void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        CombatFeedback Cue(int rapid,int streak=0,bool known=false)=>new("target",null,null,"击毁",true){RapidKills=rapid,ObservedStreak=streak,StreakStartKnown=known};
        foreach(var (n,g) in new[]{(1,"normal"),(2,"double"),(3,"triple"),(4,"fury"),(5,"multi"),(8,"multi")})Check(CombatVoiceSelector.Grade(Cue(n))==g,"Kill grade routed to wrong voice");
        Check(CombatVoiceSelector.Grade(Cue(1,5,true))=="streak5"&&CombatVoiceSelector.Grade(Cue(1,10,true))=="streak10"&&CombatVoiceSelector.Grade(Cue(1,11,true))=="normal"&&CombatVoiceSelector.Grade(Cue(1,5,false))=="normal","Unconfirmed/exceeded streak claimed exact milestone");
        var bank=new CopilotVoiceBank();var now=DateTimeOffset.UtcNow;foreach(string grade in CombatVoiceSelector.Grades)Check(bank.Create(CombatVoiceSelector.Phrase(grade),"en-US",now)!=null,"Missing enabled grade phrase");
        Check(CopilotVoiceBank.Phrases.Single(p=>p.Id=="combat.double").English.Contains("That's two!")&&CopilotVoiceBank.Phrases.Single(p=>p.Id=="combat.triple").English.Contains("Three in a row!"),"Requested tactical quips missing");
        Check(CombatAudioOptions.Validate(new()).Length==0&&CombatAudioOptions.Validate(new(){EffectVolume=double.NaN}).Length>0&&CombatAudioOptions.Validate(new(){VoiceFiles=new(){{"double","relative.wav"}}}).Length>0,"Invalid combat audio settings accepted");
        var queue=new CopilotQueue();queue.Submit(new("stale","kill","old",40,now.AddSeconds(20)){StartBy=now.AddMilliseconds(-1)});Check(queue.Count==0,"Already stale kill accepted");queue.Submit(new("wait","kill","wait",40,now.AddSeconds(20)){StartBy=now.AddSeconds(2)});Check(queue.Take(now.AddSeconds(3),true,false,"natural")==null,"Outdated queued kill was spoken late");
        queue.Submit(new("play","kill","long custom voice",40,now.AddSeconds(20)){StartBy=now.AddSeconds(2)});var playing=queue.Take(now,true,false,"natural");queue.Prune(now.AddSeconds(3),true);Check(playing?.Id=="play"&&!queue.IsCancelled("play"),"Start deadline cancelled an already playing custom clip");
        Console.WriteLine("PASS combat audio: confirmed rapid/streak grades, live quips, settings validation, bounded start deadline and uninterrupted started custom clip.");
    }
}
