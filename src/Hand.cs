using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Automation.Text;

partial class Hand
{
    static TextWriter Out = Console.Out;
    static bool approved, quiet;
    static string expected;                             // the program the points of this call belong to
    static Dictionary<string, int> before;

    static string See(string word, bool full)
    {
        IntPtr h = Front(); StringBuilder s = new StringBuilder(Win.App(h) + " | " + Win.Title(h)); int n = 0; string last = null;
        foreach (Item i in Items(h))
        {
            if (word.Length > 0 && !Rules.Norm(i.Label + " " + i.Id).Contains(Rules.Norm(word)) && !i.Label.Contains(word)) continue;
            string line = full ? i.Label : i.Show();
            if (line.Trim().Length == 0 || line == last) continue;
            last = line; s.Append("\n").Append(full ? "" : ++n + " ").Append(line);
            if (n >= 150) { s.Append("\n(more: use see WORD)"); break; }
        }
        return s.ToString();
    }

    static Dictionary<string, int> Glance()
    {
        Dictionary<string, int> d = new Dictionary<string, int>();
        try
        {
            IntPtr h = Win.GetForegroundWindow(); d["window " + Win.App(h) + " | " + Win.Title(h)] = 1;
            foreach (Item i in Items(h)) { if (i.Label.Trim().Length == 0) continue; string k = i.Show(); k = k.Substring(0, k.LastIndexOf("  ", StringComparison.Ordinal)); int c; d.TryGetValue(k, out c); d[k] = c + 1; }
        }
        catch (Stop) { }
        catch (Exception) { }
        return d;
    }
    static bool Differs(Dictionary<string, int> a, Dictionary<string, int> b, bool print)
    {
        int n = 0; bool any = false;
        foreach (string k in b.Keys) if (!a.ContainsKey(k)) { any = true; if (print && n++ < 8) Out.WriteLine("    + " + k); }
        n = 0;
        foreach (string k in a.Keys) if (!b.ContainsKey(k)) { any = true; if (print && n++ < 5) Out.WriteLine("    - " + k); }
        return any;
    }
    static void Settle()
    {
        Dictionary<string, int> a = Glance(); int end = Environment.TickCount + 2500, calm = 0;
        while (Environment.TickCount < end && calm < 2) { Thread.Sleep(60); Dictionary<string, int> b = Glance(); calm = Differs(a, b, false) ? 0 : calm + 1; a = b; }
    }

    // ---------------------------------------------------------------- windows
    static string Open(string name)
    {
        if (name.StartsWith("http://", StringComparison.Ordinal) || name.StartsWith("https://", StringComparison.Ordinal))
        {
            if (Rules.Blocked(name)) throw new Stop(4, "BLOCKED address");
            using (Process p = Process.Start(new ProcessStartInfo(name) { UseShellExecute = true })) { }
            Thread.Sleep(900); expected = Win.App(Win.GetForegroundWindow()); return "asked the default browser, in front is " + expected;
        }
        if (Rules.Blocked(name)) throw new Stop(4, "BLOCKED: " + name);
        IntPtr h = Win.Tops().FirstOrDefault(delegate(IntPtr t) { return Win.Title(t).Length > 0 && Same(t, name); });
        bool started = false;
        if (h == IntPtr.Zero) { Launch(name); started = true; }
        int end = Environment.TickCount + 15000;
        while (h == IntPtr.Zero)
        {
            if (Environment.TickCount > end) throw new Stop(1, "started it, but no window named " + name + " came");
            Thread.Sleep(100); h = Win.Tops().FirstOrDefault(delegate(IntPtr t) { return Win.Title(t).Length > 0 && Same(t, name); });
        }
        if (Rules.Sys(Win.App(h)) && !approved) throw new Stop(3, "NEEDS_APPROVAL system window " + Win.App(h));
        if (!Win.Front(h)) throw new Stop(1, "Windows did not let it come to the front");
        for (int k = 0; k < 30 && Win.App(h) == "ApplicationFrameHost"; k++) Thread.Sleep(100);     // a store app enters its frame a moment later
        expected = Win.App(h);
        if (Win.Class(h).StartsWith("Chrome_WidgetWin", StringComparison.Ordinal))      // browsers give the page's text only a moment after they are first asked
            for (int k = 0; k < 30; k++)
            {
                List<Item> all = Items(Front()); Item page = all.FirstOrDefault(delegate(Item i) { return i.Type == "document"; });
                if (page != null && all.Any(delegate(Item i) { return i != page && page.At.Contains(i.At); })) break;
                Thread.Sleep(100);
            }
        if (started) Settle();
        return Win.App(h) + " | " + Win.Title(h) + (started ? " (started now)" : "");
    }
    static void Launch(string name)
    {
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")); string best = null; int top = 0, many = 0;
        foreach (dynamic it in shell.NameSpace("shell:AppsFolder").Items())
        {
            int m = Rules.Match((string)it.Name, name); if (m == 0 || m < top) continue;
            if (m > top) { top = m; many = 0; } many++; best = (string)it.Path;
        }
        if (best == null) throw new Stop(1, "no program named " + name);
        if (many > 1) throw new Stop(1, many + " programs match " + name + ": say the full name");
        if (Rules.Sys(name)) throw new Stop(3, "NEEDS_APPROVAL system program");
        using (Process p = Process.Start("explorer.exe", "shell:AppsFolder\\" + best)) { }
    }
    static string Windows()
    {
        StringBuilder s = new StringBuilder(); IntPtr f = Win.GetForegroundWindow();
        foreach (IntPtr h in Win.Tops()) { string t = Win.Title(h); if (t.Length == 0 || Win.Class(h) == "Progman") continue; s.Append("\n" + (h == f ? "[front] " : Win.Minimized(h) ? "[small] " : "") + Win.App(h) + " | " + t); }
        return s.ToString();
    }

    static string Print(List<Item> l) { StringBuilder b = new StringBuilder(); foreach (Item i in l) b.Append(i.Label).Append(i.At.Y).Append('|'); return b.ToString(); }

    /// notches 0: most of what is visible, so that nothing is jumped over.
    static bool ScrollOnce(bool up, int notches)
    {
        IntPtr h = Front(); Item big = null; Rectangle w = Area(); List<Item> all = Items(h);
        foreach (Item i in all) if (Get(i.El, AutomationElement.IsScrollPatternAvailableProperty, false) && Get(i.El, ScrollPattern.VerticallyScrollableProperty, false) && (big == null || i.At.Width * i.At.Height > big.At.Width * big.At.Height)) big = i;
        Rectangle a = big == null ? w : Rectangle.Intersect(big.At, w); int x = a.X + a.Width / 2, y = a.Y + a.Height / 2;
        if (notches == 0) notches = Math.Max(2, Math.Min(12, (int)(a.Height * 0.75 / 125)));
        string was = Print(all); Bitmap b0 = Grab(a);
        Mine(x, y); Win.MoveTo(x, y);
        for (int k = 0; k < notches; k++) { Win.Mouse(0x800, up ? 120 : -120); Thread.Sleep(4); }
        string last = was; bool moved = false; int calm = 0;
        for (int k = 0; k < 14 && calm < (moved ? 1 : 5); k++) { Thread.Sleep(30); string now = Print(Items(h)); calm = now == last ? calm + 1 : 0; if (now != was) moved = true; last = now; }
        if (!moved) using (Bitmap b1 = Grab(a)) moved = !Alike(b0, b1);
        b0.Dispose(); return moved;
    }
    static string Seek(string x)
    {
        bool up = x.StartsWith("up ", StringComparison.Ordinal); string want = up ? x.Substring(3) : x;
        for (int k = 0; k < 60; k++) { if (Shows(want)) return "after " + k; if (!ScrollOnce(up, 0)) break; }
        throw new Stop(1, "reached the end without " + want);
    }

    // ---------------------------------------------------------------- pictures
    static Bitmap Grab(Rectangle r)
    {
        r = Rectangle.Intersect(r, System.Windows.Forms.SystemInformation.VirtualScreen); if (r.Width < 1 || r.Height < 1) throw new Stop(1, "nothing to picture there");
        Bitmap b = new Bitmap(r.Width, r.Height, PixelFormat.Format24bppRgb); using (Graphics g = Graphics.FromImage(b)) g.CopyFromScreen(r.Location, Point.Empty, r.Size); return b;
    }
    static bool Alike(Bitmap a, Bitmap b)
    {
        if (a.Size != b.Size) return false; int bad = 0, n = 0;
        for (int y = 3; y < a.Height; y += Math.Max(1, a.Height / 40)) for (int x = 3; x < a.Width; x += Math.Max(1, a.Width / 40)) { n++; if (a.GetPixel(x, y) != b.GetPixel(x, y)) bad++; }
        return bad * 200 < n;
    }
    static string Dir() { string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "pc-hand"); Directory.CreateDirectory(d); return d; }
    static string Shot(string x)
    {
        Items(Front());                                 // refuses private windows and password fields
        Win.RECT b; Win.GetWindowRect(Front(), out b); Rectangle r = Rectangle.FromLTRB(b.L, b.T, b.R, b.B);
        string[] a = x.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        if (a.Length == 2) { double[] p = P(a[0]), q = P(a[1]); r = Rectangle.Intersect(r, Rectangle.FromLTRB((int)p[0], (int)p[1], (int)q[0], (int)q[1])); }
        r = Rectangle.Intersect(r, System.Windows.Forms.SystemInformation.VirtualScreen);
        double k = Math.Min(1, 1100.0 / Math.Max(r.Width, r.Height)); string file = Path.Combine(Dir(), "shot.jpg");
        using (Bitmap big = Grab(r)) using (Bitmap small = new Bitmap((int)(r.Width * k), (int)(r.Height * k)))
        {
            using (Graphics g = Graphics.FromImage(small)) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(big, 0, 0, small.Width, small.Height); }
            EncoderParameters ep = new EncoderParameters(1); ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 72L);
            small.Save(file, ImageCodecInfo.GetImageEncoders().First(delegate(ImageCodecInfo c) { return c.MimeType == "image/jpeg"; }), ep);
            return file + " " + small.Width + "x" + small.Height + ", " + new FileInfo(file).Length / 1024 + " KB. Screen point = " + r.X + "+x*" + (1 / k).ToString("0.###", CultureInfo.InvariantCulture) + ", " + r.Y + "+y*" + (1 / k).ToString("0.###", CultureInfo.InvariantCulture);
        }
    }

    // ---------------------------------------------------------------- watching
    static string Watch(string x)
    {
        int ms = (int)(1000 * double.Parse(x, CultureInfo.InvariantCulture)); if (ms > 60000) throw new Stop(1, "60 seconds at most");
        Stopwatch t = Stopwatch.StartNew(); Dictionary<string, int> a = Glance(); bool wasDown = false; long nextLook = 0;
        while (t.ElapsedMilliseconds < ms)
        {
            Thread.Sleep(15);
            bool down = Win.GetAsyncKeyState(1) < 0;
            if (down && !wasDown)
            {
                Win.POINT p; Win.GetCursorPos(out p); string on = "";
                try { IntPtr h = Win.RootAt(p.X, p.Y); if (!Rules.Blocked(Win.App(h) + " | " + Win.Title(h))) { AutomationElement e = AutomationElement.FromPoint(new System.Windows.Point(p.X, p.Y)); if (!e.Current.IsPassword) on = " on \"" + e.Current.Name + "\" in " + Win.App(h); } } catch (Exception) { }
                Out.WriteLine("    ! " + t.ElapsedMilliseconds + "ms he clicked at " + p.X + "," + p.Y + on); Out.Flush();
            }
            wasDown = down;
            if (t.ElapsedMilliseconds < nextLook) continue;
            Dictionary<string, int> b = Glance();
            if (Differs(a, b, false)) { Out.WriteLine("    ! " + t.ElapsedMilliseconds + "ms changed:"); Differs(a, b, true); Out.Flush(); }
            a = b; nextLook = t.ElapsedMilliseconds + 250;
        }
        return Win.His() ? "he used the PC during this" : "";
    }
    static readonly List<string> news = new List<string>();
    static void Background()
    {
        HashSet<IntPtr> known = new HashSet<IntPtr>(Win.Tops()); string dl = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"); DateTime mark = DateTime.UtcNow; string front = "";
        for (; ; )
        {
            Thread.Sleep(400);
            try
            {
                List<IntPtr> now = Win.Tops(); List<string> add = new List<string>();
                foreach (IntPtr h in now) if (known.Add(h) && Win.Title(h).Length > 0) add.Add("new window of " + Win.App(h));
                known.IntersectWith(now);
                string f = Win.App(Win.GetForegroundWindow()); if (f != front) { if (front != "") add.Add("in front now: " + f); front = f; }
                if (Directory.Exists(dl)) { foreach (FileInfo i in new DirectoryInfo(dl).GetFiles()) if (i.CreationTimeUtc > mark && !i.Name.EndsWith(".crdownload") && !i.Name.EndsWith(".tmp")) add.Add("new download " + i.Name); mark = DateTime.UtcNow; }
                lock (news) { foreach (string s in add) if (news.Count < 12) news.Add(DateTime.Now.ToString("HH:mm:ss") + " " + s); }
            }
            catch (Exception) { }
        }
    }

    // ---------------------------------------------------------------- steps
    static readonly HashSet<string> LOOK = new HashSet<string>("app windows in see read wait gone watch shot quiet settle idle area".Split(' '));
    static string Step(string line)
    {
        int s = line.IndexOf(' '); string c = (s < 0 ? line : line.Substring(0, s)).ToLowerInvariant(), x = s < 0 ? "" : line.Substring(s + 1).Trim();
        if (approved && x.Contains(" in ") && (c == "touch" || c == "click" || c == "right" || c == "drag" || c == "hold" || c == "double" || c == "draw")) { int k = x.LastIndexOf(" in ", StringComparison.Ordinal); expected = x.Substring(k + 4).Trim(); x = x.Substring(0, k); Front(); }
        if (!LOOK.Contains(c) && c != "if" && c != "unless" && c != "until") { Win.Calm(); if (before == null && !quiet) before = Glance(); }
        bool pt = x.Length > 0 && (char.IsDigit(x[0])) && x.Contains(",") && !x.Any(char.IsLetter);
        switch (c)
        {
            case "app": { IntPtr h = Front(false); return Win.App(h) + " | " + Win.Title(h); }
            case "windows": return Windows();
            case "idle": return Win.IdleMs() / 1000 + " s since the last input on the PC" + (Win.His() ? ", it was his" : ", it was mine");
            case "in": { string old = expected; expected = x; try { Front(); } catch (Stop) { expected = old; throw; } return ""; }
            case "open": case "focus": return Open(x);
            case "see": return See(x, false);
            case "read": return See(x, true);
            case "tap": return pt ? TouchAt("touch", x) : Press(Find(x), "tap");
            case "touch": return TouchAt("touch", x);
            case "click": case "right": case "dclick": case "hold": case "double": return pt ? TouchAt(c, x) : Press(Find(x), c);
            case "draw": case "drag": case "swipe": return Stroke(c, x, false);
            case "mouse": { int k = x.IndexOf(' '); if (k < 0) throw new Stop(1, "mouse draw x,y x,y"); return Stroke(x.Substring(0, k), x.Substring(k + 1), true); }
            case "zoom": case "turn": case "tilt": return Two(c, x);
            case "type": return Write(x, false);
            case "add": return Write(x, true);
            case "clear": return Write("", false);
            case "key": return KeyStep(x);
            case "scroll": { string[] a = x.Split(' '); bool m = ScrollOnce(a[0] == "up", a.Length > 1 ? Math.Min(40, int.Parse(a[1])) : 4); return m ? "" : "nothing moved: the end, or not a list"; }
            case "seek": return Seek(x);
            case "wait": { int end = Environment.TickCount + 8000; while (!Shows(x)) { if (Environment.TickCount > end) throw new Stop(1, "did not come: " + x); Thread.Sleep(80); } return ""; }
            case "gone": { int end = Environment.TickCount + 10000; while (Shows(x)) { if (Environment.TickCount > end) throw new Stop(1, "still there: " + x); Thread.Sleep(80); } return ""; }
            case "settle": Settle(); return "";
            case "quiet": quiet = true; return "";
            case "watch": return Watch(x);
            case "shot": return Shot(x);
            case "small": Win.ShowWindow(Front(), 6); expected = null; Thread.Sleep(200); return "";
            case "area": { Rectangle r = Area(); return r.X + "," + r.Y + " " + r.Right + "," + r.Bottom; }
            case "big": Win.ShowWindow(Front(), 3); Thread.Sleep(200); return "";
            case "if": case "unless": case "until":
                {
                    int k = x.IndexOf(" : ", StringComparison.Ordinal); if (k < 0) throw new Stop(1, c + " NAME : STEP"); string n = x.Substring(0, k).Trim(), d = x.Substring(k + 3).Trim();
                    if (c == "until") { for (int j = 0; j < 25; j++) { if (Shows(n)) return "after " + j; Step(d); Settle(); } throw new Stop(1, "25 tries without " + n); }
                    if (Shows(n) != (c == "if")) return "no need";
                    string r = Step(d); return "did " + d + (r.Length > 0 ? " -> " + r : "");
                }
        }
        throw new Stop(1, "unknown step " + c);
    }

    static int Run(List<string> steps, bool yes)
    {
        approved = yes; quiet = false; expected = null; before = null; Win.waited = 0;
        if (yes && steps.Count != 1) { Out.WriteLine("FAILED --approved takes one step"); return 1; }
        lock (news) { if (news.Count > 0) { Out.WriteLine("since last time:"); foreach (string n in news) Out.WriteLine("    ! " + n); news.Clear(); } }
        foreach (string raw in steps)
        {
            string line = raw.Trim().TrimStart('\uFEFF'); if (line.Length == 0 || line[0] == '#') continue;
            Stopwatch t = Stopwatch.StartNew(); int w = Win.waited; string name = line.Split(' ')[0];
            try
            {
                before = null; string r = Step(line); long ms = t.ElapsedMilliseconds;
                if (Win.waited > w) Out.WriteLine("he was using the PC, so I waited");
                Out.WriteLine("ok " + ms + "ms " + name + (r.Length > 0 ? " -> " + r : ""));
                if (before != null && !quiet)
                {
                    Dictionary<string, int> now = before; bool any = false;
                    for (int k = 0; k < 8 && !any; k++) { Thread.Sleep(50); now = Glance(); any = Differs(before, now, false); }
                    if (any) Differs(before, now, true); else Out.WriteLine("    (nothing readable changed: do not count it as done, look with shot)");
                }
                Out.Flush();
            }
            catch (Stop e) { Out.WriteLine((e.Code == 3 || e.Code == 4 ? "" : "FAILED ") + e.Message); return e.Code; }
            catch (Exception e) { Out.WriteLine("FAILED " + name + ": " + e.GetType().Name + " " + e.Message); return 1; }
        }
        return 0;
    }

    // ---------------------------------------------------------------- one server that keeps its eyes open, and a small client
    const string PIPE = "pc-hand-v1";
    static int Serve()
    {
        bool first; using (Mutex m = new Mutex(true, "Local\\" + PIPE, out first))
        {
            if (!first) return 0;
            Win.Quick(); Thread bg = new Thread(Background); bg.IsBackground = true; bg.SetApartmentState(ApartmentState.MTA); bg.Start();
            int born = Environment.TickCount, used = born;
            PipeSecurity ps = new PipeSecurity(); ps.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User, PipeAccessRights.FullControl, AccessControlType.Allow));
            for (; ; )
            {
                using (NamedPipeServerStream p = new NamedPipeServerStream(PIPE, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 65536, 65536, ps))
                {
                    IAsyncResult w = p.BeginWaitForConnection(null, null);
                    while (!w.AsyncWaitHandle.WaitOne(5000)) if (Environment.TickCount - used > 600000 || Environment.TickCount - born > 7200000) return 0;
                    p.EndWaitForConnection(w); used = Environment.TickCount;
                    try
                    {
                        UTF8Encoding u = new UTF8Encoding(false); StreamReader i = new StreamReader(p, u, false, 4096, true); StreamWriter o = new StreamWriter(p, u, 4096, true); o.AutoFlush = true;
                        List<string> steps = new List<string>(); bool yes = false; string l;
                        while ((l = i.ReadLine()) != null && l != "#end") { if (l == "#approved") yes = true; else if (l == "#quit") return 0; else steps.Add(l); }
                        Out = o; int code = Run(steps, yes); o.WriteLine("#done " + code); p.WaitForPipeDrain();
                    }
                    catch (IOException) { }
                    used = Environment.TickCount;
                }
            }
        }
    }
    static int Client(List<string> lines, bool yes)
    {
        for (int k = 0; k < 3; k++)
        {
            using (NamedPipeClientStream p = new NamedPipeClientStream(".", PIPE, PipeDirection.InOut))
            {
                try { p.Connect(k == 0 ? 150 : 6000); }
                catch (TimeoutException) { if (lines.Count == 1 && lines[0] == "#quit") return 0; Process.Start(new ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location, "--serve") { UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden }); continue; }
                UTF8Encoding u = new UTF8Encoding(false); StreamWriter o = new StreamWriter(p, u, 4096, true); StreamReader i = new StreamReader(p, u, false, 4096, true);
                if (yes) o.WriteLine("#approved"); foreach (string l in lines) o.WriteLine(l); o.WriteLine("#end"); o.Flush();
                string s; while ((s = i.ReadLine()) != null) { if (s.StartsWith("#done ")) return int.Parse(s.Substring(6)); Console.WriteLine(s); }
                return lines.Count == 1 && lines[0] == "#quit" ? 0 : 1;
            }
        }
        Console.WriteLine("FAILED the hand did not start"); return 1;
    }

    [MTAThread]
    static int Main(string[] a)
    {
        Win.Start(); try { Console.OutputEncoding = new UTF8Encoding(false); } catch (IOException) { }
        if (a.Length == 0) { Console.WriteLine("hand \"step\" \"step\"   |   hand @steps.txt   |   hand --approved \"one step\"   |   hand quit"); return 1; }
        if (a[0] == "--serve") return Serve();
        if (a[0] == "--test") return Rules.Test();
        bool yes = a[0] == "--approved"; List<string> l = new List<string>();
        foreach (string s in yes ? a.Skip(1) : a) if (s.StartsWith("@")) l.AddRange(File.ReadAllLines(s.Substring(1), Encoding.UTF8)); else l.Add(s);
        if (l.Count == 1 && l[0] == "quit") l[0] = "#quit";
        return Client(l, yes);
    }
}
