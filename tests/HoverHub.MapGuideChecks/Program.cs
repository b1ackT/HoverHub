using HoverHub.Core;
using System.Text.Json;

void Check(bool value,string text) { if(!value) throw new Exception(text); }
Check(MapGuideCatalog.Items.Length>=40 && MapGuideCatalog.Find("poland")?.Url=="https://ratline.site/guides/poland.html","Verified source catalog missing map URLs.");
foreach(string bad in new[] { "http://ratline.site/guides/","https://ratline.site.evil.test/","https://user:password@ratline.site/","https://ratline.site:8443/","file:///C:/test" }) Check(!MapGuideCatalog.SourceUrl(bad),"Unsafe source URL accepted.");
string path=Path.Combine(Path.GetTempPath(),"HoverHub-map-guide-"+Guid.NewGuid().ToString("N")+".json");
try
{
    var book=new MapGuideNotebook(path);
    Check(book.Visible("map-one").Length==0 && book.Add("map-one",.2,.3)==null,"Pins displayed without manual identity binding.");
    Check(!book.Select("invented-map") && !book.Bind(""),"Unknown map or empty telemetry binding accepted.");
    Check(book.Select("poland") && book.Bind("map-one"),"Manual map bind failed.");
    var pin=book.Add("map-one",.2,.3,"持守点"); Check(pin!=null && pin.MapId=="poland" && pin.SourceUrl==MapGuideCatalog.Find("poland")!.Url,"Manual study pin lost map/source association.");
    Check(book.Visible("map-one").Length==1 && book.Visible("other-map").Length==0,"Study pin leaked to unrelated map.");
    Check(book.Add("map-one",double.NaN,.5)==null && book.Add("map-one",1.1,.5)==null,"Invalid study coordinates accepted.");
    book.ObserveMap("map-two"); Check(book.Visible("map-two").Length==0 && book.ActiveTelemetryKey=="","Map transition reused old binding.");
    Check(book.Bind("map-two") && book.Visible("map-two").Length==1,"Re-confirmed same map did not restore own notebook.");
    book.Select("normandy"); Check(book.ActiveTelemetryKey=="" && book.Visible("map-two").Length==0,"Selecting another teaching map left old pins visible.");
    var loaded=new MapGuideNotebook(path); Check(loaded.Pins.Count==1 && loaded.MapId=="normandy" && loaded.ActiveTelemetryKey=="","Reload lost notebook or silently restored old map identity.");
    loaded.Select("poland"); loaded.Bind("new-session"); Check(loaded.RemoveNearest("new-session",.21,.31),"Removing nearby own study pin failed.");
    Check(new MapGuideNotebook(path).Pins.Count==0,"Removed study pin reappeared after restart.");
    File.WriteAllText(path,JsonSerializer.Serialize(new { MapId="poland",Pins=new[] { new MapStudyPin("bad","poland",.2,.3,"bad",DateTimeOffset.Now,"https://evil.test/") } }));
    Check(new MapGuideNotebook(path).Pins.Count==0,"Untrusted pin source loaded from notebook.");
    File.WriteAllText(path,"{broken"); Check(new MapGuideNotebook(path).Error!=null,"Invalid notebook lacked a recoverable status.");
}
finally { if(File.Exists(path)) File.Delete(path); if(File.Exists(path+".tmp")) File.Delete(path+".tmp"); }
Console.WriteLine("PASS guide URL catalog/allowlist, manual map association, pin bounds/source/persistence, no stale binding after reload/map switch and recoverable invalid notebook.");
