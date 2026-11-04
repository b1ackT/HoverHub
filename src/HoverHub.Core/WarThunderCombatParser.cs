using System.Security.Cryptography;
using System.Text;

namespace HoverHub.Core;

public sealed record WarThunderCombatEvent(string Actor,string ActorVehicle,string Victim,string VictimVehicle,
    string Kind,long EventId,long? InterfaceTime,string Fingerprint);
public sealed record WarThunderStandaloneDeath(string Player,string Vehicle,long EventId,long? InterfaceTime,string Fingerprint);

// Neither map colors nor HUD enemy style flags are player-to-team identity evidence.
public static class WarThunderCombatParser
{
    public static WarThunderCombatEvent? Parse(WarThunderHudEvent item)
    {
        if(item.Channel!="damage" || item.Id<0) return null;
        string text=WarThunderClient.NormalizeHudText(item.Message).Trim();
        foreach(var (separator,kind) in new[] { (" 击毁了 ","击毁"),(" 击落了 ","击落") })
        {
            int split=text.IndexOf(separator,StringComparison.Ordinal);
            if(split<0) continue;
            if(!Combatant(text[..split],out string actor,out string actorVehicle)
                || !Combatant(text[(split+separator.Length)..],out string victim,out string victimVehicle) || actor==victim) return null;
            return new(actor,actorVehicle,victim,victimVehicle,kind,item.Id,item.ServerTime,Fingerprint(item,text));
        }
        return null;
    }
    public static WarThunderStandaloneDeath? ParseStandaloneDeath(WarThunderHudEvent item)
    {
        if(item.Channel!="damage" || item.Id<0) return null;
        string text=WarThunderClient.NormalizeHudText(item.Message).Trim();
        foreach(string suffix in new[] { " 已坠毁。"," 已坠毁" })
            if(text.EndsWith(suffix,StringComparison.Ordinal) && Combatant(text[..^suffix.Length],out string player,out string vehicle))
                return new(player,vehicle,item.Id,item.ServerTime,Fingerprint(item,text));
        return null;
    }
    private static bool Combatant(string text,out string name,out string vehicle)
    {
        text=text.Trim(); name=vehicle="";
        if(!text.EndsWith(')')) return false;
        int split=-1,depth=0;
        for(int i=text.Length-1;i>=0;i--)
        {
            if(text[i]==')') depth++;
            else if(text[i]=='(' && --depth==0) { if(i>0 && text[i-1]==' ') split=i; break; }
        }
        if(split<=1) return false;
        name=text[..(split-1)].Trim(); vehicle=text[(split+1)..^1].Trim();
        return name.Length is >0 and <=160 && vehicle.Length is >0 and <=160;
    }
    private static string Fingerprint(WarThunderHudEvent item,string text)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(item.Channel+":"+item.Id+":"+item.ServerTime+":"+text)));
}
