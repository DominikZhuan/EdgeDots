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
    Vector baseline;
    public void Reset() {baseline=Offset=new Vector();}
    public bool Advance(Vector input,double amp,double rate,double seconds,bool phone) {
        if(!phone)return Step(input,rate,seconds);
        // The input estimates velocity. A short-lived difference from its running
        // mean models start, braking and turning, even when a key stays down.
        if(seconds>.25)baseline=input;
        Vector change=input-baseline;
        baseline+=change*(1-Math.Exp(-seconds/.36));
        Vector target=MouseLook.Limit(change*1.32,amp*1.4);
        if(target.LengthSquared<.0025)target=new Vector();
        return Step(target,rate,seconds);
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
    public readonly TranslateTransform Shift=new TranslateTransform();
    readonly bool[] dark=new bool[6];
    readonly Contrast[] filters=new Contrast[6];
    static readonly Brush charcoal=new SolidColorBrush(Color.FromRgb(9,15,21));
    double factor=1,weight=1;
    bool phone;
    public int Count {get{return phone?5:6;}}
    public double Level(int i){return phone?.10+i*.20:.125+i*.15;}
    internal double Radius {get{return Math.Max(2.6,Height/190)*factor*weight;}}
    public void Position(Vector delta,bool mobile,bool right,double scale,double amp,double alpha,bool preview) {
        double bias=mobile?Math.Max(-1,Math.Min(1,delta.X/Math.Max(1,amp)))*(right?1:-1):0;
        double next=1+(bias>=0?.16:.62)*bias;
        if(mobile!=phone || Math.Abs(next-weight)>.003 || (bias==0 && weight!=1)){
            phone=mobile;weight=next;InvalidateVisual();
        }
        Opacity=alpha*(1+.46*Math.Min(0,bias));
        Shift.X=delta.X*(preview?.34:scale);
        Shift.Y=delta.Y*(preview?(mobile?.155:.28):scale*(mobile?1.8:1));
    }
    public void ResizeDot(double scale) {
        if(factor==scale)return;
        factor=scale;
        InvalidateVisual();
    }
    public void SetTone(int tone){
        for(int i=0;i<6;i++){filters[i]=new Contrast();dark[i]=tone==2;}
        InvalidateVisual();
    }
    public void Apply(int[] levels) {
        if(levels==null || levels.Length!=Count)return;
        bool changed=false;
        for(int i=0;i<Count;i++) {
            bool next=filters[i].Choose(levels[i]);
            if(next!=dark[i]){changed=true;dark[i]=next;}
        }
        if(changed)InvalidateVisual();
    }
    public DotColumn Location() {
        Point start=PointToScreen(new Point(Width/2,Height*Level(0)));
        Point end=PointToScreen(new Point(Width/2,Height*Level(Count-1)));
        int gap=(int)Math.Ceiling((Radius*1.4+1)*(end.Y-start.Y)/((Level(Count-1)-Level(0))*Height));
        return new DotColumn((int)Math.Round(start.X),(int)Math.Round(start.Y),(int)Math.Round(end.Y),gap,Count);
    }
    public Dots(double width,double height) {
        Width=width; Height=height; RenderTransform=Shift; IsHitTestVisible=false;
        SetTone(0);
    }
    protected override void OnRender(DrawingContext dc) {
        double r=Radius;
        Pen blackEdge=new Pen(charcoal,Math.Max(1,r*.28));
        Pen whiteEdge=new Pen(Brushes.White,Math.Max(1,r*.28));
        for(int i=0;i<Count;i++) {
            Point center=new Point(Width/2,Height*Level(i));
            dc.DrawEllipse(dark[i]?charcoal:Brushes.White,dark[i]?whiteEdge:blackEdge,center,r,r);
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
    Slider amp,speed,alpha,gain,release,diameter;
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
        diameter.ValueChanged+=delegate{generation++;Update();};
        gain.ValueChanged+=delegate{Update();};
        release.ValueChanged+=delegate{Update();};
        amp.ValueChanged+=delegate{Update();};
        speed.ValueChanged+=delegate{Update();};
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
        Select(mobile?2:1);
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
        for(int side=0;side<2;side++){
            int[] values=new int[mini[side].Count];
            int x=(int)Math.Round(24+526*side+mini[side].Shift.X);
            for(int i=0;i<values.Length;i++){
                int y=(int)Math.Round(146*mini[side].Level(i)+mini[side].Shift.Y);
                values[i]=Contrast.Ring(PreviewPixel,x,y,(int)Math.Ceiling(mini[side].Radius*1.4));
            }
            mini[side].Apply(values);
        }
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
            phone?(source==1?"移动鼠标观察两侧圆点的大小变化，停下时短暂反向偏移。":"起步偏移，匀速回中，松开时反向轻移。转向时两侧大小变化，Shift 加速。"):
            source==2?"按键移动，松开回中。按住 Shift 可增幅加速。":
            source==1?"移动鼠标预览，移动越快偏移越大，停下后自动回中。":
            "移动鼠标或按方向键预览，停下后自动回中。按住 Shift 可为键盘移动加速。";
        Label("GainText").Text=(gain.Value/10).ToString("0.0")+" ×";
        Label("ReturnText").Text=release.Value+" ms";
        Label("AmpText").Text=amp.Value+" px";
        Label("SpeedText").Text=speed.Value+" / 10";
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
                    edges[i].Move(movement.Offset,alpha.Value/100);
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
            mini[i].Position(movement.Offset,phone,i==1,1,amp.Value,alpha.Value/100,true);
            if(enabled)edges[i].Move(movement.Offset,alpha.Value/100,phone,amp.Value);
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
        var keyboard=Movement.Target(mode,x,y,shift,amp.Value);
        var mouse=MouseActive?look.Step(raw.Take(),elapsed,gain.Value/10,release.Value,mode,flipY):new Vector();
        var target=MouseLook.Combine(keyboard,mouse,amp.Value);
        if(movement.Advance(target,amp.Value,speed.Value*(shift?1.35:1),elapsed,phone)) Paint();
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
