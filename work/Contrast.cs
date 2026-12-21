using System;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;

// Each dot has its own hysteresis and persistence. Ignore a single bright flash.
sealed class Contrast {
    bool ready, dark;
    int pending;
    public void Reset(){ready=false;pending=0;}
    public bool Choose(int luma) {
        if(!ready) {
            ready=true;
            dark=luma>=128;
        } else if(dark ? luma<=112 : luma>=144) {
            if(++pending>=2) { dark=!dark; pending=0; }
        } else pending=0;
        return dark;
    }
    public static int Luma(int r,int g,int b) {return (54*r+183*g+19*b+128)>>8;}
    // Trim one outlier on each end. The ring excludes the dot and its outline.
    public static int Ring(Func<int,int,int> read,int x,int y,int radius) {
        int lo=255,hi=0,sum=0;
        for(int j=-1;j<=1;j++)for(int i=-1;i<=1;i++){
            if(i==0 && j==0)continue;
            int v=read(x+i*radius,y+j*radius);
            lo=Math.Min(lo,v);hi=Math.Max(hi,v);sum+=v;
        }
        return (sum-lo-hi)/6;
    }
}

// Snapshot of a single moving column in physical screen coordinates.
// Only luminance numbers cross back to the UI thread.
sealed class DotColumn {
    readonly int x,top,radius,width,height;
    readonly int[] centers,columns;
    public DotColumn(int centerX,int first,int last,int distance,int count=6) {
        x=centerX; top=first-distance; radius=distance;
        width=distance*2+1;height=last-first+width;
        centers=new int[count];
        columns=new int[count];
        for(int i=0;i<count;i++){
            centers[i]=(int)Math.Round((last-first)*i/(double)(count-1))+distance;
            columns[i]=distance;
        }
    }
    // Sample outgoing and incoming points at their own locations, including corners.
    public DotColumn(System.Windows.Point[] points,double[] weights,System.Windows.Point origin,
                     System.Windows.Point end,double dpi,int distance) {
        radius=distance;
        centers=new int[points.Length];columns=new int[points.Length];
        int minX=int.MaxValue,minY=int.MaxValue,maxX=int.MinValue,maxY=int.MinValue;
        for(int i=0;i<points.Length;i++){
            if(weights[i]<=0)continue;
            int px=(int)Math.Round(origin.X+points[i].X*dpi);
            int py=(int)Math.Round(origin.Y+points[i].Y*dpi);
            columns[i]=Math.Max((int)origin.X+radius,Math.Min((int)end.X-radius-1,px));
            centers[i]=Math.Max((int)origin.Y+radius,Math.Min((int)end.Y-radius-1,py));
            minX=Math.Min(minX,columns[i]);maxX=Math.Max(maxX,columns[i]);
            minY=Math.Min(minY,centers[i]);maxY=Math.Max(maxY,centers[i]);
        }
        x=minX;top=minY-radius;
        width=maxX-minX+2*radius+1;height=maxY-minY+2*radius+1;
        for(int i=0;i<points.Length;i++){
            if(weights[i]<=0){columns[i]=-1;continue;}
            columns[i]-=x-radius;centers[i]-=top;
        }
    }
    public int[] Read() {
        try {
            using(var strip=new Bitmap(width,height)) {
                using(var g=Graphics.FromImage(strip))
                    g.CopyFromScreen(x-radius,top,0,0,strip.Size,CopyPixelOperation.SourceCopy);
                return Measure(strip);
            }
        } catch(Win32Exception) {return null;}
          catch(ExternalException) {return null;}
          catch(ArgumentException) {return null;}
          catch(InvalidOperationException) {return null;}
    }
    internal int[] Measure(Bitmap strip) {
        int[] values=new int[centers.Length];
        Func<int,int,int> pixel=delegate(int i,int j){
            var c=strip.GetPixel(i,j);
            return Contrast.Luma(c.R,c.G,c.B);
        };
        for(int i=0;i<centers.Length;i++)
            values[i]=columns[i]<0?-1:Contrast.Ring(pixel,columns[i],centers[i],radius);
        return values;
    }
}
