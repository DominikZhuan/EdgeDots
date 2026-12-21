using System;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;

// Each dot has its own hysteresis and persistence. Ignore a single bright flash.
sealed class Contrast {
    bool ready, dark;
    int pending;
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
    readonly int x,top,radius;
    readonly int[] centers;
    public DotColumn(int centerX,int first,int last,int distance,int count=6) {
        x=centerX; top=first-distance; radius=distance;
        centers=new int[count];
        for(int i=0;i<count;i++)centers[i]=(int)Math.Round((last-first)*i/(double)(count-1))+distance;
    }
    public int[] Read() {
        try {
            using(var strip=new Bitmap(2*radius+1,centers[centers.Length-1]+radius+1)) {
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
        for(int i=0;i<centers.Length;i++)values[i]=Contrast.Ring(pixel,radius,centers[i],radius);
        return values;
    }
}
