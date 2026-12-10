namespace HoverHub.Core;

// Bearing-only observations. Screen radius is intentionally never exported as range.
public sealed record RwrBearing(double BearingDegrees,double UncertaintyDegrees=10)
{
    public double? RangeMeters => null;
    public bool MissileConfirmed => false;
}
public static class RwrProjection
{
    public static RwrBearing[] Detect(byte[] pixels,int width,int height,double heading,bool northUp,
        IReadOnlyList<NormalizedArea>? excluded=null)
    {
        if(width is <8 or >512 || height is <8 or >512 || pixels.Length!=(long)width*height*4 || !double.IsFinite(heading))
            throw new ArgumentException("Invalid RWR frame or heading.");
        // Yellow/orange/red symbols; reject green/white grid. Results remain unclassified bearing candidates.
        var bins=new int[72];
        for(int y=0;y<height;y++)for(int x=0;x<width;x++)
        {
            double nx=x/(double)width,ny=y/(double)height,dx=(nx-.5)*2,dy=(ny-.5)*2,r=Math.Sqrt(dx*dx+dy*dy);
            if(r is <.15 or >.86 || excluded?.Take(32).Any(a=>a.Contains(nx,ny))==true)continue;
            int i=(y*width+x)*4;double b=pixels[i],g=pixels[i+1],red=pixels[i+2];
            if(red<130 || red<g*.85 || red<b*1.6 || Math.Max(red,g)-b<60)continue;
            double angle=(Math.Atan2(dx,-dy)*180/Math.PI+360)%360;
            bins[(int)(angle/5)]++;
        }
        var result=new List<RwrBearing>();var used=new bool[72];
        foreach(int index in Enumerable.Range(0,72).OrderByDescending(i=>bins[i]))
        {
            if(used[index] || bins[index]<4)continue;
            int total=0;double sx=0,sy=0;
            for(int offset=-2;offset<=2;offset++)
            {int bin=(index+offset+72)%72;used[bin]=true;double a=(bin*5+2.5)*Math.PI/180;total+=bins[bin];sx+=Math.Sin(a)*bins[bin];sy+=Math.Cos(a)*bins[bin];}
            if(total<6)continue;
            double bearing=(Math.Atan2(sx,sy)*180/Math.PI+(northUp?0:heading)+360)%360;
            result.Add(new(bearing));if(result.Count>=8)break;
        }
        return result.ToArray();
    }
}
