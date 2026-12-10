namespace HoverHub.Core;

public sealed record NormalizedArea(double X,double Y,double Width,double Height)
{
    public bool Valid=>double.IsFinite(X+Y+Width+Height) && X>=0 && Y>=0 && Width>=.02 && Height>=.02
        && Width<=.6 && Height<=.6 && X+Width<=1.000001 && Y+Height<=1.000001 && Width*Height<=.30;
    public bool Contains(double x,double y)=>x>=X && x<=X+Width && y>=Y && y<=Y+Height;
}
public sealed record VisualMapOptions(int MinimumRed=150,double RedRatio=1.5,int MinimumPixels=3,int MaximumDiameter=22);
public sealed record VisualMapDetection(double X,double Y,int Pixels,double Width,double Height)
{public bool LockFrame {get;init;}}

// Local, bounded color components only. Red UI graphics are candidates, not proven enemy identities.
public static class VisualMapDetector
{
    public static VisualMapDetection[] Detect(byte[] bgra,int width,int height,int stride,VisualMapOptions options,IReadOnlyList<NormalizedArea>? excluded=null)
    {
        if(width is <8 or >1024 || height is <8 or >1024 || stride<width*4 || bgra.Length<(long)stride*height
            || options.MinimumRed is <50 or >255 || !double.IsFinite(options.RedRatio) || options.RedRatio is <1.1 or >4
            || options.MinimumPixels is <1 or >100 || options.MaximumDiameter is <3 or >100) throw new ArgumentException("Invalid image/options.");
        var mask=new bool[width*height]; var queue=new int[width*height];
        for(int y=0;y<height;y++) for(int x=0;x<width;x++)
        {
            int n=y*stride+x*4; int blue=bgra[n],green=bgra[n+1],red=bgra[n+2];
            if(red<options.MinimumRed || red<green*options.RedRatio || red<blue*options.RedRatio) continue;
            if(excluded?.Take(32).Any(area=>area.Contains(x/(double)width,y/(double)height))==true) continue;
            mask[y*width+x]=true;
        }
        var result=new List<VisualMapDetection>();
        for(int start=0;start<mask.Length;start++)
        {
            if(!mask[start]) continue;
            int head=0,tail=1,minX=width,maxX=0,minY=height,maxY=0; long sumX=0,sumY=0; queue[0]=start; mask[start]=false;
            while(head<tail)
            {
                int n=queue[head++],x=n%width,y=n/width; sumX+=x;sumY+=y;
                minX=Math.Min(minX,x);maxX=Math.Max(maxX,x);minY=Math.Min(minY,y);maxY=Math.Max(maxY,y);
                for(int dy=-1;dy<=1;dy++) for(int dx=-1;dx<=1;dx++)
                {
                    int nx=x+dx,ny=y+dy;
                    if(nx<0 || ny<0 || nx>=width || ny>=height) continue;
                    int next=ny*width+nx; if(!mask[next]) continue; mask[next]=false;queue[tail++]=next;
                }
            }
            int w=maxX-minX+1,h=maxY-minY+1;
            if(tail<options.MinimumPixels || w>options.MaximumDiameter || h>options.MaximumDiameter || w/(double)h is <.2 or >5) continue;
            result.Add(new(sumX/(double)tail/width,sumY/(double)tail/height,tail,w/(double)width,h/(double)height));
            if(result.Count>=128) break;
        }
        return result.ToArray();
    }
}

public sealed class VisualMapContact
{
    public string Id { get; init; }="";
    public double X { get; set; }
    public double Y { get; set; }
    public DateTimeOffset Seen { get; set; }
    public DateTimeOffset? Lost { get; set; }
}
public sealed class VisualMapTracker
{
    private readonly List<VisualMapContact> contacts=[];
    public IReadOnlyList<VisualMapContact> Contacts=>contacts;
    public void Clear()=>contacts.Clear();
    public void Observe(IReadOnlyList<VisualMapDetection> detections,DateTimeOffset now,double ghostSeconds)
    {
        if(!double.IsFinite(ghostSeconds)) throw new ArgumentException("Invalid ghost duration.");
        var matched=new HashSet<string>();
        foreach(var detection in detections.Take(128).Where(x=>double.IsFinite(x.X) && double.IsFinite(x.Y) && x.X is >=0 and <=1 && x.Y is >=0 and <=1))
        {
            var nearby=contacts.Where(x=>!matched.Contains(x.Id) && Math.Pow(x.X-detection.X,2)+Math.Pow(x.Y-detection.Y,2)<.0036).ToArray();
            var contact=nearby.Length==1 ? nearby[0] : new VisualMapContact { Id=Guid.NewGuid().ToString("N") };
            if(nearby.Length!=1) contacts.Add(contact);
            contact.X=detection.X;contact.Y=detection.Y;contact.Seen=now;contact.Lost=null; matched.Add(contact.Id);
        }
        foreach(var contact in contacts.Where(x=>!matched.Contains(x.Id))) contact.Lost??=now;
        contacts.RemoveAll(x=>x.Lost is { } lost && now-lost>=TimeSpan.FromSeconds(Math.Clamp(ghostSeconds,0,60)));
        if(contacts.Count>128) contacts.RemoveRange(0,contacts.Count-128);
    }
}
