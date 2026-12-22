using System;
using System.Runtime.InteropServices;
using System.Windows;

// The mouse reports relative device counts, even when an FPS recenters the cursor.
// No cursor capture, pointer warping or suppression of normal mouse messages.
sealed class RawMouse {
    [StructLayout(LayoutKind.Sequential)]
    internal struct Device {
        public ushort Page, Usage;
        public uint Flags;
        public IntPtr Target;
    }
    [StructLayout(LayoutKind.Sequential)]
    internal struct Header {
        public uint Type, Size;
        public IntPtr DeviceHandle, WParam;
    }
    [StructLayout(LayoutKind.Sequential)]
    internal struct Packet {
        public Header Info;
        public ushort Flags, Padding;
        public uint Buttons, RawButtons;
        public int X, Y;
        public uint ExtraInfo;
    }
    [DllImport("user32.dll", SetLastError=true)]
    static extern bool RegisterRawInputDevices(ref Device device,uint count,uint deviceBytes);
    [DllImport("user32.dll", SetLastError=true)]
    static extern uint GetRawInputData(IntPtr input,uint command,out Packet output,ref uint bytes,uint headerBytes);
    static readonly uint HeaderSize=(uint)Marshal.SizeOf(typeof(Header));
    static readonly uint PacketSize=(uint)Marshal.SizeOf(typeof(Packet));
    public bool Registered {get; private set;}
    Vector counts;
    public bool Listen(IntPtr handle,bool on) {
        if (on==Registered) return true;
        counts=new Vector();
        // HID generic desktop / mouse. INPUTSINK while active, REMOVE when idle.
        Device d=new Device {Page=1,Usage=2,Flags=on?0x100u:1u,Target=on?handle:IntPtr.Zero};
        if (!RegisterRawInputDevices(ref d,1,(uint)Marshal.SizeOf(typeof(Device)))) return false;
        Registered=on;
        return true;
    }
    public void Read(IntPtr input) {
        if (!Registered) return;
        uint size=PacketSize;
        Packet p;
        if (GetRawInputData(input,0x10000003,out p,ref size,HeaderSize)==PacketSize)
            Accumulate(p);
    }
    internal void Accumulate(Packet p) {
        if (p.Info.Type!=0 || (p.Flags & 1)!=0) return; // Ignore absolute devices.
        counts.X+=p.X;
        counts.Y+=p.Y;
    }
    public Vector Take() {
        Vector result=counts;
        counts=new Vector();
        return result;
    }
}

sealed class MouseLook {
    Vector turn;
    public void Reset() {turn=new Vector();}
    public static Vector Limit(Vector v,double max) {
        if (v.LengthSquared>max*max) {v.Normalize(); v*=max;}
        return v;
    }
    // Integrate relative counts with exponential decay. The time constant controls
    // release independently of sensitivity at constant speed and polling frequency.
    public Vector Step(Vector counts,double seconds,double gain,double releaseMs,int mode,bool flipY) {
        if(mode==0 || seconds>.25) {Reset();return turn;}
        double dt=Math.Max(.001,seconds);
        if(flipY)counts.Y=-counts.Y;
        double decay=Math.Exp(-dt*1000/releaseMs);
        turn=Limit(turn*decay+counts*(gain*(1-decay)/(dt*1800)),1);
        if(turn.LengthSquared<.000004)turn=new Vector();
        return mode==2 ? -turn : turn;
    }
    public static Vector Combine(Vector keyboard,Vector mouse,Vector controller) {
        // Bound diagonal and simultaneous motion, preserving room for turns while walking.
        return Limit(keyboard+mouse+controller,1.4);
    }
}
