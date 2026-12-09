namespace HoverHub.Core;
public sealed record VoiceWheelItem(VoiceCommand Command,string Label);
/// <summary>Pure selection geometry; center/outside cancellation, no input injection or speech.</summary>
public sealed class VoiceCommandWheel
{
    public static readonly VoiceWheelItem[] Items=[
        new(VoiceCommand.Status,"综合状态"),new(VoiceCommand.Fuel,"燃油检查"),new(VoiceCommand.Warning,"异常检查"),new(VoiceCommand.RTB,"返航"),new(VoiceCommand.Landing,"降落辅助"),new(VoiceCommand.Winchester,"弹药耗尽返航"),new(VoiceCommand.Silence,"无线电静默"),new(VoiceCommand.Resume,"恢复通信"),
        new(VoiceCommand.Airspeed,"空速"),new(VoiceCommand.Altitude,"高度"),new(VoiceCommand.Heading,"航向"),new(VoiceCommand.Position,"位置报告"),new(VoiceCommand.Engine,"发动机"),new(VoiceCommand.Airfield,"机场信息"),new(VoiceCommand.Nearby,"附近地标"),new(VoiceCommand.CancelNavigation,"取消导航"),
        new(VoiceCommand.FlightTime,"飞行时间"),new(VoiceCommand.Kills,"确认战果"),new(VoiceCommand.Sortie,"出击报告"),new(VoiceCommand.Debrief,"飞行复盘"),new(VoiceCommand.Repeat,"重复播报"),new(VoiceCommand.LandingChecklist,"降落检查单"),new(VoiceCommand.PreflightChecklist,"起飞检查单"),new(VoiceCommand.ApproachBriefing,"进近简报")];
    public const double DeadZone=72,OuterRadius=208;
    public int Page {get;private set;}
    public int PageCount=>(Items.Length+7)/8;
    public int? Selected {get;private set;}
    public VoiceWheelItem? Selection=>Selected is int i&&Page*8+i<Items.Length?Items[Page*8+i]:null;
    public VoiceWheelItem[] PageItems=>Items.Skip(Page*8).Take(8).ToArray();
    public void Reset(){Page=0;Selected=null;}
    public void Move(double x,double y)
    {
        double radius=double.Hypot(x,y);if(!double.IsFinite(radius)||radius<DeadZone||radius>OuterRadius){Selected=null;return;}
        double angle=(Math.Atan2(x,-y)*180/Math.PI+360+22.5)%360;
        int index=(int)(angle/45);Selected=Page*8+index<Items.Length?index:null;
    }
    public void NextPage(int delta){if(delta==0)return;Page=(Page+(delta<0?1:-1)+PageCount)%PageCount;Selected=null;}
    public VoiceWheelItem? Release(bool altHeld,bool cancelled){var item=altHeld&&!cancelled?Selection:null;Selected=null;return item;}
}
