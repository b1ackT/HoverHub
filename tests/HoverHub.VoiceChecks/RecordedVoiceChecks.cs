using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HoverHub.Core;
internal static class RecordedVoiceChecks
{
    internal static void Run(string[] args)
    {
        void Check(bool c,string m){if(!c)throw new Exception(m);}
        string folder=Path.Combine(Path.GetTempPath(),"HoverHub-RecordedChecks-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
        // Real PCM format, but never played by this core test.
        using(var writer=new BinaryWriter(File.Create(Path.Combine(folder,"test.wav")) ))
        {writer.Write("RIFF"u8);writer.Write(36+48000);writer.Write("WAVEfmt "u8);writer.Write(16);writer.Write((short)1);writer.Write((short)1);writer.Write(24000);writer.Write(48000);writer.Write((short)2);writer.Write((short)16);writer.Write("data"u8);writer.Write(48000);writer.Write(new byte[48000]);}
        string text=CopilotVoiceBank.Phrases.Single(p=>p.Id=="session.ready").English[0];string hash=Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
        void Write(string file,string sha)=>File.WriteAllText(Path.Combine(folder,"manifest.json"),JsonSerializer.Serialize(new{schemaVersion=1,voiceId="test",name="Test pack",entries=new[]{new{phraseId="session.ready",locale="en-US",text,file,textSha256=sha,duration=1}}}));
        Write("test.wav",hash);var pack=RecordedVoicePack.Load(folder);var cue=new CopilotCue("1","test",text,30,DateTimeOffset.UtcNow.AddSeconds(10)){PhraseId="session.ready",Locale="en-US"};
        Check(pack.Count==1&&pack.Resolve(cue)!=null,"Recorded cue not resolved");Check(pack.Resolve(cue with{Text=text+" 123"})==null,"Changed facts played mismatching recording");Check(pack.Resolve(cue with{Locale="zh-CN"})==null,"Wrong-language recording selected");
        Write("../test.wav",hash);Check(RecordedVoicePack.Load(folder).Count==0,"Recording path traversal allowed");Write("test.wav","bad");Check(RecordedVoicePack.Load(folder).Count==0,"Text hash not checked");
        int check=Array.IndexOf(args,"--check-pack");
        if(check>=0&&check+1<args.Length)
        {
            var real=RecordedVoicePack.Load(args[check+1]);Check(real.Error.Length==0,"Voice pack error: "+real.Error);int clips=0;
            foreach(var p in CopilotVoiceBank.Phrases.Where(p=>p.Available))foreach(string variant in p.English)
            {
                string? file=real.Resolve(cue with{PhraseId=p.Id,Text=variant});Check(file!=null,"Missing recording: "+p.Id);var samples=File.ReadAllBytes(file!);Check(samples.Length>4800,"Recording too short");clips++;
            }
            Check(real.Count==clips,"Voice manifest differs from active English variants");Console.WriteLine($"PASS actual fixed voice pack: {real.Count} exact-text English clips, WAV headers and complete variant coverage.");
        }
        Console.WriteLine("PASS recorded voice resolver: exact phrase/text/language matching, safe asset paths, malformed manifest and hash rejection. No audio playback.");
    }
}
