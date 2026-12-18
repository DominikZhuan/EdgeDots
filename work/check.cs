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
 p.Select(2);p.Select(1);p.Select(0);
 if(args.Length>0){
 SendMessage(helper.Handle,0x312,new IntPtr(12),IntPtr.Zero);
 Assert(((TextBlock)w.FindName("Hint")).Text.Contains("Shift"),"mode hotkey handler");
 SendMessage(helper.Handle,0x312,new IntPtr(12),IntPtr.Zero);
 Assert(((TextBlock)w.FindName("Hint")).Text.Contains("固定"),"mode restore");
 SendMessage(helper.Handle,0x312,new IntPtr(11),IntPtr.Zero);
 Assert(app.Windows.Count==3,"toggle on");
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
 edge.Close();
 }
 }
 w.Close();app.Shutdown();return 0;
 }catch(Exception ex){Console.WriteLine(ex);return 1;}
 }
}
