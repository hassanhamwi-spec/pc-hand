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
    // ---------------------------------------------------------------- finding and pressing
    static Item Find(string name)
    {
        bool id = name.StartsWith("id:", StringComparison.Ordinal); string want = id ? name.Substring(3) : name;
        int end = Environment.TickCount + 1500;
        for (; ; )
        {
            List<Item> best = new List<Item>(); int top = 0;
            foreach (Item i in Items(Front()))
            {
                int m = id ? (i.Id == want ? 3 : 0) : Rules.Match(i.Label, want); if (m == 0) continue;
                m = m * 2 + (i.Button || i.Field ? 1 : 0);
                if (m > top) { top = m; best.Clear(); }
                if (m == top) best.Add(i);
            }
            if (best.Count > 1) best = best.GroupBy(delegate(Item i) { return i.At; }).Select(delegate(IGrouping<Rectangle, Item> g) { return g.First(); }).ToList();
            if (best.Count == 1) return best[0];
            if (best.Count > 1) throw new Stop(1, best.Count + " things are named " + name + ": " + string.Join("  ;  ", best.Take(6).Select(delegate(Item i) { return i.Show(); })));
            if (Environment.TickCount > end) throw new Stop(1, "not on screen: " + name);
            Thread.Sleep(80);
        }
    }
    static bool Shows(string name)
    {
        try { foreach (Item i in Items(Front())) if (Rules.Match(i.Label, name) > 0 || name == "id:" + i.Id) return true; } catch (Stop s) { if (s.Code == 4) throw; }
        return false;
    }

    static void Allow(Item i)
    {
        IntPtr h = Front(); string app = Win.App(h);
        string why = Rules.Risk(app, i.Label, i.Toggle && i.Type == "button" && Rules.Sys(app), i.Row || i.Field);
        if (why != null && !approved) throw new Stop(3, "NEEDS_APPROVAL " + why + ": " + i.Show() + " in " + app);
        if (!i.Enabled) throw new Stop(1, "it is grey, it takes no press: " + i.Show());
    }
    /// The point must belong to the program we are working in, right before every touch.
    static void Mine(int x, int y)
    {
        IntPtr h = Front(), at = Win.RootAt(x, y);
        if (!Stack(h).Contains(at) && Win.AppPid(at) != Win.AppPid(h)) throw new Stop(1, "another window lies over that point: " + Win.App(at));
    }
    static bool Under(AutomationElement hit, AutomationElement want)
    {
        for (int k = 0; k < 7 && hit != null; k++) { if (hit == want) return true; hit = TreeWalker.ControlViewWalker.GetParent(hit); }
        return false;
    }
    static bool Under2(AutomationElement e, AutomationElement box)
    {
        for (int k = 0; k < 14 && e != null; k++) { if (e == box) return true; e = TreeWalker.ControlViewWalker.GetParent(e); }
        return false;
    }
    /// The answer is no other button: a bare box of the same program, or a part lying inside the thing I want.
    static bool Plain(AutomationElement hit, Item want)
    {
        if (hit.Current.ProcessId != want.El.Current.ProcessId) return false;
        System.Windows.Rect q = hit.Current.BoundingRectangle; ControlType t = hit.Current.ControlType;
        if (!q.IsEmpty && want.At.Contains(new Rectangle((int)q.X + 1, (int)q.Y + 1, Math.Max(1, (int)q.Width - 2), Math.Max(1, (int)q.Height - 2)))) return true;
        return t == ControlType.Pane || t == ControlType.Window || t == ControlType.Group || t == ControlType.Custom;
    }
    static bool Smallest(Point p, Item want)
    {
        int mine = want.At.Width * want.At.Height;
        foreach (Item o in Items(Front())) if ((o.Button || o.Field) && o.At.Contains(p) && o.At.Width * o.At.Height < mine && o.At != want.At && Rules.Norm(o.Label) != Rules.Norm(want.Label)) return false;
        return true;
    }
    static Point? Spot(Item i)
    {
        Rectangle a = i.At;
        double[][] t = { new[] { .5, .5 }, new[] { .25, .5 }, new[] { .75, .5 }, new[] { .5, .25 }, new[] { .5, .75 }, new[] { .12, .5 }, new[] { .88, .5 } };
        foreach (double[] f in t)
        {
            Point p = new Point(a.X + (int)(a.Width * f[0]), a.Y + (int)(a.Height * f[1]));
            try
            {
                AutomationElement hit = AutomationElement.FromPoint(new System.Windows.Point(p.X, p.Y));
                if (Under(hit, i.El)) return p;
                // some programs (Paint) answer with the box around the button: fine when nothing smaller of theirs lies there
                if ((Under2(i.El, hit) || Plain(hit, i)) && Stack(Front()).Contains(Win.RootAt(p.X, p.Y)) && Smallest(p, i)) return p;
            }
            catch (Exception) { }
        }
        return null;
    }
    static string Press(Item i, string how)
    {
        Allow(i);
        Point? p = Spot(i);
        if (p == null)
        {
            object o;
            if (how == "tap" && i.El.TryGetCurrentPattern(InvokePattern.Pattern, out o)) { ((InvokePattern)o).Invoke(); return i.Show() + " (asked the program, no finger)"; }
            throw new Stop(1, "something covers it: " + i.Show());
        }
        Mine(p.Value.X, p.Value.Y); At(how, p.Value.X, p.Value.Y);
        return i.Show();
    }
    static void At(string how, int x, int y)
    {
        if (how == "tap" || how == "touch") Win.Fingers(One(x, y), 45, 0);
        else if (how == "hold") Win.Fingers(One(x, y), 900, 0);
        else if (how == "double") { Win.Fingers(One(x, y), 40, 0); Thread.Sleep(70); Win.Fingers(One(x, y), 40, 0); }
        else Win.Click(x, y, how == "right", how == "dclick" ? 2 : 1);
    }
    static double[][][] One(double x, double y) { return new[] { new[] { new[] { x, y } } }; }

    static double[] P(string s)
    {
        string[] a = s.Split(','); double x, y;
        if (a.Length != 2 || !double.TryParse(a[0], NumberStyles.Float, CultureInfo.InvariantCulture, out x) || !double.TryParse(a[1], NumberStyles.Float, CultureInfo.InvariantCulture, out y)) throw new Stop(1, "a point is x,y: " + s);
        return new[] { x, y };
    }
    static Rectangle Area() { Win.RECT b; Win.GetWindowRect(Front(), out b); return Rectangle.Intersect(Rectangle.FromLTRB(b.L, b.T, b.R, b.B), System.Windows.Forms.Screen.PrimaryScreen.WorkingArea); }
    /// What lies at a point: a named risky button or an unnamed one waits for his yes.
    static void AllowAt(double[] p, bool moving)
    {
        if (expected == null) throw new Stop(1, "name the program first: in PROGRAM (or open) in the same call");
        Mine((int)p[0], (int)p[1]);
        Item hit = null;
        foreach (Item i in Items(Front())) if ((i.Button || i.Field) && i.At.Contains((int)p[0], (int)p[1]) && (hit == null || i.At.Width * i.At.Height <= hit.At.Width * hit.At.Height)) hit = i;
        string app = Win.App(Front());
        // a map, a drawing or a page says it can be pressed but has no name: that is a surface, not a button
        if (hit != null && !hit.Field && hit.Label.Trim().Length == 0 && hit.At.Width * hit.At.Height > 60000 && (hit.Type == "group" || hit.Type == "custom" || hit.Type == "pane" || hit.Type == "image" || hit.Type == "document")) hit = null;
        if (hit == null) { if (Rules.Sys(app) && !approved) throw new Stop(3, "NEEDS_APPROVAL system window"); return; }
        if (moving && hit.Row && !approved) throw new Stop(3, "NEEDS_APPROVAL moving a row or a file: " + hit.Show());
        Allow(hit);
    }

    static string TouchAt(string how, string x) { double[] p = P(x); AllowAt(p, false); At(how, (int)p[0], (int)p[1]); return ""; }

    static double[][] Dense(double[][] q, double gap)
    {
        List<double[]> l = new List<double[]>(); l.Add(q[0]);
        for (int k = 1; k < q.Length; k++)
        {
            double dx = q[k][0] - q[k - 1][0], dy = q[k][1] - q[k - 1][1]; int n = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(dx * dx + dy * dy) / gap));
            for (int s = 1; s <= n; s++) l.Add(new[] { q[k - 1][0] + dx * s / n, q[k - 1][1] + dy * s / n });
        }
        return l.ToArray();
    }
    static string Stroke(string c, string x, bool mouse)
    {
        double[][] q = x.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(P).ToArray();
        if (q.Length < 2 || c == "swipe" && q.Length != 2) throw new Stop(1, "give points: x,y x,y");
        AllowAt(q[0], c != "swipe"); foreach (double[] p in q) Mine((int)p[0], (int)p[1]);
        double len = 0; for (int k = 1; k < q.Length; k++) len += Math.Sqrt(Math.Pow(q[k][0] - q[k - 1][0], 2) + Math.Pow(q[k][1] - q[k - 1][1], 2));
        double[][] d = Dense(q, c == "swipe" ? Math.Max(12, len / 14) : c == "drag" ? 12 : 14);
        if (mouse) Win.MousePath(d, c == "swipe" ? 6 : 4); else Win.Fingers(new[] { d }, c == "drag" ? 700 : 15, 7);
        return "";
    }
    static string Two(string c, string x)
    {
        string[] a = x.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        Rectangle w = Area(); double cx = w.X + w.Width / 2.0, cy = w.Y + w.Height / 2.0, v = c == "zoom" ? 2 : c == "turn" ? 90 : 250;
        if (a.Length == 0) throw new Stop(1, c + " needs a direction");
        for (int k = 1; k < a.Length; k++) if (a[k].Contains(",")) { double[] p = P(a[k]); cx = p[0]; cy = p[1]; } else v = double.Parse(a[k], CultureInfo.InvariantCulture);
        double room = Math.Min(Math.Min(cx - w.X, w.Right - cx), Math.Min(cy - w.Y, w.Bottom - cy)) - 12;
        if (room < 60) throw new Stop(1, "too close to the edge for two fingers");
        AllowAt(new[] { cx, cy }, false);
        const int N = 32; double[][][] f = { new double[N][], new double[N][] };
        double big = Math.Min(room, 330);
        for (int s = 0; s < N; s++)
        {
            double t = s / (N - 1.0); t = t * t * (3 - 2 * t);
            double r = big * .6, ang = -0.7, ox = 0, oy = 0;
            if (c == "zoom") { if (v < 1.1 || v > 5) throw new Stop(1, "zoom 1.1 to 5"); bool zin = a[0] == "in"; double r0 = zin ? big / v : big, r1 = zin ? big : big / v; r = r0 + (r1 - r0) * t; }
            else if (c == "turn") ang += (a[0] == "left" ? -1 : 1) * v * Math.PI / 180 * t;
            else { ang = 0; r = Math.Min(90, big); oy = (a[0] == "up" ? -1 : 1) * Math.Min(v, room) * (t - .5); }
            f[0][s] = new[] { cx + ox + r * Math.Cos(ang), cy + oy + r * Math.Sin(ang) };
            f[1][s] = new[] { cx + ox - r * Math.Cos(ang), cy + oy - r * Math.Sin(ang) };
        }
        foreach (double[][] g in f) { Mine((int)g[0][0], (int)g[0][1]); Mine((int)g[N - 1][0], (int)g[N - 1][1]); }
        Win.Fingers(f, 30, 12);
        return "";
    }

    // ---------------------------------------------------------------- writing
    static Item Field()
    {
        int end = Environment.TickCount + 1500;
        for (; ; )
        {
            List<Item> f = Items(Front()).Where(delegate(Item i) { return i.Field && i.Enabled; }).ToList();
            Item on = f.FirstOrDefault(delegate(Item i) { return i.Focused; });
            if (on != null) return on;
            if (f.Count == 1) { Press(f[0], "tap"); Thread.Sleep(120); return f[0]; }
            if (Environment.TickCount > end) throw new Stop(1, f.Count == 0 ? "no field to write in" : f.Count + " fields and none is focused: tap one first");
            Thread.Sleep(80);
        }
    }
    static string Text(AutomationElement e)
    {
        object o;
        try { if (e.TryGetCurrentPattern(ValuePattern.Pattern, out o)) return ((ValuePattern)o).Current.Value ?? ""; } catch (Exception) { }
        try { if (e.TryGetCurrentPattern(TextPattern.Pattern, out o)) return ((TextPattern)o).DocumentRange.GetText(20000); } catch (Exception) { }
        return null;
    }
    static string Plain(string s) { StringBuilder b = new StringBuilder(); foreach (char c in s ?? "") if (!char.IsWhiteSpace(c) && c != 0xFFFC && c != 0x200B) b.Append(c); return b.ToString(); }
    static string Write(string text, bool add)
    {
        Item f = Field(); IntPtr h = Front(); string app = Win.App(h);
        if (Rules.Sys(app) && !approved) throw new Stop(3, "NEEDS_APPROVAL writing in " + app);
        string was = Text(f.El);
        if (!add)
        {
            if (was != null && (f.Editor || was.Length > 200) && Plain(was).Length > 0 && !approved) throw new Stop(3, "NEEDS_APPROVAL this replaces " + was.Length + " characters already written: use add");
            Win.Combo("ctrl+a"); Thread.Sleep(30); if (text.Length == 0) Win.Combo("delete");
        }
        text = text.Replace("\\n", "\n");
        for (int k = 0; k < text.Length; k++)
        {
            if (k % 12 == 0) { if (Win.GetForegroundWindow() != h) throw new Stop(1, "another window came to the front after " + k + " characters"); }
            if (text[k] == '\n') Win.Combo("shift+enter"); else Win.Char(text[k]);
            Thread.Sleep(2);
        }
        string want = Plain((add ? was : "") + text);
        for (int k = 0; k < 15; k++)
        {
            Thread.Sleep(60); string now = Text(f.El);
            if (now == null) return "written, but this program does not let me read it back: look at it";
            if (Plain(now) == want || add && Plain(now).Contains(Plain(text)) && Plain(now).Length == want.Length) return text.Length == 0 ? "empty" : "read back the same";
        }
        string got = Text(f.El) ?? ""; throw new Stop(1, "the text there is different: " + (got.Length > 120 ? got.Substring(0, 120) + "…" : got));
    }
    static string KeyStep(string combo)
    {
        combo = combo.Trim().ToLowerInvariant().Replace(" ", ""); IntPtr h = Front();
        Item f = Items(h).FirstOrDefault(delegate(Item i) { return i.Focused; });
        string why = Rules.RiskKey(Win.App(h), combo, f == null ? "" : f.Label, f == null ? "" : f.Id, f != null && f.Field);
        if (why != null && !approved) throw new Stop(3, "NEEDS_APPROVAL " + why + " in " + Win.App(h) + (f == null ? "" : ", focus on " + f.Show()));
        Win.Combo(combo); return "";
    }
}
