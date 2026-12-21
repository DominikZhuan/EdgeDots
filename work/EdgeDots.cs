using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Screen = System.Windows.Forms.Screen;
using RectI = System.Drawing.Rectangle;

static class Native {
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h,int index);
    [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr h,int index,int style);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after,int x,int y,int w,int height,int flags);
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h,int id,uint modifiers,uint key);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h,int id);
    public static bool Down(int key) { return GetAsyncKeyState(key)<0; }
}
class Movement {
    public Vector Offset;
    Vector velocity;
    public void Reset() {velocity=Offset=new Vector();}
    public static double Wrap(double v,double period) {
        return v-period*Math.Floor(v/period+.5);
    }
    public bool AdvanceLoop(Vector input,double cyclesPerSecond,double seconds) {
        // A single held direction has unit length. One cycle is one column or row pitch.
        // Use an exact exponential integral so the path survives variable frame times.
        if(seconds<=0 || seconds>.25){velocity=new Vector();return false;}
        Vector target=input*cyclesPerSecond;
        double tau=.065;
        double k=1-Math.Exp(-seconds/tau);
        Vector step=target*seconds+(velocity-target)*(tau*k);
        velocity+=(target-velocity)*k;
        if(velocity.LengthSquared<.000001 && target.LengthSquared==0)velocity=new Vector();
        if(step.LengthSquared==0)return false;
        Offset=new Vector(Wrap(Offset.X+step.X,2),Wrap(Offset.Y+step.Y,6));
        return true;
    }
    public static Vector Target(int mode,int dx,int dy,bool shift,double amp) {
        if(mode==0 || (dx==0 && dy==0)) return new Vector();
        Vector v=new Vector(dx,dy);
        v.Normalize();
        return v * (mode==1 ? amp : -amp) * (shift ? 1.4 : 1);
    }
    public bool Step(Vector target,double rate,double elapsed) {
        Vector before=Offset;
        double k=1-Math.Exp(-Math.Min(elapsed,.06)*(3+rate*1.65));
        Offset+=(target-Offset)*k;
        if ((target-Offset).LengthSquared<.0025) Offset=target;
        return before!=Offset;
    }
}
class Dots : FrameworkElement {
    readonly bool[] dark=new bool[12];
    readonly Contrast[] filters=new Contrast[12];
    internal readonly Point[] centers=new Point[12];
    internal readonly double[] weights=new double[12];
    static readonly Brush charcoal=new SolidColorBrush(Color.FromRgb(9,15,21));
    double factor=1;
    bool phone;
    public int Count {get{return phone?5:6;}}
    public double Level(int i){return phone?.5+(i-2)*.184:.125+i*.15;}
    internal double Radius {get{return Math.Max(2.6,Height/190)*factor;}}
    static double Fade(double d,double edge,double overlap) {
        double f=Math.Max(0,Math.Min(1,(edge+overlap-Math.Abs(d))/(2*overlap)));
        return f*f*(3-2*f);
    }
    void Place(int slot,double x,double y,double amount) {
        if(weights[slot]==0 && amount>0)filters[slot].Reset();
        weights[slot]=amount;
        centers[slot]=new Point(x,y);
    }
    public void Position(Vector delta,bool mobile,bool right,double scale,double amp,double alpha,bool preview) {
        phone=mobile; Opacity=alpha;
        if(mobile){
            // Each screen edge is a separate repeating band. Both move in the same
            // direction. Adjacent copies share the fade only while crossing the seam.
            double band=preview?Math.Min(36,amp*.4):amp*scale;
            double pitch=preview?.16:.184;
            for(int col=0;col<2;col++){
                double x=Movement.Wrap(delta.X+col,2);
                for(int row=0;row<6;row++){
                    double y=Movement.Wrap(delta.Y+row-2,6);
                    Place(col*6+row,Width/2+band*x/1.30,Height*(.5+pitch*y),
                          Fade(x,.5,.15)*Fade(y,2.5,.10));
                }
            }
        }else{
            for(int i=0;i<6;i++)Place(i,Width/2+delta.X*(preview?.34:scale),
                Height*Level(i)+delta.Y*(preview?.28:scale),1);
            Array.Clear(weights,6,6);
        }
        InvalidateVisual();
    }
    public void ResizeDot(double scale) {
        if(factor==scale)return;
        factor=scale;
        InvalidateVisual();
    }
    public void SetTone(int tone){
        for(int i=0;i<12;i++){filters[i]=new Contrast();dark[i]=tone==2;}
        InvalidateVisual();
    }
    public void Apply(int[] levels) {
        if(levels==null || levels.Length>weights.Length)return;
        bool changed=false;
        for(int i=0;i<levels.Length;i++) {
            if(levels[i]<0 || weights[i]<=0)continue;
            bool next=filters[i].Choose(levels[i]);
            if(next!=dark[i]){changed=true;dark[i]=next;}
        }
        if(changed)InvalidateVisual();
    }
    public DotColumn Location() {
        Point origin=PointToScreen(new Point());
        Point end=PointToScreen(new Point(Width,Height));
        double dpi=(end.Y-origin.Y)/Height;
        int gap=(int)Math.Ceiling((Radius*1.4+1)*dpi);
        return new DotColumn(centers,weights,origin,end,dpi,gap);
    }
    public void PreviewTone(Func<int,int,int> read,int xOffset) {
        int[] values=new int[12];
        for(int i=0;i<12;i++){
            values[i]=weights[i]<=0?-1:Contrast.Ring(read,xOffset+(int)Math.Round(centers[i].X),
                (int)Math.Round(centers[i].Y),(int)Math.Ceiling(Radius*1.4));
        }
        Apply(values);
    }
    public Dots(double width,double height) {
        Width=width; Height=height; IsHitTestVisible=false;
        SetTone(0);
        Position(new Vector(),false,false,1,16,1,false);
    }
    protected override void OnRender(DrawingContext dc) {
        double r=Radius;
        Pen blackEdge=new Pen(charcoal,Math.Max(1,r*.28));
        Pen whiteEdge=new Pen(Brushes.White,Math.Max(1,r*.28));
        for(int i=0;i<12;i++) {
            if(weights[i]<.0001)continue;
            double s=Math.Sqrt(weights[i]);
            if(s<1)dc.PushOpacity(s);
            dc.DrawEllipse(dark[i]?charcoal:Brushes.White,dark[i]?whiteEdge:blackEdge,centers[i],r*s,r*s);
            if(s<1)dc.Pop();
        }
    }
}
class Edge : Window {
    readonly bool isRight;
    public Dots Row;
    public double Scale;
    public IntPtr H;
    public Edge(RectI rect, bool right) {
        isRight=right;
        WindowStyle=WindowStyle.None; ResizeMode=ResizeMode.NoResize;
        AllowsTransparency=true; Background=Brushes.Transparent;
        ShowInTaskbar=false; ShowActivated=false; Focusable=false;
        IsHitTestVisible=false; Topmost=true;
        WindowStartupLocation=WindowStartupLocation.Manual;
        H=new WindowInteropHelper(this).EnsureHandle();
        // WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW
        int style=Native.GetWindowLong(H,-20);
        Native.SetWindowLong(H,-20,style|0x080000A0);
        if ((Native.GetWindowLong(H,-20)&0x080000A0)!=0x080000A0)
            throw new InvalidOperationException("无法启用鼠标穿透。");
        double dpi=HwndSource.FromHwnd(H).CompositionTarget.TransformToDevice.M11;
        // Allow room for the largest dot, outline and sampling ring at full sprint.
        int width=(int)Math.Ceiling(Math.Max(rect.Height*.125,rect.Height*.084+18*dpi));
        int x=right ? rect.Right-width : rect.Left;
        Width=width/dpi; Height=rect.Height/dpi;
        Left=x/dpi; Top=rect.Top/dpi;
        Scale=Height/1080;
        Row=new Dots(Width,Height);
        Content=Row;
    }
    public void Raise() { Native.SetWindowPos(H,new IntPtr(-1),0,0,0,0,0x13); }
    public void Move(Vector delta,double alpha,bool phone=false,double amp=16) {
        Row.Position(delta,phone,isRight,Scale,amp,alpha,false);
    }
}
class PanelApp {
    public Window Ui;
    Canvas scene;
    Dots[] mini = new Dots[2];
    Edge[] edges=new Edge[2];
    Button[] modes,sources,tones,styles;
    bool phone=true;
    int tone, generation;
    bool sampling;
    readonly Stopwatch sampleClock=Stopwatch.StartNew();
    byte[] landscapePixels;
    Slider amp,band,speed,loopRate,alpha,gain,release,diameter;
    double Travel {get{return phone?band.Value:amp.Value;}}
    int mode=0, last=1, input=0, source=0;
    bool flipY,mouseError,closing;
    readonly RawMouse raw=new RawMouse();
    readonly MouseLook look=new MouseLook();
    bool Listening {get{return !closing && mode!=0 && (enabled || Ui.IsActive);}}
    bool MouseActive {get{return Listening && source!=2;}}
    Screen monitor=Screen.PrimaryScreen;
    Movement movement=new Movement();
    DispatcherTimer timer=new DispatcherTimer(DispatcherPriority.Normal);
    Stopwatch frame=Stopwatch.StartNew();
    bool enabled,showKey,modeKey;
    IntPtr handle;
    int ticks;
    T Find<T>(string name) where T:class {return (T)Ui.FindName(name);}
    Button Btn(string n) {return Find<Button>(n);}
    TextBlock Label(string n) {return Find<TextBlock>(n);}
    public static SolidColorBrush Ink(string color) {return new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));}
    public PanelApp() {
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Panel.xaml")) {
            Ui=(Window)XamlReader.Load(stream);
        }
        Ui.MaxHeight=SystemParameters.WorkArea.Height-8;
        Ui.MaxWidth=SystemParameters.WorkArea.Width;
        Ui.PreviewKeyDown+=delegate(object sender, KeyEventArgs e) {
            if (mode!=0 && source!=1 && input!=2 && (e.Key==Key.Left || e.Key==Key.Right || e.Key==Key.Up || e.Key==Key.Down))
                e.Handled=true;
        };
        scene=Find<Canvas>("Scene");
        var landscape=new Landscape();
        scene.Children.Add(landscape);
        landscape.Loaded+=delegate{
            var image=new RenderTargetBitmap(574,146,96,96,PixelFormats.Pbgra32);
            var drawing=new DrawingVisual();
            using(var dc=drawing.RenderOpen())
                dc.DrawRectangle(new VisualBrush(landscape),null,new Rect(0,0,574,146));
            image.Render(drawing);
            landscapePixels=new byte[574*146*4];
            image.CopyPixels(landscapePixels,574*4,0);
            PreviewTone();
        };
        for(int i=0;i<2;i++) {
            mini[i]=new Dots(48,146);
            Canvas.SetLeft(mini[i],526*i);
            scene.Children.Add(mini[i]);
        }
        amp=Find<Slider>("Amp"); speed=Find<Slider>("Speed"); alpha=Find<Slider>("Alpha");
        gain=Find<Slider>("Gain"); release=Find<Slider>("Release");
        diameter=Find<Slider>("Diameter");
        band=Find<Slider>("Band");
        loopRate=Find<Slider>("LoopRate");
        loopRate.ValueChanged+=delegate{UpdateSpeedText();};
        loopRate.PreviewMouseWheel+=delegate(object sender,MouseWheelEventArgs e){
            double next=loopRate.Value+loopRate.SmallChange*e.Delta/120.0;
            loopRate.Value=Math.Max(loopRate.Minimum,Math.Min(loopRate.Maximum,next));
            e.Handled=true;
        };
        band.ValueChanged+=delegate{generation++;Update();};
        diameter.ValueChanged+=delegate{generation++;Update();};
        gain.ValueChanged+=delegate{Update();};
        release.ValueChanged+=delegate{Update();};
        amp.ValueChanged+=delegate{Update();};
        speed.ValueChanged+=delegate{UpdateSpeedText();};
        alpha.ValueChanged+=delegate{Update();};
        modes=new Button[]{Btn("Fixed"),Btn("Follow"),Btn("Reverse")};
        for(int i=0;i<3;i++) {int j=i; modes[i].Click+=delegate{Select(j);};}
        sources=new Button[]{Btn("Both"),Btn("MouseOnly"),Btn("KeysOnly")};
        for(int i=0;i<3;i++) {int j=i;sources[i].Click+=delegate{source=j;Select(mode);};}
        tones=new Button[]{Btn("AutoTone"),Btn("LightTone"),Btn("DarkTone")};
        for(int i=0;i<3;i++){int j=i;tones[i].Click+=delegate{SetTone(j);};}
        SetTone(0);
        Btn("Flip").Click+=delegate{flipY=!flipY;Select(mode);};
        Btn("Input").Click+=delegate{input=(input+1)%3; Update();};
        Btn("Monitor").Click+=delegate{
            Screen[] all=Screen.AllScreens;
            monitor=all[(Array.IndexOf(all,monitor)+1)%all.Length];
            if(enabled) SetEdges(true);
            Update();
        };
        Btn("Toggle").Click+=delegate{SetEdges(!enabled);};
        timer.Interval=TimeSpan.FromMilliseconds(16);
        timer.Tick+=delegate{ Tick(); };
        Ui.SourceInitialized+=delegate{
            handle=new WindowInteropHelper(Ui).Handle;
            HwndSource.FromHwnd(handle).AddHook(Messages);
            showKey=Native.RegisterHotKey(handle,11,0x4003,0x77);
            modeKey=Native.RegisterHotKey(handle,12,0x4003,0x78);
            Label("ShowKey").Text=showKey?"Ctrl + Alt + F8     显示 / 隐藏侧点":"显示快捷键被占用，请用右侧按钮";
            Label("ModeKey").Text=modeKey?"Ctrl + Alt + F9     固定 / 上次联动模式":"切换快捷键被占用，请在面板切换";
            RefreshInput();
            timer.Start();
        };
        Ui.Activated+=delegate{RefreshInput();};
        Ui.Deactivated+=delegate{RefreshInput();};
        Ui.Closing+=delegate{closing=true;raw.Listen(handle,false);};
        Ui.Closed+=delegate{
            timer.Stop();
            CloseEdges();
            if(showKey)Native.UnregisterHotKey(handle,11);
            if(modeKey)Native.UnregisterHotKey(handle,12);
        };
        styles=new Button[]{Btn("Phone"),Btn("Classic")};
        styles[0].Click+=delegate{Style(true);};
        styles[1].Click+=delegate{Style(false);};
        Style(true);
    }
    IntPtr Messages(IntPtr hwnd,int msg,IntPtr w,IntPtr l,ref bool handled) {
        // Let DefWindowProc perform the foreground WM_INPUT cleanup.
        if(msg==0xFF && MouseActive)raw.Read(l);
        if(msg==0x312) {
            if(w.ToInt32()==11) SetEdges(!enabled);
            if(w.ToInt32()==12) Select(mode==0?last:0);
            handled=true;
        }
        if(msg==0x7e) Ui.Dispatcher.BeginInvoke(new Action(delegate{
            SetEdges(false); monitor=Screen.PrimaryScreen; Update();
        }));
        return IntPtr.Zero;
    }
    static void Highlight(Button[] items,int index) {
        for(int i=0;i<items.Length;i++){
            items[i].Background=Ink(i==index?"#284B4A":"#223140");
            items[i].Foreground=Ink(i==index?"#83F4D9":"#D1DBE5");
            items[i].FontWeight=i==index?FontWeights.Bold:FontWeights.Normal;
        }
    }
    void Style(bool mobile){
        phone=mobile;
        Highlight(styles,mobile?0:1);
        Select(1);
        SetTone(tone);
    }
    void SetTone(int value) {
        generation++;tone=value;
        Highlight(tones,tone);
        foreach(var d in mini)d.SetTone(tone);
        foreach(var edge in edges)if(edge!=null)edge.Row.SetTone(tone);
        PreviewTone();
        if(enabled && tone==0)SampleEdges();
    }
    int PreviewPixel(int x,int y) {
        int p=4*(Math.Max(0,Math.Min(145,y))*574+Math.Max(0,Math.Min(573,x)));
        return Contrast.Luma(landscapePixels[p+2],landscapePixels[p+1],landscapePixels[p]);
    }
    void PreviewTone() {
        if(tone!=0 || landscapePixels==null || Ui.WindowState==WindowState.Minimized)return;
        for(int side=0;side<2;side++)mini[side].PreviewTone(PreviewPixel,526*side);
    }
    void SampleEdges() {
        if(sampling || !enabled || tone!=0 || closing)return;
        var left=edges[0].Row.Location();
        var right=edges[1].Row.Location();
        int request=generation;
        sampling=true;
        System.Threading.ThreadPool.QueueUserWorkItem(delegate{
            int[] a=left.Read(), b=right.Read();
            Ui.Dispatcher.BeginInvoke(new Action(delegate{
                sampling=false;
                if(closing || !enabled || request!=generation || tone!=0)return;
                edges[0].Row.Apply(a);edges[1].Row.Apply(b);
            }));
        });
    }
    public void Select(int which) {
        mode=which;
        if(mode!=0)last=mode;
        Highlight(modes,mode);
        Highlight(sources,source);
        RefreshInput();
    }
    void RefreshInput() {
        if(closing)return;
        raw.Take(); look.Reset(); movement.Reset(); frame.Restart();
        if(handle!=IntPtr.Zero)mouseError=!raw.Listen(handle,MouseActive);
        timer.Interval=TimeSpan.FromMilliseconds(Listening?16:120);
        Update();
    }
    void UpdateSpeedText() {
        Label("SpeedText").Text=phone?loopRate.Value.ToString("0.00")+" 次/秒":speed.Value+" / 10";
    }
    public void Update() {
        string keys=new[]{"WASD + 方向键","仅方向键","仅 WASD"}[input];
        Btn("Input").Content=keys+"   ›";
        Btn("Flip").Content=flipY?"鼠标 Y 反转   ›":"鼠标 Y 正常   ›";
        Btn("Input").IsEnabled=source!=1;
        Btn("Input").Opacity=source==1?.45:1;
        foreach(string id in new[]{"Gain","Release","GainTitle","ReturnTitle","GainText","ReturnText","Flip"}){
            var control=Find<UIElement>(id);
            control.IsEnabled=source!=2;
            control.Opacity=source==2?.45:1;
        }
        var rect=monitor.Bounds;
        Btn("Monitor").Content=String.Format("{0}  ·  {1} × {2}{3}", monitor.Primary?"主屏":"屏幕 "+(Array.IndexOf(Screen.AllScreens,monitor)+1),rect.Width,rect.Height,Screen.AllScreens.Length>1?"   ›":"");
        Btn("Monitor").IsEnabled=Screen.AllScreens.Length>1;
        Label("Status").Text=enabled?"●   屏幕侧点已开启":"○   仅面板预览";
        Label("Status").Foreground=Ink(enabled?"#77E9CD":"#ADBDCD");
        Btn("Toggle").Content=enabled?"隐藏侧点":"显示侧点";
        Label("Hint").Foreground=Ink(mouseError?"#FFBE91":"#ADBDCD");
        Label("Hint").Text=mouseError?"鼠标输入切换失败，请重试或选择仅键盘。":
            mode==0?"固定模式下圆点保持静止。选择同向或反向即可恢复联动。":
            phone?(source==1?"持续移动鼠标即可循环。拖动循环速度滑块调速，滚轮微调。":"长按方向键持续循环，Shift 加速。拖动循环速度滑块调速，滚轮微调。"):
            source==2?"按键移动，松开回中。按住 Shift 可增幅加速。":
            source==1?"移动鼠标预览，移动越快偏移越大，停下后自动回中。":
            "移动鼠标或按方向键预览，停下后自动回中。按住 Shift 可为键盘移动加速。";
        Label("GainText").Text=(gain.Value/10).ToString("0.0")+" ×";
        Label("ReturnText").Text=release.Value+" ms";
        amp.Visibility=phone?Visibility.Collapsed:Visibility.Visible;
        band.Visibility=phone?Visibility.Visible:Visibility.Collapsed;
        speed.Visibility=amp.Visibility;
        loopRate.Visibility=band.Visibility;
        Label("AmpTitle").Text=phone?"循环宽度":"移动幅度";
        Label("SpeedTitle").Text=phone?"循环速度":"响应速度";
        Label("ReturnTitle").Text=phone?"鼠标缓停":"鼠标回中";
        Label("AmpText").Text=Travel+" px";
        UpdateSpeedText();
        Label("AlphaText").Text=alpha.Value+" %";
        Label("DiameterText").Text=diameter.Value+" %";
        for(int side=0;side<2;side++){
            mini[side].ResizeDot(diameter.Value/100);
            if(enabled)edges[side].Row.ResizeDot(diameter.Value/100);
        }
        Paint();
    }
    void CloseEdges() {
        generation++;
        for(int i=0;i<2;i++)if(edges[i]!=null){edges[i].Close();edges[i]=null;}
    }
    public void SetEdges(bool on) {
        CloseEdges(); enabled=false;
        if(on){
            try {
                for(int i=0;i<2;i++) {
                    edges[i]=new Edge(monitor.Bounds,i==1);
                    edges[i].Row.SetTone(tone);
                    edges[i].Move(movement.Offset,alpha.Value/100,phone,Travel);
                    edges[i].Show(); edges[i].Raise();
                }
                enabled=true;
            } catch(Exception ex) {
                CloseEdges();
                MessageBox.Show("无法显示侧点。"+ex.Message,"侧点");
            }
        }
        RefreshInput();
    }
    void Paint() {
        for(int i=0;i<2;i++){
            mini[i].Position(movement.Offset,phone,i==1,1,Travel,alpha.Value/100,true);
            if(enabled)edges[i].Move(movement.Offset,alpha.Value/100,phone,Travel);
        }
    }
    int Pressed(int letter,int arrow) {
        return ((input!=1 && Native.Down(letter)) || (input!=2 && Native.Down(arrow)))?1:0;
    }
    void Tick() {
        double elapsed=frame.Elapsed.TotalSeconds; frame.Restart();
        if(enabled && ++ticks>=65) { ticks=0; foreach(Edge edge in edges)edge.Raise(); }
        if(tone==0 && sampleClock.ElapsedMilliseconds>=110){
            sampleClock.Restart();
            PreviewTone();
            SampleEdges();
        }
        if(!Listening)return;
        int x=0,y=0;
        if(source!=1){
            x=Pressed('D',39)-Pressed('A',37);
            y=Pressed('S',40)-Pressed('W',38);
        }
        bool shift=(x!=0 || y!=0) && Native.Down(16);
        var mouse=MouseActive?look.Step(raw.Take(),elapsed,gain.Value/10,release.Value,mode,flipY):new Vector();
        AdvanceMotion(x,y,shift,mouse,elapsed);
    }
    internal void AdvanceMotion(int x,int y,bool shift,Vector mouse,double elapsed) {
        double scale=phone?1:amp.Value;
        var keyboard=Movement.Target(mode,x,y,shift,scale);
        var target=MouseLook.Combine(keyboard,mouse,scale);
        bool moved=phone?movement.AdvanceLoop(target,loopRate.Value,elapsed)
                        :movement.Step(target,speed.Value*(shift?1.35:1),elapsed);
        if(moved)Paint();
    }
}
class Program {
    [STAThread] public static void Main(){
        Application app=new Application();
        app.ShutdownMode=ShutdownMode.OnMainWindowClose;
        try { var panel=new PanelApp(); app.Run(panel.Ui); }
        catch(Exception e) {MessageBox.Show(e.GetBaseException().Message,"侧点 · 启动失败");}
    }
}
