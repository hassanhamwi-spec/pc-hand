using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Automation;

class Item
{
    public string Label = "", Type = "", Id = ""; public Rectangle At; public AutomationElement El;
    public bool Button, Field, Password, Row, Toggle, On, Selected, Enabled = true, Focused, Editor;
    public string Show()
    {
        string l = Label.Replace('\r', ' ').Replace('\n', ' ').Trim(); if (l.Length > 110) l = l.Substring(0, 110) + "…";
        return (Field ? "[field] " : Button ? "[" + Type + "] " : "") + (Toggle ? (On ? "[on] " : "[off] ") : "") + (Selected ? "[selected] " : "") + (Enabled ? "" : "[grey] ") + l
            + (Id.Length > 0 && Id.Length < 40 && (Button || Field) ? "  id:" + Id : "") + "  " + (At.X + At.Width / 2) + "," + (At.Y + At.Height / 2);
    }
}

partial class Hand
{
    // ---------------------------------------------------------------- the eye
    static readonly CacheRequest cache = MakeCache();
    static CacheRequest MakeCache()
    {
        CacheRequest c = new CacheRequest();
        foreach (AutomationProperty p in new[] { AutomationElement.NameProperty, AutomationElement.ControlTypeProperty, AutomationElement.AutomationIdProperty,
            AutomationElement.BoundingRectangleProperty, AutomationElement.IsEnabledProperty, AutomationElement.IsPasswordProperty, AutomationElement.HasKeyboardFocusProperty,
            AutomationElement.IsInvokePatternAvailableProperty, AutomationElement.IsTogglePatternAvailableProperty, AutomationElement.IsSelectionItemPatternAvailableProperty,
            AutomationElement.IsExpandCollapsePatternAvailableProperty, AutomationElement.IsScrollPatternAvailableProperty, AutomationElement.ClassNameProperty,
            AutomationElement.IsValuePatternAvailableProperty, AutomationElement.IsKeyboardFocusableProperty,
            TogglePattern.ToggleStateProperty, SelectionItemPattern.IsSelectedProperty, ValuePattern.ValueProperty, ValuePattern.IsReadOnlyProperty, ScrollPattern.VerticallyScrollableProperty })
            c.Add(p);
        c.TreeScope = TreeScope.Subtree;
        c.TreeFilter = new AndCondition(new PropertyCondition(AutomationElement.IsControlElementProperty, true), new PropertyCondition(AutomationElement.IsOffscreenProperty, false));
        c.AutomationElementMode = AutomationElementMode.Full;
        return c;
    }
    static T Get<T>(AutomationElement e, AutomationProperty p, T other)
    {
        try { object o = e.GetCachedPropertyValue(p, true); return o is T ? (T)o : other; } catch (Exception) { return other; }
    }

    static IntPtr Front(bool guard = true)
    {
        IntPtr h = IntPtr.Zero;
        for (int k = 0; k < 20 && (h = Win.GetForegroundWindow()) == IntPtr.Zero; k++) Thread.Sleep(50);
        if (h == IntPtr.Zero) throw new Stop(4, "no window in front: the PC may be locked");
        if (!guard) return h;
        string app = Win.App(h);
        if (Rules.Blocked(app + " | " + Win.Title(h))) throw new Stop(4, "BLOCKED: a private or sign-in window is in front (" + app + ")");
        if (expected != null && !Same(h, expected)) throw new Stop(1, "in front is " + app + ", not " + expected);
        return h;
    }
    static bool Same(IntPtr h, string want)
    {
        string app = Win.App(h);
        return app.Equals(want, StringComparison.OrdinalIgnoreCase) || Rules.Match(app, want) > 0 || Rules.Match(Win.Title(h), want) > 0;
    }

    /// The front window, and any menu or small window of the same program lying over it.
    static List<IntPtr> Stack(IntPtr h)
    {
        List<IntPtr> r = new List<IntPtr>(); uint pid = Win.AppPid(h), raw = Win.Pid(h);
        foreach (IntPtr t in Win.Tops()) { if (t == h) break; uint q = Win.Pid(t); if (q == pid || q == raw) r.Add(t); }
        r.Add(h); return r;
    }

    static List<Item> Items(IntPtr h)
    {
        List<Item> r = new List<Item>();
        foreach (IntPtr w in Stack(h))
        {
            Win.RECT b; Win.GetWindowRect(w, out b);
            try { Walk(AutomationElement.FromHandle(w).GetUpdatedCache(cache), r, Rectangle.Intersect(Rectangle.FromLTRB(b.L, b.T, b.R, b.B), System.Windows.Forms.SystemInformation.VirtualScreen), 0); }
            catch (ElementNotAvailableException) { }
            catch (COMException) { }
        }
        HashSet<string> seen = new HashSet<string>(); r.RemoveAll(delegate(Item i) { return !i.Password && !seen.Add(i.Type + i.At + i.Label); });     // floating bars are listed under several windows
        foreach (Item i in r) if (i.Password) throw new Stop(4, "BLOCKED: a password field is on the screen");
        foreach (Item i in r) if (i.Field && Rules.AddressBar(i.Label) && Rules.Blocked(i.Label)) throw new Stop(4, "BLOCKED: a sign-in or bank page");
        return r;
    }

    static void Walk(AutomationElement e, List<Item> r, Rectangle win, int depth)
    {
        if (depth > 60 || r.Count > 3000) return;
        ControlType ct = Get<ControlType>(e, AutomationElement.ControlTypeProperty, ControlType.Custom);
        System.Windows.Rect q = Get(e, AutomationElement.BoundingRectangleProperty, System.Windows.Rect.Empty);
        Item i = new Item(); i.El = e;
        i.Type = ct.ProgrammaticName.Replace("ControlType.", "").ToLowerInvariant();
        i.Id = Get(e, AutomationElement.AutomationIdProperty, "") ?? "";
        i.Label = Get(e, AutomationElement.NameProperty, "") ?? "";
        i.Enabled = Get(e, AutomationElement.IsEnabledProperty, true);
        i.Focused = Get(e, AutomationElement.HasKeyboardFocusProperty, false);
        i.Password = Get(e, AutomationElement.IsPasswordProperty, false);
        bool val = Get(e, AutomationElement.IsValuePatternAvailableProperty, false), ro = val && Get(e, ValuePattern.IsReadOnlyProperty, false);
        i.Editor = ct == ControlType.Document && !ro && (val || Get(e, AutomationElement.ClassNameProperty, "").StartsWith("RichEdit", StringComparison.Ordinal));
        i.Field = (ct == ControlType.Edit && !ro) || i.Editor || ct == ControlType.ComboBox && val && !ro;
        i.Toggle = Get(e, AutomationElement.IsTogglePatternAvailableProperty, false);
        if (i.Toggle) i.On = Get(e, TogglePattern.ToggleStateProperty, ToggleState.Off) == ToggleState.On;
        i.Selected = Get(e, AutomationElement.IsSelectionItemPatternAvailableProperty, false) && Get(e, SelectionItemPattern.IsSelectedProperty, false);
        i.Row = ct == ControlType.ListItem || ct == ControlType.TreeItem || ct == ControlType.DataItem;
        i.Button = !i.Field && (i.Row || ct == ControlType.Button || ct == ControlType.Hyperlink || ct == ControlType.MenuItem || ct == ControlType.TabItem || ct == ControlType.CheckBox
            || ct == ControlType.RadioButton || ct == ControlType.SplitButton || ct == ControlType.ComboBox || i.Toggle || Get(e, AutomationElement.IsInvokePatternAvailableProperty, false));
        if (i.Field && val && !i.Password) { string v = Get(e, ValuePattern.ValueProperty, "") ?? ""; if (v.Length > 0 && v != i.Label) i.Label = i.Label.Length > 0 ? i.Label + " | " + v : v; }
        if (!q.IsEmpty && q.Width >= 1 && q.Height >= 1 && !double.IsInfinity(q.Width))
        {
            i.At = Rectangle.Intersect(new Rectangle((int)q.X, (int)q.Y, (int)q.Width, (int)q.Height), win);
            if (i.At.Width > 1 && i.At.Height > 1 && (i.Button || i.Field || i.Password || i.Label.Trim().Length > 0) && ct != ControlType.Window && depth > 0) r.Add(i);
        }
        foreach (AutomationElement c in e.CachedChildren) Walk(c, r, win, depth + 1);
    }
}
