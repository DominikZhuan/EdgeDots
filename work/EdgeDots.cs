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
    public double Handoff {get; private set;}
    public void Reset() {velocity=Offset=new Vector();Handoff=0;}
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
        // Settle the horizontal handoff independently when vertical input continues.
        // Finish the subpixel tail at the same endpoint instead of recentering.
        double previous=Handoff;
        if(target.X==0 && Math.Abs(velocity.X)<.08){
            step.X+=velocity.X*tau;
            velocity.X=0;
            Handoff=Math.Max(0,Handoff-seconds/.14);
        } else Handoff=Math.Min(1,Handoff+seconds/.06);
        if(velocity.LengthSquared<.000001 && target.LengthSquared==0)velocity=new Vector();
        if(step.LengthSquared==0 && previous==Handoff)return false;
        Offset=new Vector(Wrap(Offset.X+step.X,2),Wrap(Offset.Y+step.Y,6));
        return true;
    }
    public static Vector Target(int mode,int dx,int dy,bool shift) {
        if(mode==0 || (dx==0 && dy==0)) return new Vector();
        Vector v=new Vector(dx,dy);
        v.Normalize();
        return v * (mode==1 ? 1 : -1) * (shift ? 1.4 : 1);
    }
}
enum DotTone { Inverse, Auto, Light, Dark }
class Dots : FrameworkElement {
    const int Rows=6,Columns=3,Slots=Rows*Columns;
    // The middle pass fits between two successive main passes. Both travel
    // the entire band, with a short single-column interval at the seam.
    const double MainHalfCycle=.70,MiddleHalfCycle=.48;
    readonly bool[] dark=new bool[Slots];
    readonly Contrast[] filters=new Contrast[Slots];
    internal readonly Point[] centers=new Point[Slots];
    internal readonly double[] weights=new double[Slots];
    readonly double[] positions=new double[Columns], columnWeights=new double[Columns];
    int restingColumn;
    double previousHandoff,band;
    static readonly Brush charcoal=new SolidColorBrush(Color.FromRgb(9,15,21));
    internal DotTone Tone {get; private set;}
    Brush inverse;
    double factor=1;
    internal double Radius {get{return Math.Max(2.6,Height/190)*factor;}}
    static double Fade(double d,double edge,double overlap) {
        double f=Math.Max(0,Math.Min(1,(edge+overlap-Math.Abs(d))/(2*overlap)));
        return f*f*(3-2*f);
    }
    static double HorizontalWeight(double position) {
        // The renderer takes sqrt(weight) for both diameter and opacity.
        // Each column peaks only at the center, even if it is the only one.
        if(Math.Abs(position)>=1)return 0;
        double scale=Math.Cos(position*Math.PI/2);
        return scale*scale;
    }
    void Place(int slot,double x,double y,double amount) {
        if(weights[slot]==0 && amount>0)filters[slot].Reset();
        weights[slot]=amount;
        centers[slot]=new Point(x,y);
    }
    public void Position(Vector delta,double bandWidth,double alpha,bool preview=false,double handoff=1) {
        Opacity=alpha;
        band=preview?bandWidth*.4:bandWidth*Height/1080;
        double pitch=preview?.16:.184;
        // Map all paths to the same spatial gradient, from -1 to +1.
        // Normalizing the sum would keep a lone dot at full size as it moves.
        positions[0]=Movement.Wrap(delta.X,2)/MainHalfCycle;
        positions[1]=Movement.Wrap(delta.X+1,2)/MainHalfCycle;
        positions[2]=Movement.Wrap(delta.X+.5,1)/MiddleHalfCycle;
        for(int col=0;col<Columns;col++)columnWeights[col]=HorizontalWeight(positions[col]);
        // When horizontal motion ends, leave just the strongest column in place.
        // Keep its identity through the fade so it doesn't jump on a reversal.
        if(handoff<=previousHandoff || columnWeights[restingColumn]==0){
            restingColumn=columnWeights[0]>=columnWeights[1]?0:1;
            if(columnWeights[2]>columnWeights[restingColumn])restingColumn=2;
        }
        previousHandoff=handoff;
        for(int col=0;col<Columns;col++){
            double weight=columnWeights[col]*handoff+(col==restingColumn?1-handoff:0);
            double x=Width/2+band*positions[col]/2;
            for(int row=0;row<Rows;row++){
                double y=Movement.Wrap(delta.Y+row-2,Rows);
                Place(col*Rows+row,x,Height*(.5+pitch*y),weight*Fade(y,2.5,.10));
            }
        }
        InvalidateVisual();
    }
    public void ResizeDot(double scale) {
        if(factor==scale)return;
        factor=scale;
        InvalidateVisual();
    }
    public void SetTone(DotTone tone,Brush fill=null){
        Tone=tone;
        inverse=tone==DotTone.Inverse?fill:null;
        for(int i=0;i<Slots;i++){filters[i]=new Contrast();dark[i]=tone==DotTone.Dark;}
        InvalidateVisual();
    }
    public void ShowInverse(Brush fill) {
        if(Tone!=DotTone.Inverse || inverse==fill)return;
        inverse=fill;
        InvalidateVisual();
    }
    public void Apply(int[] levels) {
        if(Tone!=DotTone.Auto || levels==null || levels.Length>weights.Length)return;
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
        int[] values=new int[Slots];
        for(int i=0;i<Slots;i++){
            values[i]=weights[i]<=0?-1:Contrast.Ring(read,xOffset+(int)Math.Round(centers[i].X),
                (int)Math.Round(centers[i].Y),(int)Math.Ceiling(Radius*1.4));
        }
        Apply(values);
    }
    public Dots(double width,double height) {
        Width=width; Height=height; IsHitTestVisible=false;
        RenderOptions.SetBitmapScalingMode(this,BitmapScalingMode.NearestNeighbor);
        SetTone(DotTone.Auto);
        Position(new Vector(),96,1,false,0);
    }
    protected override void OnRender(DrawingContext dc) {
        if(Tone==DotTone.Inverse && inverse==null)return;
        // Use a constant peak radius throughout the pass, even in a narrow band.
        // A cap based on neighboring sizes can cancel out the gradient.
        double r=Radius+(Math.Min(Radius,band*.20)-Radius)*previousHandoff;
        double lastScale=-1;
        Pen blackEdge=null,whiteEdge=null;
        for(int i=0;i<Slots;i++) {
            if(weights[i]<.0001)continue;
            double s=Math.Sqrt(weights[i]);
            if(s!=lastScale){
                // Scale the outlines with the dot, without scaling its inverse texture.
                blackEdge=new Pen(charcoal,s*Math.Max(1,r*(inverse!=null?.14:.28)));
                whiteEdge=new Pen(Brushes.White,s*Math.Max(1,r*.28));
                lastScale=s;
            }
            if(s<1)dc.PushOpacity(s);
            dc.DrawEllipse(inverse??(dark[i]?charcoal:Brushes.White),dark[i]?whiteEdge:blackEdge,centers[i],r*s,r*s);
            if(s<1)dc.Pop();
        }
    }
}
class Edge : Window {
    public Dots Row;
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
        // Allow room for the largest dot, outline and sampling ring at full band width.
        int width=(int)Math.Ceiling(120*rect.Height/1080.0+Math.Max(rect.Height*.034,18*dpi));
        int x=right ? rect.Right-width : rect.Left;
        Width=width/dpi; Height=rect.Height/dpi;
        Left=x/dpi; Top=rect.Top/dpi;
        Row=new Dots(Width,Height);
        Content=Row;
    }
    public void Raise() { Native.SetWindowPos(H,new IntPtr(-1),0,0,0,0,0x13); }
}
class PanelApp {
    enum Source { Both,MouseOnly,KeysOnly,PadOnly,AllInputs }
    public Window Ui;
    Canvas scene;
    Dots[] mini = new Dots[2];
    Edge[] edges=new Edge[2];
    Button[] modes,sources,tones;
    DotTone tone;
    int generation;
    bool sampling,contrastFallback;
    InverseStrip[] strips;
    BitmapSource inverseLandscape;
    readonly Stopwatch sampleClock=Stopwatch.StartNew();
    byte[] landscapePixels;
    Slider band,loopRate,alpha,gain,release,diameter,padGain,deadZone;
    int mode=0, last=1, input=0, sticks=0;
    Source source=Source.Both;
    StickAxes axes=StickAxes.Auto;
    bool flipPad;
    bool flipY,mouseError,closing;
    readonly RawMouse raw=new RawMouse();
    readonly GamepadInput gamepad;
    readonly Stopwatch padClock=Stopwatch.StartNew();
    readonly MouseLook look=new MouseLook();
    GamepadState padState=GamepadState.None;
    bool Listening {get{return !closing && mode!=0 && (enabled || Ui.IsActive);}}
    bool UseKeys {get{return source==Source.Both || source==Source.KeysOnly || source==Source.AllInputs;}}
    bool UseMouse {get{return source==Source.Both || source==Source.MouseOnly || source==Source.AllInputs;}}
    bool UsePad {get{return source==Source.PadOnly || source==Source.AllInputs;}}
    bool MouseActive {get{return Listening && UseMouse;}}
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
    public PanelApp():this(new GamepadInput()){}
    internal PanelApp(GamepadInput controller) {
        gamepad=controller;
        var assembly=Assembly.GetExecutingAssembly();
        using(var stream=assembly.GetManifestResourceStream("Panel.xaml")) {
            Ui=(Window)XamlReader.Load(stream);
        }
        // Keep the ICO decoder attached so WPF can select native small and
        // large window icons independently. The panel uses the largest frame.
        using(var stream=assembly.GetManifestResourceStream("EdgeDots.ico")){
            var icons=new IconBitmapDecoder(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
            BitmapFrame largest=icons.Frames[0];
            foreach(var frameIcon in icons.Frames)
                if(frameIcon.PixelWidth>largest.PixelWidth)largest=frameIcon;
            Ui.Icon=largest;
        }
        Ui.MaxHeight=SystemParameters.WorkArea.Height-8;
        Ui.MaxWidth=SystemParameters.WorkArea.Width;
        Ui.PreviewKeyDown+=delegate(object sender, KeyEventArgs e) {
            if (mode!=0 && UseKeys && input!=2 && (e.Key==Key.Left || e.Key==Key.Right || e.Key==Key.Up || e.Key==Key.Down))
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
            inverseLandscape=InverseStrip.InvertPreview(landscapePixels,574,146);
            SetPreviewTone();
        };
        for(int i=0;i<2;i++) {
            mini[i]=new Dots(48,146);
            Canvas.SetLeft(mini[i],526*i);
            scene.Children.Add(mini[i]);
        }
        alpha=Find<Slider>("Alpha");
        gain=Find<Slider>("Gain"); release=Find<Slider>("Release");
        padGain=Find<Slider>("PadGain"); deadZone=Find<Slider>("DeadZone");
        padGain.ValueChanged+=delegate{UpdatePadControls();};
        deadZone.ValueChanged+=delegate{UpdatePadControls();};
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
        alpha.ValueChanged+=delegate{Update();};
        modes=new Button[]{Btn("Fixed"),Btn("Follow"),Btn("Reverse")};
        for(int i=0;i<3;i++) {int j=i; modes[i].Click+=delegate{Select(j);};}
        sources=new Button[Enum.GetNames(typeof(Source)).Length];
        foreach(Source option in Enum.GetValues(typeof(Source))){
            Source selected=option;
            var button=Btn(selected.ToString());
            sources[(int)selected]=button;
            button.Click+=delegate{source=selected;Select(mode);};
        }
        tones=new Button[]{Btn("InverseTone"),Btn("AutoTone"),Btn("LightTone"),Btn("DarkTone")};
        for(int i=0;i<tones.Length;i++){DotTone j=(DotTone)i;tones[i].Click+=delegate{SetTone(j);};}
        SetTone(DotTone.Inverse);
        Btn("Flip").Click+=delegate{flipY=!flipY;Select(mode);};
        Btn("PadFlip").Click+=delegate{flipPad=!flipPad;UpdatePadControls();};
        Btn("Sticks").Click+=delegate{sticks=(sticks+1)%3;UpdatePadControls();};
        Btn("Axes").Click+=delegate{axes=(StickAxes)(((int)axes+1)%3);UpdatePadControls();};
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
            Label("ModeKey").Text=modeKey?"Ctrl + Alt + F9     固定 / 恢复联动":"切换快捷键被占用，请在面板切换";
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
        for(int i=0;i<items.Length;i++){
            items[i].Background=Ink(i==index?"#284B4A":"#223140");
            items[i].Foreground=Ink(i==index?"#83F4D9":"#D1DBE5");
            items[i].FontWeight=i==index?FontWeights.Bold:FontWeights.Normal;
        }
    }
    void SetTone(DotTone value,bool fallback=false) {
        generation++;
        if(enabled && (strips!=null || value==DotTone.Inverse)){
            // Both transparent windows must be absent from the captured pixels.
            if(value==DotTone.Inverse && (!InverseStrip.Exclude(edges[0].H,true) ||
                                        !InverseStrip.Exclude(edges[1].H,true))){
                value=DotTone.Auto;
                fallback=true;
            }
            if(value!=DotTone.Inverse){
                foreach(var edge in edges)InverseStrip.Exclude(edge.H,false);
                strips=null;
            } else if(strips==null) {
                strips=new[]{new InverseStrip(edges[0].Row),new InverseStrip(edges[1].Row)};
            }
        }
        contrastFallback=fallback;
        tone=value;
        Highlight(tones,(int)tone);
        SetPreviewTone();
        foreach(var edge in edges)if(edge!=null)edge.Row.SetTone(tone);
        UpdateHint();
        UpdateTimer();
        if(enabled)SampleEdges();
    }
    void SetPreviewTone() {
        for(int i=0;i<2;i++){
            var fill=tone==DotTone.Inverse && inverseLandscape!=null?
                InverseStrip.BrushFor(inverseLandscape,new Rect(-526*i,0,574,146)):null;
            mini[i].SetTone(tone,fill);
        }
        PreviewTone();
    }
    int PreviewPixel(int x,int y) {
        int p=4*(Math.Max(0,Math.Min(145,y))*574+Math.Max(0,Math.Min(573,x)));
        return Contrast.Luma(landscapePixels[p+2],landscapePixels[p+1],landscapePixels[p]);
    }
    void PreviewTone() {
        if(tone!=DotTone.Auto || landscapePixels==null || Ui.WindowState==WindowState.Minimized)return;
        for(int side=0;side<2;side++)mini[side].PreviewTone(PreviewPixel,526*side);
    }
    void SampleEdges() {
        if(sampling || !enabled || closing || (tone!=DotTone.Auto && tone!=DotTone.Inverse))return;
        var pair=strips;
        var left=pair==null?edges[0].Row.Location():null;
        var right=pair==null?edges[1].Row.Location():null;
        int request=generation;
        sampling=true;
        System.Threading.ThreadPool.QueueUserWorkItem(delegate{
            int[] a=null,b=null;
            bool ok=true;
            if(pair!=null)ok=pair[0].Read() && pair[1].Read();
            else {a=left.Read();b=right.Read();}
            Ui.Dispatcher.BeginInvoke(new Action(delegate{
                sampling=false;
                if(closing || !enabled || request!=generation)return;
                if(!ok){SetTone(DotTone.Auto,true);return;}
                if(pair==null){edges[0].Row.Apply(a);edges[1].Row.Apply(b);return;}
                for(int i=0;i<2;i++){
                    pair[i].Present();
                    edges[i].Row.ShowInverse(pair[i].Fill);
                }
            }));
        });
    }
    public void Select(int which) {
        mode=which;
        if(mode!=0)last=mode;
        Highlight(modes,mode);
        Highlight(sources,(int)source);
        RefreshInput();
    }
    void RefreshInput() {
        if(closing)return;
        raw.Take(); look.Reset(); movement.Reset(); frame.Restart();
        gamepad.Reset();
        padState=GamepadState.None;
        if(handle!=IntPtr.Zero)mouseError=!raw.Listen(handle,MouseActive);
        UpdateTimer();
        Update();
    }
    void UpdateTimer() {
        timer.Interval=TimeSpan.FromMilliseconds(Listening?16:enabled && tone==DotTone.Inverse?33:120);
    }
    void UpdateSpeedText() {
        Label("SpeedText").Text=loopRate.Value.ToString("0.00")+" 次/秒";
    }
    void UpdateHint() {
        Label("Hint").Foreground=Ink(mouseError || contrastFallback?"#FFBE91":"#ADBDCD");
        Label("Hint").Text=mouseError?"鼠标输入切换失败，可重新选择输入来源。":
            contrastFallback?"当前无法读取圆点下方的画面，已切回自动对比。点击「画面反色」重试。":
            mode==0?"圆点已固定。选择同向或反向即可恢复联动。":
            UsePad&&padState.Connected?"已连接 "+padState.Name+"。推得越远，圆点移动越快。":
            UsePad?"等待手柄连接。面板在前台或显示侧点时自动检测，无需选择品牌。":
            source==Source.MouseOnly?"持续移动鼠标即可循环。拖动速度滑块调速，滚轮微调。":
            "按住移动键持续循环，Shift 加速。拖动速度滑块调速，滚轮微调。";
    }
    void UpdatePadControls(){
        Label("DeadText").Text=deadZone.Value+" %";
        Label("PadGainText").Text=(padGain.Value/10).ToString("0.0")+" ×";
        Btn("Sticks").Content=new[]{"双摇杆","仅左摇杆","仅右摇杆"}[sticks]+"   ›";
        Btn("PadFlip").Content=flipPad?"右杆 Y 反转   ›":"右杆 Y 正常   ›";
        bool generic=padState.Generic;
        Btn("Axes").Content=generic?"右杆轴 "+new[]{"自动","Z / R","U / V"}[(int)axes]+"   ›":
            padState.Connected?"XInput 标准轴":"右杆轴 自动";
        Btn("Axes").IsEnabled=generic && sticks!=1;
        Btn("Axes").Opacity=Btn("Axes").IsEnabled?1:.55;
        foreach(string id in new[]{"PadFlip","PadGain","PadGainText","PadGainTitle"}){
            var control=Find<UIElement>(id);
            control.IsEnabled=sticks!=1;
            control.Opacity=sticks==1?.45:1;
        }
    }
    public void Update() {
        string keys=new[]{"WASD + 方向键","仅方向键","仅 WASD"}[input];
        Btn("Input").Content=keys+"   ›";
        Btn("Flip").Content=flipY?"鼠标 Y 反转   ›":"鼠标 Y 正常   ›";
        Btn("Input").IsEnabled=UseKeys;
        Btn("Input").Opacity=UseKeys?1:.45;
        foreach(string id in new[]{"Gain","Release","GainTitle","ReturnTitle","GainText","ReturnText","Flip"}){
            var control=Find<UIElement>(id);
            control.IsEnabled=UseMouse;
            control.Opacity=UseMouse?1:.45;
            if(id!="Flip")control.Visibility=source==Source.PadOnly?Visibility.Collapsed:Visibility.Visible;
        }
        Find<Grid>("PadControls").Visibility=UsePad?Visibility.Visible:Visibility.Collapsed;
        UpdatePadControls();
        var rect=monitor.Bounds;
        Btn("Monitor").Content=String.Format("{0}  ·  {1} × {2}{3}", monitor.Primary?"主屏":"屏幕 "+(Array.IndexOf(Screen.AllScreens,monitor)+1),rect.Width,rect.Height,Screen.AllScreens.Length>1?"   ›":"");
        Btn("Monitor").IsEnabled=Screen.AllScreens.Length>1;
        Label("Status").Text=enabled?"●   屏幕侧点已开启":"○   仅面板预览";
        Label("Status").Foreground=Ink(enabled?"#77E9CD":"#ADBDCD");
        Btn("Toggle").Content=enabled?"隐藏侧点":"显示侧点";
        UpdateHint();
        Label("GainText").Text=(gain.Value/10).ToString("0.0")+" ×";
        Label("ReturnText").Text=release.Value+" ms";
        Label("BandText").Text=band.Value+" px";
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
        strips=null;
        for(int i=0;i<2;i++)if(edges[i]!=null){edges[i].Close();edges[i]=null;}
    }
    public void SetEdges(bool on) {
        CloseEdges(); enabled=false;
        if(on){
            try {
                for(int i=0;i<2;i++) {
                    edges[i]=new Edge(monitor.Bounds,i==1);
                    edges[i].Row.SetTone(tone);
                    edges[i].Row.Position(movement.Offset,band.Value,alpha.Value/100,false,movement.Handoff);
                    edges[i].Show(); edges[i].Raise();
                }
                enabled=true;
                SetTone(tone);
            } catch(Exception ex) {
                CloseEdges();enabled=false;
                MessageBox.Show("无法显示侧点。"+ex.Message,"侧点");
            }
        }
        RefreshInput();
    }
    void Paint() {
        for(int i=0;i<2;i++){
            mini[i].Position(movement.Offset,band.Value,alpha.Value/100,true,movement.Handoff);
            if(enabled)edges[i].Row.Position(movement.Offset,band.Value,alpha.Value/100,false,movement.Handoff);
        }
    }
    int Pressed(int letter,int arrow) {
        return ((input!=1 && Native.Down(letter)) || (input!=2 && Native.Down(arrow)))?1:0;
    }
    void Tick() {
        double elapsed=frame.Elapsed.TotalSeconds; frame.Restart();
        if(enabled && ++ticks>=65) { ticks=0; foreach(Edge edge in edges)edge.Raise(); }
        if((tone==DotTone.Auto || (tone==DotTone.Inverse && enabled)) &&
            sampleClock.ElapsedMilliseconds>=(tone==DotTone.Inverse?30:110)){
            sampleClock.Restart();
            PreviewTone();
            SampleEdges();
        }
        if(!Listening)return;
        int x=0,y=0;
        if(UseKeys){
            x=Pressed('D',39)-Pressed('A',37);
            y=Pressed('S',40)-Pressed('W',38);
        }
        bool shift=(x!=0 || y!=0) && Native.Down(16);
        var mouse=MouseActive?look.Step(raw.Take(),elapsed,gain.Value/10,release.Value,mode,flipY):new Vector();
        AdvanceMotion(x,y,shift,mouse,elapsed);
    }
    internal void AdvanceMotion(int x,int y,bool shift,Vector mouse,double elapsed) {
        if(mode==0)return;
        var keyboard=UseKeys?Movement.Target(mode,x,y,shift):new Vector();
        var controller=new Vector();
        if(UsePad){
            var pad=gamepad.Read(padClock.ElapsedMilliseconds,deadZone.Value/100,axes);
            if(pad.Name!=padState.Name || pad.Connected!=padState.Connected){
                padState=pad;
                UpdateHint();
                UpdatePadControls();
            }
            if(pad.Connected){
                if(flipPad)pad.Look.Y=-pad.Look.Y;
                if(sticks!=2)controller+=pad.Move;
                if(sticks!=1)controller+=pad.Look*(padGain.Value/10);
                if(mode==2)controller=-controller;
                if(pad.Boost)controller*=1.4;
            }
        }
        var target=MouseLook.Combine(keyboard,UseMouse?mouse:new Vector(),controller);
        if(movement.AdvanceLoop(target,loopRate.Value,elapsed))Paint();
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
