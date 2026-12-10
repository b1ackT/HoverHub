namespace HoverHub.Core;
/// <summary>Bounded local B-scan symbol extraction: suppress long grid/scan runs before finding dense target heads.</summary>
public static class RadarSymbolDetector
{
    private sealed record Blob(double X,double Y,int Count,int MinX,int MinY,int MaxX,int MaxY);
    public static VisualMapDetection[] Detect(byte[] pixels,int width,int height,IReadOnlyList<NormalizedArea>? exclusions=null)
    {
        if(width is<8 or>1024||height is<8 or>1024||pixels.Length!=(long)width*height*4)throw new ArgumentException("Invalid radar frame");
        int n=width*height;var mask=new bool[n];var lines=new bool[n];
        int mx=Math.Max(1,Math.Min(12,width/40)),my=Math.Max(1,Math.Min(12,height/40));
        for(int y=my;y<height-my;y++)for(int x=mx;x<width-mx;x++)
        {
            int i=(y*width+x)*4;double b=pixels[i],g=pixels[i+1],r=pixels[i+2];
            if(g<145||g<r*.8||g<b*1.5||Math.Max(r,g)-b<65||exclusions?.Take(32).Any(a=>a.Contains(x/(double)width,y/(double)height))==true)continue;
            mask[y*width+x]=true;
        }
        int length=Math.Max(24,Math.Min(width,height)/8);
        for(int y=0;y<height;y++){int start=-1;for(int x=0;x<=width;x++){if(x<width&&mask[y*width+x]){if(start<0)start=x;}else if(start>=0){if(x-start>=length)for(int j=start;j<x;j++)lines[y*width+j]=true;start=-1;}}}
        for(int x=0;x<width;x++){int start=-1;for(int y=0;y<=height;y++){if(y<height&&mask[y*width+x]){if(start<0)start=y;}else if(start>=0){if(y-start>=length)for(int j=start;j<y;j++)lines[j*width+x]=true;start=-1;}}}
        var clean=new bool[n];for(int i=0;i<n;i++)clean[i]=mask[i]&&!lines[i];
        var cores=new bool[n];for(int y=1;y<height-1;y++)for(int x=1;x<width-1;x++)
        {bool full=true;for(int dy=-1;dy<=1&&full;dy++)for(int dx=-1;dx<=1;dx++)if(!clean[(y+dy)*width+x+dx]){full=false;break;}cores[y*width+x]=full;}
        var blobs=Components(cores,width,height).Where(b=>b.Count>=8&&(b.MaxX-b.MinX+1)/(double)(b.MaxY-b.MinY+1) is>=.3 and<=3&&b.MaxX-b.MinX>=1&&b.MaxY-b.MinY>=1&&b.MaxX-b.MinX<48&&b.MaxY-b.MinY<48).OrderByDescending(b=>b.Count).ToList();
        var merged=new List<Blob>();
        foreach(var b in blobs)
        {
            int index=merged.FindIndex(a=>double.Hypot(a.X-b.X,a.Y-b.Y)<=Math.Clamp(Math.Max(a.MaxY-a.MinY,b.MaxY-b.MinY)*.9,10,20)&&Math.Max(a.MaxX,b.MaxX)-Math.Min(a.MinX,b.MinX)<=36&&Math.Max(a.MaxY,b.MaxY)-Math.Min(a.MinY,b.MinY)<=40);
            if(index<0)merged.Add(b);else{var a=merged[index];int count=a.Count+b.Count;merged[index]=new((a.X*a.Count+b.X*b.Count)/count,(a.Y*a.Count+b.Y*b.Count)/count,count,Math.Min(a.MinX,b.MinX),Math.Min(a.MinY,b.MinY),Math.Max(a.MaxX,b.MaxX),Math.Max(a.MaxY,b.MaxY));}
        }
        var result=new List<VisualMapDetection>();
        foreach(var b in merged.Where(b=>(b.MaxX-b.MinX+3)/(double)(b.MaxY-b.MinY+3) is>=.55 and<=1.7&&CenterFilled(b.X,b.Y)).Take(32))result.Add(new(b.X/width,b.Y/height,b.Count,(b.MaxX-b.MinX+3d)/width,(b.MaxY-b.MinY+3d)/height){LockFrame=Box(b.X,b.Y)});
        // Older B-scan modes use isolated short bars. Do not admit remnants adjoining removed grid lines.
        foreach(var b in merged.Count==0?Components((bool[])clean.Clone(),width,height):new List<Blob>())
        {
            int w=b.MaxX-b.MinX+1,h=b.MaxY-b.MinY+1;if(w<3||w>18||h>5||w<h*1.2||b.Count<3||b.Count<(w*h)*.55||result.Any(d=>double.Hypot(d.X*width-b.X,d.Y*height-b.Y)<18))continue;
            bool adjacent=false;for(int y=Math.Max(0,b.MinY-3);y<=Math.Min(height-1,b.MaxY+3)&&!adjacent;y++)for(int x=Math.Max(0,b.MinX-3);x<=Math.Min(width-1,b.MaxX+3);x++)if(lines[y*width+x]){adjacent=true;break;}
            if(!adjacent)result.Add(new(b.X/width,b.Y/height,b.Count,w/(double)width,h/(double)height));if(result.Count>=32)break;
        }
        return result.ToArray();
        bool CenterFilled(double cx,double cy)
        {
            int x=(int)Math.Round(cx),y=(int)Math.Round(cy);int hits=0;for(int dy=-1;dy<=1;dy++)for(int dx=-1;dx<=1;dx++)if(x+dx>=0&&x+dx<width&&y+dy>=0&&y+dy<height&&mask[(y+dy)*width+x+dx])hits++;return hits>=7;
        }
        bool Box(double cx,double cy)
        {
            int x=(int)Math.Round(cx),y=(int)Math.Round(cy);
            for(int rx=10;rx<=24;rx+=2)for(int ry=10;ry<=24;ry+=2)
            {
                if(x-rx<0||y-ry<0||x+rx>=width||y+ry>=height)continue;
                int top=0,bottom=0,left=0,right=0;
                bool Hit(int px,int py)=>mask[py*width+px]||px>0&&mask[py*width+px-1]||px<width-1&&mask[py*width+px+1];
                for(int dx=-rx+2;dx<=rx-2;dx++){if(Hit(x+dx,y-ry))top++;if(Hit(x+dx,y+ry))bottom++;}
                for(int dy=-ry+2;dy<=ry-2;dy++){if(Hit(x-rx,y+dy))left++;if(Hit(x+rx,y+dy))right++;}
                if(Math.Min(top,bottom)>=(2*rx-3)*.85&&Math.Min(left,right)>=(2*ry-3)*.85)return true;
            }
            return false;
        }
    }
    private static List<Blob> Components(bool[] mask,int width,int height)
    {
        var result=new List<Blob>();var queue=new int[mask.Length];
        for(int start=0;start<mask.Length;start++)
        {
            if(!mask[start])continue;int head=0,tail=1,minX=width,minY=height,maxX=0,maxY=0;long sx=0,sy=0;queue[0]=start;mask[start]=false;
            while(head<tail){int i=queue[head++],x=i%width,y=i/width;sx+=x;sy+=y;minX=Math.Min(minX,x);minY=Math.Min(minY,y);maxX=Math.Max(maxX,x);maxY=Math.Max(maxY,y);
                for(int dy=-1;dy<=1;dy++)for(int dx=-1;dx<=1;dx++){int nx=x+dx,ny=y+dy;if(nx<0||nx>=width||ny<0||ny>=height)continue;int j=ny*width+nx;if(mask[j]){mask[j]=false;queue[tail++]=j;}}}
            result.Add(new(sx/(double)tail,sy/(double)tail,tail,minX,minY,maxX,maxY));if(result.Count>=4096)break;
        }
        return result;
    }
}
