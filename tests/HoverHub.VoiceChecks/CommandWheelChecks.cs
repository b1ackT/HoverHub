using HoverHub.Core;
internal static class CommandWheelChecks
{
    internal static void Run()
    {
        void Check(bool c,string m){if(!c)throw new Exception(m);}
        var wheel=new VoiceCommandWheel();Check(wheel.Selection==null&&wheel.Release(true,false)==null,"Wheel preselected default command");
        Check(VoiceCommandWheel.Items.Select(x=>x.Command).Distinct().Count()==VoiceCommandWheel.Items.Length,"Duplicate command");Check(LocalVoiceCommandRouter.Aliases.Keys.Order().SequenceEqual(VoiceCommandWheel.Items.Concat(VoiceCommandWheel.GroundItems).Select(x=>x.Command).Distinct().Order()),"Wheels omitted local command");
        wheel.Move(0,-140);Check(wheel.Selection?.Command==VoiceCommand.Status,"Top sector mapping wrong");Check(wheel.Release(true,false)?.Command==VoiceCommand.Status&&wheel.Release(true,false)==null,"Release must execute once");
        for(int i=0;i<8;i++){double a=i*Math.PI/4;wheel.Move(140*Math.Sin(a),-140*Math.Cos(a));Check(wheel.Selected==i,"Angular selection wrong");}
        wheel.Move(0,0);Check(wheel.Selection==null,"Center did not cancel");wheel.Move(0,-300);Check(wheel.Selection==null,"Outside did not cancel");wheel.Move(double.NaN,0);Check(wheel.Selection==null,"NaN accepted");
        wheel.Move(100,100);Check(wheel.Release(false,false)==null,"Alt release executed");wheel.Move(100,100);Check(wheel.Release(true,true)==null,"Cancelled gesture executed");
        wheel.NextPage(-120);Check(wheel.Page==1&&wheel.Selection==null,"Paging retained command selection");wheel.Move(0,-140);Check(wheel.Selection?.Command==VoiceCommand.Airspeed,"Page command wrong");wheel.NextPage(120);Check(wheel.Page==0&&wheel.Selection==null,"Reverse paging failed");wheel.NextPage(120);Check(wheel.Page==0,"First page wrapped");
        for(int i=0;i<10;i++)wheel.NextPage(-120);Check(wheel.Page==wheel.PageCount-1&&wheel.StatePage,"Last page should be states and must not wrap");Check(wheel.PageItems.Any(x=>x.State==CombatMissionPhase.APPROACHING),"Approaching absent from manual states");
        wheel.Reset();wheel.SetAirports([new("a","我方参考机场 1",0,0,null,new(0,0),0),new("b","我方参考机场 2",1,1,null,new(1,1),1)]);
        double root=3*Math.PI/4;wheel.Move(145*Math.Sin(root),-145*Math.Cos(root));Check(wheel.SubmenuParent==3&&wheel.SubmenuItems.Length==2,"RTB hover did not open airport submenu");
        double child=wheel.ChildAngle(1)*Math.PI/180;wheel.Move(220*Math.Sin(child),-220*Math.Cos(child));Check(wheel.Selection==null&&wheel.SubmenuParent==3,"Submenu travel corridor cancelled parent or selected target early");wheel.Move(280*Math.Sin(child),-280*Math.Cos(child));Check(wheel.Selection?.AirportId=="b","Outer child airport selection failed");Check(wheel.Release(true,false)?.AirportId=="b","Airport child was not released");wheel.Move(0,-140);Check(wheel.SubmenuParent==null,"Submenu persisted off RTB hover");
        Console.WriteLine("PASS command wheel: complete whitelist, sector geometry, center/outside cancellation, no default action, one-shot release, Alt/Esc cancel and paging reset.");
    }
}
