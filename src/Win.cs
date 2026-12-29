using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

class Stop : Exception { public int Code; public Stop(int c, string m) : base(m) { Code = c; } }

/// The raw hand: real multi-touch, mouse and keys, plus who is in front and whether HE is using the PC.
static class Win
{
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; public POINT(int x, int y) { X = x; Y = y; } }
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] struct POINTER_INFO
    {
        public uint pointerType, pointerId, frameId, pointerFlags; public IntPtr sourceDevice, hwndTarget;
        public POINT px, hi, pxRaw, hiRaw; public uint dwTime, historyCount; public int inputData; public uint keyStates; public ulong perf; public uint button;
    }
    [StructLayout(LayoutKind.Sequential)] struct POINTER_TOUCH_INFO { public POINTER_INFO p; public uint touchFlags, touchMask; public RECT contact, contactRaw; public uint orientation, pressure; }
    [StructLayout(LayoutKind.Sequential)] struct MOUSEINPUT { public int dx, dy; public uint data, flags, time; public IntPtr extra; }
    [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT { public ushort vk, scan; public uint flags, time; public IntPtr extra; }
    [StructLayout(LayoutKind.Explicit)] struct U { [FieldOffset(0)] public MOUSEINPUT m; [FieldOffset(0)] public KEYBDINPUT k; }
    [StructLayout(LayoutKind.Sequential)] struct INPUT { public uint type; public U u; }
    [StructLayout(LayoutKind.Sequential)] struct LASTINPUTINFO { public uint size, time; }
    delegate bool EnumProc(IntPtr h, IntPtr l);

    [DllImport("user32.dll", SetLastError = true)] static extern bool InitializeTouchInjection(uint max, uint mode);
    [DllImport("user32.dll", SetLastError = true)] static extern bool InjectTouchInput(int n, [In] POINTER_TOUCH_INFO[] c);
    [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint n, INPUT[] i, int size);
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO i);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int k);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc p, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr h, EnumProc p, IntPtr l);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint f);
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr v);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int size);
    [DllImport("kernel32.dll")] static extern uint GetTickCount();

    [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
    public static void Start() { try { SetProcessDpiAwarenessContext((IntPtr)(-4)); } catch (Exception) { } }
    public static void Quick() { timeBeginPeriod(1); }      // pauses of 1 ms are 1 ms, not 15

    // ---- who is in front ----
    public static string Title(IntPtr h) { StringBuilder s = new StringBuilder(512); GetWindowText(h, s, 512); return s.ToString(); }
    public static string Class(IntPtr h) { StringBuilder s = new StringBuilder(256); GetClassName(h, s, 256); return s.ToString(); }
    public static uint Pid(IntPtr h) { uint p; GetWindowThreadProcessId(h, out p); return p; }
    static readonly Dictionary<uint, string> names = new Dictionary<uint, string>();
    static string ProcName(uint pid) { try { using (Process p = Process.GetProcessById((int)pid)) return p.ProcessName; } catch (Exception) { return "?"; } }

    /// The program behind a window. Store apps sit inside a frame window of another process.
    public static uint AppPid(IntPtr h)
    {
        uint pid = Pid(h);
        if (Class(h) != "ApplicationFrameWindow") return pid;
        uint found = pid;
        EnumChildWindows(h, delegate(IntPtr c, IntPtr l) { uint q = Pid(c); if (q != pid) { found = q; return false; } return true; }, IntPtr.Zero);
        return found;
    }
    public static string App(IntPtr h) { return h == IntPtr.Zero ? "(none)" : ProcName(AppPid(h)); }

    public static List<IntPtr> Tops()
    {
        List<IntPtr> r = new List<IntPtr>();
        EnumWindows(delegate(IntPtr h, IntPtr l)
        {
            RECT b; int cloaked;
            if (!IsWindowVisible(h) || !GetWindowRect(h, out b) || b.R - b.L < 2 || b.B - b.T < 2) return true;
            if (DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return true;
            r.Add(h); return true;
        }, IntPtr.Zero);
        return r;
    }
    public static bool Minimized(IntPtr h) { return IsIconic(h); }
    public static IntPtr RootAt(int x, int y) { return GetAncestor(WindowFromPoint(new POINT(x, y)), 2); }

    public static bool Front(IntPtr h)
    {
        if (IsIconic(h)) ShowWindow(h, 9);
        for (int k = 0; k < 6; k++)
        {
            if (GetForegroundWindow() == h) return true;
            Key(0xFC, false); Key(0xFC, true);          // an unused key: Windows lets the last one who gave input bring a window up
            SetForegroundWindow(h);
            Thread.Sleep(60 + 40 * k);
        }
        return GetForegroundWindow() == h;
    }

    // ---- his hand ----
    static uint mine;                                   // when I last gave input myself
    static void Mine() { mine = GetTickCount(); }
    static uint Last() { LASTINPUTINFO i = new LASTINPUTINFO(); i.size = 8; GetLastInputInfo(ref i); return i.time; }
    /// True when input came after my own last one: that is him, not me. No keys are ever read, only the time.
    public static bool His() { return unchecked((int)(Last() - mine)) > 60; }
    public static int IdleMs() { return unchecked((int)(GetTickCount() - Last())); }
    public static int waited;
    public static bool Calm()
    {
        if (!His() || IdleMs() > 1200) return false;
        int end = Environment.TickCount + 15000;
        while (IdleMs() < 1200) { if (Environment.TickCount > end) throw new Stop(1, "he is using the PC now, I did not touch anything"); Thread.Sleep(80); }
        waited++;
        return true;
    }
    static POINT cur;
    /// The mouse went somewhere that is neither where it was nor under my own fingers: his hand.
    static bool Pushed(POINTER_TOUCH_INFO[] f)
    {
        POINT p; GetCursorPos(out p);
        if (Math.Abs(p.X - cur.X) + Math.Abs(p.Y - cur.Y) <= 25) return false;
        foreach (POINTER_TOUCH_INFO t in f) if (Math.Abs(p.X - t.p.px.X) + Math.Abs(p.Y - t.p.px.Y) <= 90) { cur = p; return false; }
        return true;
    }

    // ---- touch ----
    static bool touchReady;
    static POINTER_TOUCH_INFO Contact(uint id, double x, double y, uint flags)
    {
        POINTER_TOUCH_INFO t = new POINTER_TOUCH_INFO();
        t.p.pointerType = 2; t.p.pointerId = id; t.p.pointerFlags = flags; t.p.px = new POINT((int)Math.Round(x), (int)Math.Round(y));
        t.touchMask = 7; t.orientation = 90; t.pressure = 32000;
        t.contact.L = t.p.px.X - 2; t.contact.R = t.p.px.X + 2; t.contact.T = t.p.px.Y - 2; t.contact.B = t.p.px.Y + 2;
        return t;
    }
    static void Frame(POINTER_TOUCH_INFO[] f)
    {
        for (int k = 0; ; k++)
        {
            Mine();
            if (InjectTouchInput(f.Length, f)) { Mine(); return; }
            int e = Marshal.GetLastWin32Error();
            if (e != 21 || k > 20) throw new Stop(1, "Windows refused the touch, code " + e);
            Thread.Sleep(1);
        }
    }

    /// path[finger][step] = {x, y}. All fingers move together.
    public static void Fingers(double[][][] path, int holdMs, int stepMs)
    {
        if (!touchReady) { if (!InitializeTouchInjection(10, 2)) throw new Stop(1, "no touch on this Windows, code " + Marshal.GetLastWin32Error()); touchReady = true; Thread.Sleep(30); }
        GetCursorPos(out cur);
        int n = path.Length, steps = path[0].Length;
        POINTER_TOUCH_INFO[] f = new POINTER_TOUCH_INFO[n];
        for (int i = 0; i < n; i++) f[i] = Contact((uint)i, path[i][0][0], path[i][0][1], 0x10006);
        Frame(f);
        int at = 0;
        try
        {
            int end = Environment.TickCount + holdMs;
            while (Environment.TickCount < end) { Thread.Sleep(12); Move(f, path, 0); }
            for (int s = 1; s < steps; s++) { Thread.Sleep(stepMs); Move(f, path, s); at = s; }
            if (steps > 1) for (int k = 0; k < 4; k++) { Thread.Sleep(12); Move(f, path, steps - 1); }      // stop still before lifting, no fling
        }
        catch (Stop)
        {
            for (int i = 0; i < n; i++) f[i] = Contact((uint)i, path[i][at][0], path[i][at][1], 0x40000 | 0x8000);
            try { Frame(f); } catch (Stop) { }
            throw;
        }
        for (int i = 0; i < n; i++) f[i] = Contact((uint)i, path[i][steps - 1][0], path[i][steps - 1][1], 0x40000);
        Frame(f);
    }
    static void Move(POINTER_TOUCH_INFO[] f, double[][][] path, int s)
    {
        for (int i = 0; i < f.Length; i++) f[i] = Contact((uint)i, path[i][s][0], path[i][s][1], 0x20006);
        if (Pushed(f)) { POINT q; GetCursorPos(out q); throw new Stop(1, "he moved the mouse, I lifted my finger (it is at " + q.X + "," + q.Y + ", it was at " + cur.X + "," + cur.Y + ")"); }
        Frame(f);
    }

    // ---- mouse and keys ----
    static void Send(INPUT i) { Mine(); if (SendInput(1, new[] { i }, Marshal.SizeOf(typeof(INPUT))) != 1) throw new Stop(1, "Windows refused the input"); Mine(); }
    public static void Mouse(uint flags, int data) { INPUT i = new INPUT(); i.type = 0; i.u.m.flags = flags; i.u.m.data = unchecked((uint)data); Send(i); }
    public static void MoveTo(double x, double y) { Mine(); SetCursorPos((int)x, (int)y); Mouse(1, 0); }
    public static void Click(int x, int y, bool right, int times)
    {
        MoveTo(x, y); Thread.Sleep(25);
        for (int k = 0; k < times; k++) { Mouse(right ? 8u : 2u, 0); Thread.Sleep(25); Mouse(right ? 16u : 4u, 0); Thread.Sleep(40); }
    }
    public static void MousePath(double[][] p, int stepMs)
    {
        MoveTo(p[0][0], p[0][1]); Thread.Sleep(40); Mouse(2, 0);
        try
        {
            foreach (double[] q in p)
            {
                MoveTo(q[0], q[1]); Thread.Sleep(stepMs);
                POINT c; GetCursorPos(out c);
                if (Math.Abs(c.X - q[0]) + Math.Abs(c.Y - q[1]) > 30) throw new Stop(1, "he moved the mouse, I let go");
            }
        }
        finally { Mouse(4, 0); }
    }
    public static void Key(ushort vk, bool up)
    {
        INPUT i = new INPUT(); i.type = 1; i.u.k.vk = vk;
        bool ext = vk >= 0x21 && vk <= 0x28 || vk == 0x2E || vk == 0x2D || vk == 0x5B;
        i.u.k.flags = (up ? 2u : 0) | (ext ? 1u : 0); Send(i);
    }
    public static void Char(char c)
    {
        for (int k = 0; k < 2; k++) { INPUT i = new INPUT(); i.type = 1; i.u.k.scan = c; i.u.k.flags = 4u | (k == 1 ? 2u : 0); Send(i); }
    }
    static readonly Dictionary<string, ushort> VK = Keys();
    static Dictionary<string, ushort> Keys()
    {
        Dictionary<string, ushort> d = new Dictionary<string, ushort>();
        string[] n = "enter=13 esc=27 tab=9 up=38 down=40 left=37 right=39 pageup=33 pagedown=34 home=36 end=35 delete=46 backspace=8 space=32 ctrl=17 shift=16 alt=18 plus=187 minus=189 win=91".Split(' ');
        foreach (string s in n) d[s.Split('=')[0]] = ushort.Parse(s.Split('=')[1]);
        for (int i = 1; i <= 12; i++) d["f" + i] = (ushort)(111 + i);
        for (char c = 'a'; c <= 'z'; c++) d[c.ToString()] = (ushort)(c - 32);
        for (char c = '0'; c <= '9'; c++) d[c.ToString()] = c;
        return d;
    }
    public static void Combo(string combo)
    {
        string[] p = combo.Split('+');
        foreach (string k in p) if (!VK.ContainsKey(k)) throw new Stop(1, "unknown key " + k);
        int down = 0;
        try { for (; down < p.Length; down++) { Key(VK[p[down]], false); Thread.Sleep(8); } }
        finally { while (down-- > 0) Key(VK[p[down]], true); }
    }
}
