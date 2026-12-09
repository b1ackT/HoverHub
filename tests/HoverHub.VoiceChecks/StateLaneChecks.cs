using System.Net;
using System.Text;
using HoverHub.Core;

internal static class StateLaneChecks
{
    internal static async Task Run()
    {
        void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        string raw=File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"Fixtures","state-only-20261209.json"));
        using var client=new WarThunderClient(new LaneHandler(raw));
        var sample=await client.PollAsync();var f=WarThunderFlight.Read(sample);
        Check(!sample.Vehicle.Valid&&sample.Vehicle.Type==""&&sample.Player==null,"Unavailable model/position invented");
        Check(sample.StateValid&&f.Ias==724&&f.Tas==881&&f.Altitude==3898&&f.Load==7.53&&f.Fuel==4218,"Valid state blocked by indicators/map");
        var machine=new FlightStateMachine();
        Check(machine.Update(sample,null,true,sample.Time,0).Data=="Valid","State-only flight not active");
        Check(machine.Update(sample with{Time=sample.Time.AddSeconds(2),StateTime=sample.StateTime?.AddSeconds(2)},null,true,sample.Time.AddSeconds(2),2).Phase==FlightPhase.Climb,"State-only climb not sensed");
        Check(machine.Update(sample,null,true,sample.Time.AddSeconds(5),5).Data=="Stale","State-only stale sample reused");
        Check(WarThunderFlight.Read(sample with{StateValid=false}).Ias==null,"Invalid state values reused");
        Check(!WarThunderFlight.Available(sample with{Vehicle=new(true,"tank","tank",null,null,null,null,null)}),"Ground vehicle reclassified from stray fields");
        var values=sample.StateValues!.ToDictionary(x=>x.Key,x=>x.Value);values.Remove("IAS, km/h");
        var partial=sample with{StateValues=values};
        Check(WarThunderFlight.Read(partial).Ias==null&&WarThunderFlight.Read(partial).Altitude==3898,"Missing lane suppressed other values");
        Check(new FlightStateMachine().Update(partial,null,true,partial.Time,0).Data=="Partial","Incomplete required flight fields treated as complete");
        var registry=BlackboardRegistry.Flight();var monitor=new AircraftAlertMonitor();
        BoardSnapshot B(double t)=>registry.Snapshot(sample.Time.AddSeconds(t),("telemetry.valid",true,"state",BoardValidity.Valid),("aircraft.type",null,"indicators",BoardValidity.Unknown),("flight.load",7.53d,"state",BoardValidity.Valid));
        monitor.Update(B(0),new(),0);
        Check(monitor.Update(B(.6),new(),.6).Events.Any(e=>e.Id=="high_g"),"Generic state warning requires unavailable aircraft ID");
        Check(AircraftLandingGuidance.Heading(sample)==null&&AircraftPerformanceCatalog.Find(sample.Vehicle.Type,[])==null,"Missing heading/model fabricated");
        Console.WriteLine("PASS captured state-only telemetry: decoding, flight values, state machine without map/model, independent missing lanes, stale/invalid rejection and generic warning.");
    }
    private sealed class LaneHandler(string state):HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            string json=request.RequestUri!.AbsolutePath switch
            {
                "/state"=>state,"/indicators"=>"{\"valid\":false}","/map_info.json"=>"{\"valid\":true}",
                "/map_obj.json"=>"", "/mission.json"=>"{\"status\":\"running\"}","/hudmsg"=>"{\"events\":[],\"damage\":[]}",_=>"{}"
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(json,Encoding.UTF8,"application/json")});
        }
    }
}
