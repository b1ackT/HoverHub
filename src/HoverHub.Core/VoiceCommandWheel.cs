namespace HoverHub.Core;
public sealed record VoiceWheelItem(VoiceCommand Command,string Label,string? AirportId=null,CombatMissionPhase? State=null,bool AutoState=false);
/// <summary>Pure selection geometry; center/outside cancellation, no input injection or speech.</summary>
public sealed class VoiceCommandWheel
{
    public static readonly VoiceWheelItem[] Items=[
        new(VoiceCommand.Status,"综合状态"),new(VoiceCommand.Fuel,"燃油检查"),new(VoiceCommand.Warning,"异常检查"),new(VoiceCommand.RTB,"返航"),new(VoiceCommand.Landing,"降落辅助"),new(VoiceCommand.Winchester,"弹药耗尽返航"),new(VoiceCommand.Silence,"无线电静默"),new(VoiceCommand.KillerStats,"查询击杀者战绩"),
        new(VoiceCommand.Airspeed,"空速"),new(VoiceCommand.Altitude,"高度"),new(VoiceCommand.Heading,"航向"),new(VoiceCommand.Position,"位置报告"),new(VoiceCommand.Engine,"发动机"),new(VoiceCommand.Airfield,"机场信息"),new(VoiceCommand.Nearby,"附近地标"),new(VoiceCommand.CancelNavigation,"取消导航"),
        new(VoiceCommand.FlightTime,"飞行时间"),new(VoiceCommand.Kills,"确认战果"),new(VoiceCommand.Sortie,"出击报告"),new(VoiceCommand.Debrief,"飞行复盘"),new(VoiceCommand.Repeat,"重复播报"),new(VoiceCommand.LandingChecklist,"降落检查单"),new(VoiceCommand.PreflightChecklist,"起飞检查单"),new(VoiceCommand.ApproachBriefing,"进近简报"),new(VoiceCommand.Resume,"恢复通信"),new(VoiceCommand.ToggleAutoStats,"自动查询开关")];
    public const double DeadZone=72,OuterRadius=208,SubmenuInner=232,SubmenuOuter=330;
    public static readonly VoiceWheelItem[] GroundItems=[new(VoiceCommand.Status,"陆战状态"),new(VoiceCommand.GroundCrew,"乘员数量"),new(VoiceCommand.GroundReady,"待发弹药"),new(VoiceCommand.GroundRepair,"维修情况"),new(VoiceCommand.Warning,"异常检查"),new(VoiceCommand.KillerStats,"查询击杀者战绩"),new(VoiceCommand.Kills,"确认战果"),new(VoiceCommand.Silence,"无线电静默"),new(VoiceCommand.Resume,"恢复通信"),new(VoiceCommand.Repeat,"重复播报"),new(VoiceCommand.ToggleAutoStats,"自动查询开关"),new(VoiceCommand.Nearby,"附近地标")];
    public bool Ground {get;private set;}
    public void SetGround(bool value){if(Ground==value)return;Ground=value;Reset();}
    private VoiceWheelItem[] Commands=>Ground?GroundItems:Items;
    private VoiceWheelItem[] States=>Ground?[states[0],states[1],states[3],states[^1]]:states;
    private FriendlyAirport[] airports=[];
    private static readonly VoiceWheelItem[] states=[new(VoiceCommand.Unknown,"自动状态",AutoState:true),new(VoiceCommand.Unknown,"ENTRY",State:CombatMissionPhase.ENTRY),new(VoiceCommand.Unknown,"CLIMBING",State:CombatMissionPhase.CLIMBING),new(VoiceCommand.Unknown,"ENGAGING",State:CombatMissionPhase.ENGAGING),new(VoiceCommand.Unknown,"RTB",State:CombatMissionPhase.RTB),new(VoiceCommand.Unknown,"APPROACHING",State:CombatMissionPhase.APPROACHING),new(VoiceCommand.Unknown,"DEAD",State:CombatMissionPhase.DEAD)];
    public bool AutoLookup {get;set;}
    public int Page {get;private set;}
    public int PageCount=>(Commands.Length+7)/8+1;
    public bool StatePage=>Page==PageCount-1;
    public int? Selected {get;private set;}
    public int? SubmenuParent {get;private set;}
    public int? ChildSelected {get;private set;}
    private bool overParent;
    public VoiceWheelItem[] PageItems=>StatePage?States:Commands.Skip(Page*8).Take(8).Select(i=>i.Command==VoiceCommand.ToggleAutoStats?i with{Label="自动查询："+(AutoLookup?"开":"关")}:i).ToArray();
    public VoiceWheelItem[] SubmenuItems=>SubmenuParent is int i?airports.Select(a=>new VoiceWheelItem(PageItems[i].Command,a.Name,a.Id,PageItems[i].State)).ToArray():[];
    public VoiceWheelItem? Selection=>ChildSelected is int child&&child<SubmenuItems.Length?SubmenuItems[child]:overParent&&Selected is int i&&i<PageItems.Length?PageItems[i]:null;
    public void SetAirports(IEnumerable<FriendlyAirport> choices){airports=choices.Take(8).ToArray();ClearSelection();}
    public void Reset(){Page=0;ClearSelection();}
    private void ClearSelection(){Selected=SubmenuParent=ChildSelected=null;overParent=false;}
    public double ChildStep=>Math.Min(32,160d/Math.Max(1,SubmenuItems.Length));
    public double ChildAngle(int index)=>(SubmenuParent??0)*45+(index-(SubmenuItems.Length-1)/2d)*ChildStep;
    public void Move(double x,double y)
    {
        double radius=double.Hypot(x,y);if(!double.IsFinite(radius)||radius<DeadZone||radius>SubmenuOuter){ClearSelection();return;}
        double angle=(Math.Atan2(x,-y)*180/Math.PI+360)%360;
        if(radius<=OuterRadius)
        {
            int index=(int)(((angle+22.5)%360)/45);if(index>=PageItems.Length){ClearSelection();return;}
            Selected=index;ChildSelected=null;overParent=true;
            var item=PageItems[index];bool children=item.Command is VoiceCommand.RTB or VoiceCommand.Winchester or VoiceCommand.Landing||item.State is CombatMissionPhase.RTB or CombatMissionPhase.APPROACHING;
            SubmenuParent=children&&airports.Length>0?index:null;return;
        }
        overParent=false;ChildSelected=null;
        if(SubmenuParent is not int parent)return;
        if(Math.Abs(AircraftLandingGuidance.Wrap(angle-parent*45))>SubmenuItems.Length*ChildStep/2+4){ClearSelection();return;}
        if(radius<SubmenuInner)return;
        for(int i=0;i<SubmenuItems.Length;i++)if(Math.Abs(AircraftLandingGuidance.Wrap(angle-ChildAngle(i)))<=ChildStep/2){ChildSelected=i;break;}
    }
    public void NextPage(int delta){if(delta==0)return;Page=Math.Clamp(Page+(delta<0?1:-1),0,PageCount-1);ClearSelection();}
    public VoiceWheelItem? Release(bool altHeld,bool cancelled){var item=altHeld&&!cancelled?Selection:null;ClearSelection();return item;}
}
