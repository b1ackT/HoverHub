using System.Text.Json;
using HoverHub.Core;

internal static class AircraftPerformanceChecks
{
    internal static void Run()
    {
        void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        var all=AircraftPerformanceCatalog.BuiltIn;
        Check(all.Length==6&&AircraftPerformanceCatalog.Validate(new(){Aircraft=all}).Length==0,"Invalid built-in aircraft data");
        var imported=AircraftPerformanceCatalog.Parse(AircraftPerformanceCatalog.Export(all));
        Check(imported.Length==6&&imported[0].MaxSpeedKmh==2718&&imported[0].AtAltitudeM==10668,"Reference round-trip lost units/altitude");
        var user=new Dictionary<string,AircraftAlertProfile>();
        var profile=AircraftPerformanceCatalog.Resolve("F-15E",user,[]);
        Check(profile.MaxIas==1579&&profile.MaxMach==2.5,"Alert line used stat-card maximum instead of IAS/Mach margins");
        Check(AircraftPerformanceCatalog.Resolve("f_15ex",user,[]).MaxIas==1579,"8111 ID not resolved");
        Check(AircraftPerformanceCatalog.Resolve("f_15c",user,[]).MaxIas==null,"Limits leaked to another F-15 variant");
        var custom=new AircraftAlertProfile{MaxIas=null,MaxMach=1.8};user["F-15E"]=custom;
        Check(ReferenceEquals(AircraftPerformanceCatalog.Resolve("F-15E",user,imported),custom),"Custom override/disabled lane overwritten");
        var replacement=all[1] with{IasLimitKmh=1500,Aliases=["my-exact-8111-id"]};
        var replacementData=AircraftPerformanceCatalog.Parse(AircraftPerformanceCatalog.Export([replacement]));
        Check(AircraftPerformanceCatalog.Resolve("my-exact-8111-id",new Dictionary<string,AircraftAlertProfile>(),replacementData).MaxIas==1450,"Imported alias not active");
        Check(AircraftPerformanceCatalog.Find("f_15e",replacementData)?.IasLimitKmh==1500,"Built-in took precedence over imported data");
        Check(AircraftPerformanceCatalog.Find("f_15ex",replacementData)?.IasLimitKmh==1629,"Imported data replaced unrelated built-in");
        Check(AircraftPerformanceCatalog.Validate(new(){Aircraft=[replacement with{MaxSpeedKmh=null}]}).Length>0,"Missing speed/altitude pair accepted");
        Check(AircraftPerformanceCatalog.Validate(new(){Aircraft=[replacement with{MachLimit=.2,MachWarningMargin=.5}]}).Length>0,"Invalid reminder margin accepted");
        Check(AircraftPerformanceCatalog.Validate(new(){Aircraft=[replacement with{MaxSpeedKmh=double.NaN}]}).Length>0,"Nonfinite value accepted");
        void Reject(string json)
        {
            try{AircraftPerformanceCatalog.Parse(json);}catch(Exception e)when(e is InvalidDataException or JsonException){return;}
            throw new Exception("Bad import accepted");
        }
        Reject(AircraftPerformanceCatalog.Export([all[0],all[0]]));
        Reject(AircraftPerformanceCatalog.Export([replacement with{Id="different-id",Aliases=["F-15EX"]}]));
        Reject(JsonSerializer.Serialize(new AircraftPerformanceFile{SpeedUnit="knots",Aircraft=all},AircraftPerformanceCatalog.Json));
        Reject(JsonSerializer.Serialize(new AircraftPerformanceFile{SchemaVersion=2,Aircraft=all},AircraftPerformanceCatalog.Json));
        Reject("{\"aircraft\":[null]}");Reject("{\"aircraft\":null}");Reject("{\"aircraft\":[],\"unexpected\":true}");
        Reject(new string(' ',AircraftPerformanceCatalog.MaxFileBytes+1));
        var board=BlackboardRegistry.Flight();var epoch=DateTimeOffset.UtcNow;var monitor=new AircraftAlertMonitor();
        BoardSnapshot Snapshot(double t,double ias)=>board.Snapshot(epoch.AddSeconds(t),("telemetry.valid",true,"test",BoardValidity.Valid),("aircraft.type","f_15e","test",BoardValidity.Valid),("flight.ias",ias,"test",BoardValidity.Valid),("flight.mach",1d,"test",BoardValidity.Valid));
        profile=AircraftPerformanceCatalog.Resolve("f_15e",new Dictionary<string,AircraftAlertProfile>(),[]);
        monitor.Update(Snapshot(0,1580),profile,0);
        Check(monitor.Update(Snapshot(1.1,1580),profile,1.1).Events.Any(e=>e.Id=="overspeed"),"Built-in profile not feeding existing alert monitor");
        Console.WriteLine("PASS aircraft imports: six presets, unit/schema/range/collision validation, exact aliases, user precedence, IAS/Mach warning margins and alert integration.");
    }
}
