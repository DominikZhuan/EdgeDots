using System;
using System.Runtime.InteropServices;
using System.Windows;

enum StickAxes { Auto, ZR, UV }

struct GamepadState {
    public bool Connected, Generic, Boost;
    public Vector Move, Look;
    public string Name;
    public static GamepadState None {get{return new GamepadState();}}
}

// All directions use screen coordinates (up is negative Y).
sealed class GamepadInput {
    [StructLayout(LayoutKind.Sequential)]
    internal struct XGamepad {
        public ushort Buttons;
        public byte LeftTrigger,RightTrigger;
        public short LeftX,LeftY,RightX,RightY;
    }
    [StructLayout(LayoutKind.Sequential)]
    internal struct XState {
        public uint Packet;
        public XGamepad Gamepad;
    }
    [StructLayout(LayoutKind.Sequential)]
    internal struct JoyInfoEx {
        public uint Size,Flags,X,Y,Z,R,U,V,Buttons,ButtonNumber,Pov,Reserved1,Reserved2;
    }
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    internal struct JoyCaps {
        public ushort Mid,Pid;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] public string Name;
        public uint XMin,XMax,YMin,YMax,ZMin,ZMax;
        public uint NumButtons,PeriodMin,PeriodMax;
        public uint RMin,RMax,UMin,UMax,VMin,VMax;
        public uint Caps,MaxAxes,NumAxes,MaxButtons;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] public string RegKey;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)] public string OemVxD;
    }

    internal interface IDevices {
        bool ReadXbox(int index,out XState state);
        bool ReadJoystick(int index,out JoyInfoEx info);
        bool GetCaps(int index,out JoyCaps caps);
    }
    sealed class WindowsDevices : IDevices {
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("xinput1_4.dll",ExactSpelling=true)]
        static extern uint XInputGetState(uint index,out XState state);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("winmm.dll",ExactSpelling=true)]
        static extern uint joyGetPosEx(uint index,ref JoyInfoEx info);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("winmm.dll",ExactSpelling=true)]
        static extern uint joyGetDevCapsW(UIntPtr index,out JoyCaps caps,uint size);
        bool noXInput,noJoystick;
        public bool ReadXbox(int index,out XState state) {
            state=new XState();
            if(noXInput)return false;
            try {return XInputGetState((uint)index,out state)==0;}
            catch(DllNotFoundException){noXInput=true;}
            catch(EntryPointNotFoundException){noXInput=true;}
            return false;
        }
        public bool ReadJoystick(int index,out JoyInfoEx info) {
            // Six axes, continuous POV. Do not request generic button numbers.
            info=new JoyInfoEx {Size=(uint)Marshal.SizeOf(typeof(JoyInfoEx)),Flags=0x23f,Pov=0xffff};
            if(noJoystick)return false;
            try {return joyGetPosEx((uint)index,ref info)==0;}
            catch(DllNotFoundException){noJoystick=true;}
            catch(EntryPointNotFoundException){noJoystick=true;}
            return false;
        }
        public bool GetCaps(int index,out JoyCaps caps) {
            caps=new JoyCaps();
            try {return joyGetDevCapsW(new UIntPtr((uint)index),out caps,(uint)Marshal.SizeOf(typeof(JoyCaps)))==0;}
            catch(DllNotFoundException){noJoystick=true;}
            catch(EntryPointNotFoundException){noJoystick=true;}
            return false;
        }
    }

    const uint HasZR=0x03,HasUV=0x0c,HasPov=0x10;
    const int XboxSlots=4,JoystickSlots=16;
    readonly IDevices devices;
    int active=-1;
    long nextScan;
    JoyCaps caps;
    StickAxes detected;
    string deviceName;

    public GamepadInput():this(new WindowsDevices()) {}
    internal GamepadInput(IDevices devices){this.devices=devices;}
    public void Reset(){
        active=-1;
        nextScan=0;
        detected=StickAxes.Auto;
        deviceName=null;
    }
    // Apply a circular dead zone. Preserve analog speed and the angle of diagonals.
    internal static Vector Filter(Vector v,double deadZone) {
        double length=v.Length;
        if(length<=deadZone)return new Vector();
        return v*((Math.Min(1,length)-deadZone)/((1-deadZone)*length));
    }
    static double Signed(short value){return value<0?value/32768.0:value/32767.0;}
    static double Axis(uint value,uint min,uint max){
        if(max<=min)return 0;
        double x=2.0*((double)value-min)/(max-min)-1;
        return Math.Min(1,Math.Max(-1,x));
    }
    static Vector XboxDpad(ushort buttons) {
        int x=((buttons&8)!=0?1:0)-((buttons&4)!=0?1:0);
        int y=((buttons&2)!=0?1:0)-((buttons&1)!=0?1:0);
        return Movement.Target(1,x,y,false);
    }
    static Vector Pov(uint angle){
        if(angle>=36000)return new Vector();
        double a=angle*Math.PI/18000.0;
        return new Vector(Math.Sin(a),-Math.Cos(a));
    }
    GamepadState Xbox(XGamepad p,double deadZone){
        var move=Filter(new Vector(Signed(p.LeftX),-Signed(p.LeftY)),deadZone);
        return new GamepadState {
            Connected=true,Name=deviceName,Boost=(p.Buttons&0x0300)!=0,
            Move=move.LengthSquared>0?move:XboxDpad(p.Buttons),
            Look=Filter(new Vector(Signed(p.RightX),-Signed(p.RightY)),deadZone)
        };
    }
    GamepadState Joystick(JoyInfoEx p,double deadZone,StickAxes axes){
        var move=Filter(new Vector(Axis(p.X,caps.XMin,caps.XMax),Axis(p.Y,caps.YMin,caps.YMax)),deadZone);
        if(move.LengthSquared==0 && (caps.Caps&HasPov)!=0)move=Pov(p.Pov);
        bool zr=(caps.Caps&HasZR)==HasZR && caps.ZMax>caps.ZMin && caps.RMax>caps.RMin;
        bool uv=(caps.Caps&HasUV)==HasUV && caps.UMax>caps.UMin && caps.VMax>caps.VMin;
        Vector z=new Vector(Axis(p.Z,caps.ZMin,caps.ZMax),Axis(p.R,caps.RMin,caps.RMax));
        Vector u=new Vector(Axis(p.U,caps.UMin,caps.UMax),Axis(p.V,caps.VMin,caps.VMax));
        // On some pads one pair is actually the triggers. Only auto-bind a pair
        // observed near neutral, and keep it stable until disconnect.
        if(axes==StickAxes.Auto){
            if(detected==StickAxes.Auto){
                if(zr && z.LengthSquared<.09)detected=StickAxes.ZR;
                else if(uv && u.LengthSquared<.09)detected=StickAxes.UV;
            }
            axes=detected;
        }
        var look=axes==StickAxes.ZR && zr?z:axes==StickAxes.UV && uv?u:new Vector();
        return new GamepadState {
            Connected=true,Generic=true,Name=deviceName,Move=move,Look=Filter(look,deadZone)
        };
    }
    GamepadState Poll(int index,double deadZone,StickAxes axes) {
        if(index<XboxSlots){
            XState state;
            if(!devices.ReadXbox(index,out state))return GamepadState.None;
            if(active!=index)deviceName="XInput 手柄 "+(index+1);
            active=index;
            return Xbox(state.Gamepad,deadZone);
        }
        int slot=index-XboxSlots;
        JoyInfoEx info;
        if(!devices.ReadJoystick(slot,out info))return GamepadState.None;
        if(active!=index){
            if(!devices.GetCaps(slot,out caps))return GamepadState.None;
            detected=StickAxes.Auto;
            string name=String.IsNullOrWhiteSpace(caps.Name)?"设备 "+(slot+1):caps.Name.Trim();
            deviceName="通用手柄 · "+name;
            active=index;
        }
        return Joystick(info,deadZone,axes);
    }
    // The same pad can be exposed twice. Use just one input path. Empty slots
    // can be expensive to poll, so only probe them periodically.
    public GamepadState Read(long nowMs,double deadZone,StickAxes axes) {
        if(active>=0){
            var current=Poll(active,deadZone,axes);
            if(!current.Connected)Reset();
            else if(active<XboxSlots || nowMs<nextScan)return current;
            else {
                nextScan=nowMs+1000;
                for(int i=0;i<XboxSlots;i++){
                    var xbox=Poll(i,deadZone,axes);
                    if(xbox.Connected)return xbox;
                }
                return current;
            }
        }
        if(nowMs<nextScan)return GamepadState.None;
        nextScan=nowMs+1000;
        for(int i=0;i<XboxSlots+JoystickSlots;i++){
            var result=Poll(i,deadZone,axes);
            if(result.Connected)return result;
        }
        return GamepadState.None;
    }
}
