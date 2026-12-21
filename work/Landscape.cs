using System;
using System.Windows;
using System.Windows.Media;
class Landscape:FrameworkElement {
    public Landscape(){Width=574;Height=146;}
    static Brush Ink(string s){return PanelApp.Ink(s);}
    protected override void OnRender(DrawingContext g) {
        Rect bounds=new Rect(0,0,574,146);
        g.PushClip(new RectangleGeometry(bounds,10,10));
        LinearGradientBrush sky=new LinearGradientBrush();
        sky.StartPoint=new Point(.5,0);sky.EndPoint=new Point(.5,1);
        sky.GradientStops.Add(new GradientStop(PanelApp.Ink("#749AAF").Color,0));
        sky.GradientStops.Add(new GradientStop(PanelApp.Ink("#DCEAE8").Color,.38));
        sky.GradientStops.Add(new GradientStop(PanelApp.Ink("#FFCE9A").Color,.68));
        sky.GradientStops.Add(new GradientStop(PanelApp.Ink("#80ADB2").Color,1));
        g.DrawRectangle(sky,null,bounds);
        Random r=new Random(5);
        for(int i=0;i<62;i++){
            double a=.25+r.NextDouble()*.55;
            g.DrawEllipse(Ink("#ACF4FFFF"),null,new Point(r.Next(574),r.Next(50)),a,a);
        }
        g.DrawEllipse(Ink("#15FFEABA"),null,new Point(370,55),33,33);
        g.DrawEllipse(Ink("#24FFEABA"),null,new Point(370,55),23,23);
        g.DrawEllipse(Ink("#FFE8BF"),null,new Point(370,55),16,16);
        g.DrawGeometry(Ink("#637F96"),null,Geometry.Parse("M0 75L120 58 168 72 210 51 228 59 237 56 278 78 315 65 333 71 344 69 364 80 398 63 443 53 574 72V107H0Z"));
        g.DrawGeometry(Ink("#415F78"),null,Geometry.Parse("M0 37L72 57 100 42 121 56 136 52 174 78 204 72 260 96 300 87 331 92 384 76 404 80 463 42 488 60 545 38 574 45V115H0Z"));
        g.DrawGeometry(Ink("#97B6C1"),null,Geometry.Parse("M66 60L100 42 121 56 136 52 154 65 135 57 119 62 100 51 94 55 97 49Z M425 66L463 42 488 60 468 53 462 57 458 50Z"));
        g.DrawRectangle(Ink("#82A8B4"),null,new Rect(0,98,574,48));
        for(int i=0;i<65;i++) {
            double x=r.Next(180,402),y=r.Next(100,146);
            g.DrawRectangle(Ink(x>335?"#A0FFE1AF":"#7297C5C7"),null,new Rect(x,y,r.Next(5,39),1));
        }
        for(int layer=0;layer<2;layer++) for(int side=0;side<2;side++){
            if(side==1)g.PushTransform(new MatrixTransform(-1,0,0,1,574,0));
            Brush b=Ink(layer==0?"#24475B":"#132F41");
            double width=layer==0?260-side*35:195-side*43;
            for(int i=0;i<width;i+=2) {
                double u=1-i/width;
                double baseY=layer==0?108:151;
                double y=baseY-u*(layer==0?39:64)+4*Math.Sin(i/26.0);
                double h=3+u*r.Next(12,layer==0?25:48);
                g.DrawRectangle(b,null,new Rect(i,y,3,baseY-y+5));
                g.PushTransform(new MatrixTransform(h,0,0,h,i,y+2));
                g.DrawGeometry(b,null,Geometry.Parse("M0 -1L-.13 -.52H-.07L-.19 -.25H-.13L-.24 0H.24L.13 -.25H.19L.07 -.52H.13Z"));
                g.Pop();
            }
            if(side==1)g.Pop();
        }
        g.DrawGeometry(null,new Pen(Ink("#EDFFFFFF"),1.6),Geometry.Parse("M277 73h6M291 73h6M287 63v6M287 77v6"));
        g.Pop();
    }
}
