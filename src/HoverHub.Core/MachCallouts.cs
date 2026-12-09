namespace HoverHub.Core;

public static class MachCallouts
{
    public const int MinimumStep=10;
    public const int MaximumStep=100; // Mach 1.0–10.0; outside the supported range is invalid telemetry.
    public static string PhraseId(int step)
    {
        if(step is<MinimumStep or>MaximumStep)throw new ArgumentOutOfRangeException(nameof(step));
        return "flight.mach"+(step/10)+(step%10==0?"":"_"+(step%10));
    }
    public static IEnumerable<VoicePhrase> Phrases()
    {
        string[] en=["zero","one","two","three","four","five","six","seven","eight","nine","ten"];
        string[] zh=["零","一","二","三","四","五","六","七","八","九","十"];
        for(int step=MinimumStep;step<=MaximumStep;step++)
        {
            int whole=step/10,fraction=step%10;
            yield return new(PhraseId(step),"state",30,60,true,["Mach "+en[whole]+(fraction==0?"":" point "+en[fraction])+"."],["马赫数"+zh[whole]+(fraction==0?"":"点"+zh[fraction])+"。"]);
        }
    }
}
