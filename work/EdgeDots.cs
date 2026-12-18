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
    public Dots(double width,double height) {
        Width=width; Height=height; RenderTransform=Shift; IsHitTestVisible=false;
    }
    protected override void OnRender(DrawingContext dc) {
        double r=Math.Max(2.6,Height/190);
        Pen outline=new Pen(new SolidColorBrush(Color.FromArgb(180,10,18,25)),Math.Max(1,r*.28));
        for(int i=0;i<6;i++) {
            Point center=new Point(Width/2,Height*(.125+.15*i));
            dc.DrawEllipse(Brushes.White,outline,center,r,r);
        }
    }
}
class Edge : Window {
    public Dots Row;
    public double Scale;
    public IntPtr H;
    public Edge(RectI rect, bool right) {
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
        int width=(int)Math.Ceiling(rect.Height*.11);
        int x=right ? rect.Right-width : rect.Left;
        Width=width/dpi; Height=rect.Height/dpi;
        Left=x/dpi; Top=rect.Top/dpi;
        Scale=Height/1080;
        Row=new Dots(Width,Height);
        Content=Row;
    }
    public void Raise() { Native.SetWindowPos(H,new IntPtr(-1),0,0,0,0,0x13); }
    public void Move(Vector delta,double alpha) {
        Row.Shift.X=delta.X*Scale; Row.Shift.Y=delta.Y*Scale; Row.Opacity=alpha;
    }
}
class PanelApp {
    public Window Ui;
    Canvas scene;
    Dots[] mini = new Dots[2];
    Edge[] edges=new Edge[2];
    Button[] modes,sources;
    Slider amp,speed,alpha,gain,release;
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
        scene.Children.Add(new Landscape());
        for(int i=0;i<2;i++) {
            mini[i]=new Dots(48,146);
            Canvas.SetLeft(mini[i],526*i);
            scene.Children.Add(mini[i]);
        }
        amp=Find<Slider>("Amp"); speed=Find<Slider>("Speed"); alpha=Find<Slider>("Alpha");
        gain=Find<Slider>("Gain"); release=Find<Slider>("Release");
        gain.ValueChanged+=delegate{Update();};
        release.ValueChanged+=delegate{Update();};
        amp.ValueChanged+=delegate{Update();};
        speed.ValueChanged+=delegate{Update();};
        alpha.ValueChanged+=delegate{Update();};
        modes=new Button[]{Btn("Fixed"),Btn("Follow"),Btn("Reverse")};
        for(int i=0;i<3;i++) {int j=i; modes[i].Click+=delegate{Select(j);};}
        sources=new Button[]{Btn("Both"),Btn("MouseOnly"),Btn("KeysOnly")};
        for(int i=0;i<3;i++) {int j=i;sources[i].Click+=delegate{source=j;Select(mode);};}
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
        Select(1);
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
        for(int i=0;i<3;i++){
            items[i].Background=Ink(i==index?"#284B4A":"#223140");
            items[i].Foreground=Ink(i==index?"#83F4D9":"#D1DBE5");
            items[i].FontWeight=i==index?FontWeights.Bold:FontWeights.Normal;
        }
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
        raw.Take(); look.Reset(); movement.Offset=new Vector(); frame.Restart();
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
            source==2?"按键移动，松开回中。按住 Shift 可增幅加速。":
            source==1?"移动鼠标预览，移动越快偏移越大，停下后自动回中。":
            "移动鼠标或按方向键预览，停下后自动回中。按住 Shift 可为键盘移动加速。";
        Label("GainText").Text=(gain.Value/10).ToString("0.0")+" ×";
        Label("ReturnText").Text=release.Value+" ms";
        Label("AmpText").Text=amp.Value+" px";
        Label("SpeedText").Text=speed.Value+" / 10";
        Label("AlphaText").Text=alpha.Value+" %";
        Paint();
    }
    void CloseEdges() {
        for(int i=0;i<2;i++)if(edges[i]!=null){edges[i].Close();edges[i]=null;}
    }
    public void SetEdges(bool on) {
        CloseEdges(); enabled=false;
        if(on){
            try {
                for(int i=0;i<2;i++) {
                    edges[i]=new Edge(monitor.Bounds,i==1);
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
            mini[i].Shift.X=movement.Offset.X*.39;
            mini[i].Shift.Y=movement.Offset.Y*.31;
            mini[i].Opacity=alpha.Value/100;
            if(enabled)edges[i].Move(movement.Offset,alpha.Value/100);
        }
    }
    int Pressed(int letter,int arrow) {
        return ((input!=1 && Native.Down(letter)) || (input!=2 && Native.Down(arrow)))?1:0;
    }
    void Tick() {
        double elapsed=frame.Elapsed.TotalSeconds; frame.Restart();
        if(enabled && ++ticks>=65) { ticks=0; foreach(Edge edge in edges)edge.Raise(); }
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
        if(movement.Step(target,speed.Value*(shift?1.35:1),elapsed)) Paint();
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
