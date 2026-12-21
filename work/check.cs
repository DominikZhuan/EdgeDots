using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Interop;
using System.Runtime.InteropServices;
class Check {
 static void MotionTests(){
    var left=new Dots(135,1080);var right=new Dots(135,1080);
    left.ResizeDot(2);right.ResizeDot(2);
    foreach(var dir in new[]{new Vector(-1,0),new Vector(1,0),new Vector(0,-1),new Vector(0,1),new Vector(-1,-1)}){
        var m=new Movement();
        Vector key=Movement.Target(1,(int)dir.X,(int)dir.Y,false,1);
        Vector total=new Vector();
        for(int n=0;n<1200;n++){
            var prev=m.Offset;
            m.AdvanceLoop(key,.78,1.0/60);
            var delta=new Vector(Movement.Wrap(m.Offset.X-prev.X,2),Movement.Wrap(m.Offset.Y-prev.Y,6));
            if(delta*dir<=0 || delta.Length>.014)throw new Exception("stalled or reversed");
            total+=delta;
            left.Position(m.Offset,true,false,1,96,1,false);
            right.Position(m.Offset,true,true,1,96,1,false);
            double sum=0;
            for(int i=0;i<12;i++){
                double f=left.weights[i];sum+=f;
                if(f<=0)continue;
                var p=left.centers[i];
                if(p!=right.centers[i] || Math.Abs(p.X-67.5)>48.001 || p.Y<16 || p.Y>1064)
                    throw new Exception("position outside local band");
            }
            if(Math.Abs(sum-5)>.00001)throw new Exception("seam lost a dot");
        }
        Assert(total.Length>15.5 && total.Length<15.6,"20s continued motion "+dir);
        for(int n=0;n<90;n++)m.AdvanceLoop(new Vector(),.78,.016);
        Assert(!m.AdvanceLoop(new Vector(),.78,.016),"release comes to rest");
    }
    left.Position(new Vector(-.50,-.5),true,false,1,72,1,false);
    Assert(left.centers[0].X<67.5 && left.centers[6].X>67.5 &&
        left.weights[0]>0 && left.weights[6]>0 && left.weights[5]>0 && left.weights[11]>0,"simultaneous corner wrap");
    left.Position(new Vector(-.60,0),true,false,1,72,1,false);
    Assert(left.weights[0]<.1 && left.weights[6]>.9,"A exits left and enters right");
    left.Position(new Vector(0,-.60),true,false,1,72,1,false);
    Assert(left.weights[0]==0 && left.weights[5]>.99 && left.centers[5].Y>980,"W exits at top and enters bottom");
    foreach(int hz in new[]{30,60,144}){
        foreach(double rate in new[]{.30,1.38,2.40,3.275,8.00}){
            var m=new Movement();
            var key=Movement.Target(1,-1,0,false,1);
            double cycles=0;
            for(int n=0;n<11*hz;n++){
                var prev=m.Offset;
                m.AdvanceLoop(key,rate,1.0/hz);
                double step=Movement.Wrap(prev.X-m.Offset.X,1);
                if(step<=0)throw new Exception("loop stalled or reversed");
                if(n>=hz)cycles+=step; // measure ten seconds after easing in
            }
            Assert(Math.Abs(cycles-rate*10)<.00001,rate+" cycles/s at "+hz+" Hz");
        }
        var sprint=new Movement();
        var up=Movement.Target(1,0,-1,true,1);
        double distance=0;
        for(int n=0;n<2*hz;n++){
            var prev=sprint.Offset;
            sprint.AdvanceLoop(up,8,1.0/hz);
            double dy=Movement.Wrap(prev.Y-sprint.Offset.Y,1);
            if(dy<=0)throw new Exception("vertical sprint reversed");
            if(n>=hz)distance+=dy;
        }
        Assert(Math.Abs(distance-11.2)<.00001,"vertical sprint at "+hz+" Hz");
    }
    left.Position(new Vector(-32,0),false,false,1,32,1,false);
    Assert(left.Count==6 && left.centers[0].X==35.5,"classic layout");
 }
 static void DesktopContrast(Edge edge){
    // A narrow, non-activating test pattern. Do not store or export desktop pixels.
    var backdrop=new Window{WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,
        ShowActivated=false,ShowInTaskbar=false,Topmost=true,Width=78,Height=edge.Height,
        Left=edge.Left+edge.Width/2-39,Top=edge.Top,WindowStartupLocation=WindowStartupLocation.Manual};
    var bars=new Canvas();
    backdrop.Content=bars;
    backdrop.Background=Brushes.Gray;
    edge.Row.ResizeDot(2);
    edge.Move(new Vector(),.8,true);
    for(int i=0;i<edge.Row.Count;i++){
        var bar=new Border{Width=78,Height=edge.Height*.135,Background=i%2==0?Brushes.Gainsboro:Brushes.DarkSlateGray};
        Canvas.SetTop(bar,edge.Height*(edge.Row.Level(i)-.0675));
        bars.Children.Add(bar);
    }
    try {
        backdrop.Show();edge.Opacity=1;edge.Raise();
        int matches=0;
        for(int k=0;k<6 && matches<2;k++){
            var frame=new DispatcherFrame();
            var delay=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(k==0?350:150)};
            delay.Tick+=delegate{delay.Stop();frame.Continue=false;};
            delay.Start();Dispatcher.PushFrame(frame);
            int[] samples=edge.Row.Location().Read();
            if(samples==null)throw new Exception("Desktop observation unavailable");
            bool correct=true;
            for(int i=0;i<edge.Row.Count;i++)if((samples[i]>=128)!=(i%2==0))correct=false;
            if(k==0)Console.WriteLine("Test pattern luma "+String.Join(",",samples));
            if(!correct){matches=0;continue;}
            edge.Row.Apply(samples);
            matches++;
        }
        Assert(matches==2,"desktop stripes sampled at actual overlay coordinates before and after recoloring");
    } finally {edge.Opacity=0;backdrop.Close();}
 }
 static void ToneTests(){
    var f=new Contrast();
    Assert(!f.Choose(0) && !f.Choose(250) && !f.Choose(50),"dark background gets light fill; ignore flash");
    Assert(!f.Choose(180) && f.Choose(180) && f.Choose(115),"bright background gets dark fill; hysteresis");
    Assert(f.Choose(0) && !f.Choose(0),"dark scene restores light fill");
    Assert(Contrast.Luma(255,255,255)==255 && Contrast.Luma(0,255,0)>Contrast.Luma(0,0,255),"weighted brightness");
    using(var swatch=new System.Drawing.Bitmap(101,221)){
        using(var graphics=System.Drawing.Graphics.FromImage(swatch)){
            graphics.Clear(System.Drawing.Color.Black);
            graphics.FillRectangle(System.Drawing.Brushes.White,0,0,22,30);
            graphics.FillRectangle(System.Drawing.Brushes.White,79,190,22,31);
        }
        var coords=new[]{new Point(30,50),new Point(110,50),new Point(30,250),new Point(110,250),new Point()};
        var slot=new DotColumn(coords,new double[]{1,1,1,1,0},new Point(-1920,50),new Point(-1770,350),1,10);
        Assert(String.Join(",",slot.Measure(swatch))=="255,0,0,255,-1","separate incoming and outgoing contrast, negative screen origin");
    }
    using(var strip=new System.Drawing.Bitmap(21,521)) {
        using(var g=System.Drawing.Graphics.FromImage(strip)){
            for(int i=0;i<6;i++){
                g.FillRectangle(i%2==0?System.Drawing.Brushes.White:System.Drawing.Brushes.Black,0,i*100,21,21);
                g.FillEllipse(i%2==0?System.Drawing.Brushes.Black:System.Drawing.Brushes.White,3,3+i*100,14,14);
            }
        }
        int[] values=new DotColumn(-50,10,510,10).Measure(strip);
        for(int i=0;i<6;i++)Assert(values[i]==(i%2==0?255:0),"ring excludes overlay "+i);
        var row=new Dots(100,1080);
        row.Measure(new Size(100,1080));row.Arrange(new Rect(0,0,100,1080));
        row.Apply(values);
        foreach(int style in new[]{0,1,2}) {
            if(style!=0)row.SetTone(style);
            row.UpdateLayout();
            var bitmap=new RenderTargetBitmap(100,1080,96,96,PixelFormats.Pbgra32);
            bitmap.Render(row);
            for(int i=0;i<6;i++){
                var pixel=new byte[4];
                bitmap.CopyPixels(new Int32Rect(50,135+162*i,1,1),pixel,4,0);
                bool dark=style==2 || (style==0 && i%2==0);
                if(pixel[3]!=255 || (pixel[0]<100)!=dark)throw new Exception("dot render "+style+" "+i);
            }
        }
        Assert(true,"auto, manual light and manual dark rendered fills");
    }
 }
 [DllImport("user32.dll")]static extern uint GetRegisteredRawInputDevices([Out] RawMouse.Device[] devices,ref uint count,uint size);
 static bool ReceivesMouse(IntPtr handle) {
    uint count=0;
    uint size=(uint)Marshal.SizeOf(typeof(RawMouse.Device));
    GetRegisteredRawInputDevices(null,ref count,size);
    if(count==0)return false;
    var devices=new RawMouse.Device[count];
    uint n=GetRegisteredRawInputDevices(devices,ref count,size);
    if(n>count)throw new Exception("Raw device enumeration failed");
    for(int i=0;i<n;i++)if(devices[i].Page==1 && devices[i].Usage==2 && devices[i].Target==handle && (devices[i].Flags&256)!=0)return true;
    return false;
 }
 static void Click(Window w,string id) {
    ((Button)w.FindName(id)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
 }
 static void RateControls(PanelApp p) {
    var w=p.Ui;
    var loop=(Slider)w.FindName("LoopRate");
    var classic=(Slider)w.FindName("Speed");
    var value=(TextBlock)w.FindName("SpeedText");
    Assert(loop.IsVisible && !classic.IsVisible && !loop.IsSnapToTickEnabled &&
           loop.Minimum==.3 && loop.Maximum==8 && loop.Value==2.4,"continuous loop slider and range");
    loop.Value=3.275;
    var wheel=new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,120);
    wheel.RoutedEvent=System.Windows.Input.Mouse.PreviewMouseWheelEvent;
    loop.RaiseEvent(wheel);
    Assert(wheel.Handled && Math.Abs(loop.Value-3.285)<1e-8,"wheel fine tuning");
    loop.Value=8;
    Assert(value.Text==8d.ToString("0.00")+" 次/秒","live loop speed display");
    var mini=(Dots)((Canvas)w.FindName("Scene")).Children[1];
    var reference=new Movement();
    for(int n=0;n<180;n++){
        if(n==70)loop.Value=1.38;
        if(n==100)((Slider)w.FindName("Band")).Value=90;
        var mouse=n>=120?new Vector(-.5,0):new Vector();
        p.AdvanceMotion(n<120?-1:0,0,false,mouse,1.0/60);
        reference.AdvanceLoop(n<120?new Vector(-1,0):mouse,loop.Value,1.0/60);
        double band=n<100?28.8:36;
        if(Math.Abs(mini.centers[0].X-(mini.Width/2+reference.Offset.X*band/1.3))>1e-6)
            throw new Exception("speed or width change disrupted loop");
    }
    Assert(true,"live speed and width changes preserve phase with keyboard and mouse");
    Click(w,"Classic");
    Assert(!loop.IsVisible && classic.IsVisible && classic.IsSnapToTickEnabled && value.Text=="5 / 10","classic response unchanged");
    classic.Value=9;
    Click(w,"Phone");
    Assert(loop.Value==1.38 && value.Text==1.38.ToString("0.00")+" 次/秒","loop rate separate from classic");
    Click(w,"Classic");
    Assert(value.Text=="9 / 10","classic response retained");
    Click(w,"Phone");
 }
 static void MouseTests() {
    var m=new MouseLook();var raw=new RawMouse();
    int header=IntPtr.Size==8?24:16;
    Assert(Marshal.SizeOf(typeof(RawMouse.Packet))==header+24 && Marshal.OffsetOf(typeof(RawMouse.Packet),"X").ToInt32()==header+12,"raw packet layout");
    raw.Accumulate(new RawMouse.Packet{X=12,Y=-2});
    raw.Accumulate(new RawMouse.Packet{X=-4,Y=-3});
    raw.Accumulate(new RawMouse.Packet{Flags=1,X=65535,Y=65220});
    Assert(raw.Take()==new Vector(8,-5) && raw.Take().Length==0,"batch signed relative deltas, reject absolute, clear on consume");
    var a=m.Step(new Vector(8,-5),.016,1,100,1,false);m.Reset();
    var b=m.Step(new Vector(8,-5),.016,1,100,2,true);m.Reset();
    Assert(a.X>0 && a.Y<0 && a.X==-b.X && a.Y==b.Y,"reverse and Y inversion");
    var c=m.Step(new Vector(16,-10),.016,1,100,1,false);m.Reset();
    Assert(c.Length>a.Length && Math.Abs(c.Length-m.Step(new Vector(8,-5),.016,2,100,1,false).Length)<1e-6,"speed and gain");
    m.Reset();for(int i=0;i<50;i++)a=m.Step(new Vector(10,0),.01,1,100,1,false);
    m.Reset();for(int i=0;i<25;i++)b=m.Step(new Vector(20,0),.02,1,100,1,false);
    Assert((a-b).Length<1e-6,"stable across frame rates");
    Assert(m.Step(new Vector(80000,90000),.016,3,100,1,false).Length<1.00001,"flick limit");
    Assert(MouseLook.Combine(new Vector(44.8,0),new Vector(1,0),32).Length<=44.80001,"combined bound");
    for(int i=0;i<60;i++)a=m.Step(new Vector(),.016,1,100,1,false);
    Assert(a.Length==0,"return without moving pointer position");
    m.Step(new Vector(30,5),.016,1,100,1,false);
    Assert(m.Step(new Vector(),.5,1,100,1,false).Length==0,"stale input reset");
 }
 [DllImport("user32.dll")]static extern IntPtr SendMessage(IntPtr h,int msg,IntPtr id,IntPtr data);
 [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr h,out Bounds b);
 struct Bounds {public int left,top,right,bottom;}
 static void Assert(bool ok,string label){if(!ok)throw new Exception(label);Console.WriteLine("PASS "+label);}
 [STAThread]public static int Main(string[] args){
 try{
 MouseTests();
 Movement mv=new Movement();
 var t=Movement.Target(1,1,-1,true,10);
 Assert(Math.Abs(t.Length-14)<.001 && t.X>0 && t.Y<0,"diagonal + boost");
 Assert(Movement.Target(2,1,0,false,12).X==-12 && Movement.Target(0,1,1,true,32).Length==0,"reverse and fixed");
 for(int i=0;i<60;i++)mv.Step(t,4,.016);
 Assert((mv.Offset-t).Length<.01,"approach");
 for(int i=0;i<60;i++)mv.Step(new Vector(),4,.016);
 Assert(mv.Offset.Length==0,"return");
 Application app=new Application();app.ShutdownMode=ShutdownMode.OnExplicitShutdown;
 ToneTests();
 MotionTests();
 PanelApp p=new PanelApp(); Window w=p.Ui;
 var helper=new WindowInteropHelper(w);
 w.ShowActivated=false;w.ShowInTaskbar=false;w.Opacity=0;w.Show();
 w.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(delegate{}));
 w.UpdateLayout();
 Console.WriteLine(((TextBlock)w.FindName("ShowKey")).Text+" "+((TextBlock)w.FindName("ModeKey")).Text);
 var root=(FrameworkElement)w.Content;
 int width=(int)root.ActualWidth,height=(int)root.ActualHeight;
 Console.WriteLine(width+"x"+height);
 var bmp=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
 bmp.Render(root);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));
 using(var f=File.Create("work/preview.png"))enc.Save(f);
 RateControls(p);
 p.Select(2);p.Select(1);p.Select(0);
 if(args.Length>0){
 SendMessage(helper.Handle,0x312,new IntPtr(12),IntPtr.Zero);
 Assert(((TextBlock)w.FindName("Hint")).Text.Contains("Shift"),"mode hotkey handler");
 SendMessage(helper.Handle,0x312,new IntPtr(12),IntPtr.Zero);
 Assert(((TextBlock)w.FindName("Hint")).Text.Contains("固定"),"mode restore");
 SendMessage(helper.Handle,0x312,new IntPtr(11),IntPtr.Zero);
 Assert(app.Windows.Count==3,"toggle on");
 var size=(Slider)w.FindName("Diameter");
 foreach(double pct in new[]{60d,200d,100d}){
    size.Value=pct;
    foreach(Window window in app.Windows)if(window is Edge){
        var row=((Edge)window).Row;
        Assert(Math.Abs(row.Radius-Math.Max(2.6,row.Height/190)*pct/100)<.001,"live diameter "+pct);
        Assert(row.Width/2-44.8*((Edge)window).Scale>1.4*row.Radius+1,"sampling margin at max shift");
    }
 }
 if(args[0]=="desktop"){
    Assert(!ReceivesMouse(helper.Handle),"fixed stays idle while displayed");
    Click(w,"Follow");
    Assert(ReceivesMouse(helper.Handle),"raw mouse registered in background");
    Click(w,"KeysOnly");Assert(!ReceivesMouse(helper.Handle),"keyboard only releases mouse");
    Click(w,"MouseOnly");Assert(ReceivesMouse(helper.Handle),"mouse only");
    Click(w,"Fixed");Assert(!ReceivesMouse(helper.Handle),"fixed releases mouse");
    Click(w,"Reverse");Assert(ReceivesMouse(helper.Handle),"dynamic resumes mouse");
 }
 SendMessage(helper.Handle,0x312,new IntPtr(11),IntPtr.Zero);
 Assert(app.Windows.Count==1,"toggle off");
 if(args[0]=="desktop")Assert(!ReceivesMouse(helper.Handle),"hidden inactive panel releases input");
 var orig=GetForegroundWindow();
 var rect=System.Windows.Forms.Screen.PrimaryScreen.Bounds;
 for(int i=0;i<2;i++){
 Edge edge=new Edge(rect,i==1); edge.Opacity=0;edge.Show();edge.Raise();
 edge.Move(t,.5);
 edge.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,new Action(delegate{}));
 Bounds b;GetWindowRect(edge.H,out b);
 Console.WriteLine(string.Format("Rect {0},{1} - {2},{3}, primary {4}",b.left,b.top,b.right,b.bottom,rect));
 Assert((Native.GetWindowLong(edge.H,-20)&0x080800A0)==0x080800A0,"transparent layered tool window + no activate");
 Assert(GetForegroundWindow()==orig,"foreground unchanged");
 Assert(Math.Abs((i==0?b.left-rect.Left:b.right-rect.Right))<=1 && Math.Abs(b.bottom-rect.Bottom)<=1,"edge placement");
 Assert(edge.Row.Width/2-32*1.4*edge.Scale>edge.Row.Height/160,"edge margin at max shift");
 if(args[0]=="stripes")DesktopContrast(edge);
 edge.Close();
 }
 }
 w.Close();app.Shutdown();return 0;
 }catch(Exception ex){Console.WriteLine(ex);return 1;}
 }
}
