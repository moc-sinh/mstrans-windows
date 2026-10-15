using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;

// Probe v4: container-scoped incremental reading on the live Zalo window, located from its HWND by
// geometric descent (no focus change). Read-only; text is reported as lengths only.
static class P
{
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc cb, IntPtr l);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
    delegate bool EnumWindowsProc(IntPtr h, IntPtr l);
    static string Cls(IntPtr h) { var sb = new StringBuilder(256); GetClassName(h, sb, 256); return sb.ToString(); }
    static string Title(IntPtr h) { var sb = new StringBuilder(256); GetWindowText(h, sb, 256); return sb.ToString(); }
    static string Proc(IntPtr h) { GetWindowThreadProcessId(h, out uint pid); try { return Process.GetProcessById((int)pid).ProcessName; } catch { return "?"; } }
    static string Ct(AutomationElement e) { try { return e.Current.ControlType.ProgrammaticName.Replace("ControlType.", ""); } catch { return "?"; } }
    static string R(System.Windows.Rect r) => (int)r.X + "," + (int)r.Y + " " + (int)r.Width + "x" + (int)r.Height;

    static List<AutomationElement> Kids(AutomationElement e, int max = 200)
    {
        var list = new List<AutomationElement>();
        try { var c = TreeWalker.ControlViewWalker.GetFirstChild(e); while (c != null && list.Count < max) { list.Add(c); c = TreeWalker.ControlViewWalker.GetNextSibling(c); } } catch { }
        return list;
    }

    static int CountSubtree(AutomationElement root, CacheRequest sub)
    {
        int n = 0;
        using (sub.Activate())
        {
            var u = root.GetUpdatedCache(sub); var st = new Stack<AutomationElement>(); st.Push(u);
            while (st.Count > 0) { var e = st.Pop(); n++; try { foreach (AutomationElement k in e.CachedChildren) st.Push(k); } catch { } }
        }
        return n;
    }

    // UIA2 (managed) view of the same WhatsApp window, to compare with wa3.
    static void Wa2()
    {
        IntPtr wa = IntPtr.Zero;
        EnumWindows((h, _) => { if (IsWindowVisible(h) && Proc(h) == "WhatsApp.Root" && Cls(h) == "WinUIDesktopWin32WindowClass") wa = h; return true; }, IntPtr.Zero);
        if (wa == IntPtr.Zero) { Console.WriteLine("no WhatsApp window"); return; }
        var sw = Stopwatch.StartNew();
        foreach (var (name, walker) in new[] { ("Raw", TreeWalker.RawViewWalker), ("Control", TreeWalker.ControlViewWalker) })
        {
            int n = 0, maxD = 0; var st = new Stack<(AutomationElement, int)>(); st.Push((AutomationElement.FromHandle(wa), 0)); long t = sw.ElapsedMilliseconds;
            while (st.Count > 0 && n < 4000 && sw.ElapsedMilliseconds - t < 20000)
            {
                var (e, d) = st.Pop(); n++; maxD = Math.Max(maxD, d);
                try { var c = walker.GetFirstChild(e); while (c != null) { st.Push((c, d + 1)); c = walker.GetNextSibling(c); } } catch { }
            }
            Console.WriteLine("UIA2 " + name + "View: nodes=" + n + " maxDepth=" + maxD + " ms=" + (sw.ElapsedMilliseconds - t));
        }
    }

    static void Main(string[] args)
    {
        SetProcessDpiAwarenessContext(new IntPtr(-4)); // PER_MONITOR_AWARE_V2
        if (args.Length > 0 && args[0] == "wa3") { if (args.Length > 1 && args[1] == "tree") Wa3.Tree(); else if (args.Length > 1 && args[1] == "rows") Wa3.Rows(); else if (args.Length > 1 && args[1] == "sel") Wa3.Sel(args.Length > 2 && args[2] == "test"); else Wa3.Run(); return; }
        if (args.Length > 0 && args[0] == "wa2") { Wa2(); return; }
        var sw = Stopwatch.StartNew();
        IntPtr zalo = IntPtr.Zero;
        EnumWindows((h, _) => { if (IsWindowVisible(h) && Proc(h) == "Zalo" && Cls(h) == "Chrome_WidgetWin_1" && Title(h) == "Zalo") zalo = h; return true; }, IntPtr.Zero);
        if (zalo == IntPtr.Zero) { Console.WriteLine("no Zalo window"); return; }
        GetWindowRect(zalo, out var wr);
        int W = wr.R - wr.L, H = wr.B - wr.T;
        Console.WriteLine("Zalo hwnd=" + zalo + " rect(physical)=" + wr.L + "," + wr.T + " " + W + "x" + H);
        var root = AutomationElement.FromHandle(zalo);
        Console.WriteLine("root " + Ct(root) + " " + R(root.Current.BoundingRectangle));

        // Geometric descent toward the chat-area point (55% x, 45% y).
        double px = wr.L + W * 0.55, py = wr.T + H * 0.45;
        long t = sw.ElapsedMilliseconds;
        var ancestors = new List<(AutomationElement el, int kids, System.Windows.Rect r)>();
        AutomationElement cur = root; int visited = 0;
        for (int depth = 0; depth < 40; depth++)
        {
            var kids = Kids(cur); visited += kids.Count;
            ancestors.Add((cur, kids.Count, cur.Current.BoundingRectangle));
            AutomationElement? next = null; double bestArea = double.MaxValue;
            foreach (var k in kids)
            {
                System.Windows.Rect r; try { r = k.Current.BoundingRectangle; } catch { continue; }
                if (r.Width <= 0 || r.Height <= 0) continue;
                if (r.Contains(new System.Windows.Point(px, py)) && r.Width * r.Height < bestArea) { bestArea = r.Width * r.Height; next = k; }
            }
            if (next == null) break;
            cur = next;
        }
        Console.WriteLine("descent: " + ancestors.Count + " levels, " + visited + " children enumerated, " + (sw.ElapsedMilliseconds - t) + " ms");
        foreach (var (el, k, r) in ancestors) Console.WriteLine("  " + Ct(el) + " kids=" + k + " rect=" + R(r));
        AutomationElement? container = null;
        for (int i = ancestors.Count - 1; i >= 0; i--)
        {
            var (el, k, r) = ancestors[i];
            if (k >= 4 && r.Width >= W * 0.35 && r.Height >= H * 0.5) { container = el; break; }
        }
        if (container == null) { Console.WriteLine("no container by geometry"); return; }
        Console.WriteLine("CONTAINER: " + Ct(container) + " rect=" + R(container.Current.BoundingRectangle));

        var cr = new CacheRequest();
        cr.TreeScope = TreeScope.Children;
        cr.Add(AutomationElement.BoundingRectangleProperty); cr.Add(AutomationElement.ControlTypeProperty); cr.Add(AutomationElement.RuntimeIdProperty);
        cr.AutomationElementMode = AutomationElementMode.Full;
        List<AutomationElement> bubbles = new();
        for (int rep = 0; rep < 3; rep++)
        {
            t = sw.ElapsedMilliseconds;
            try
            {
                using (cr.Activate())
                {
                    var upd = container.GetUpdatedCache(cr);
                    bubbles = new List<AutomationElement>();
                    foreach (AutomationElement b in upd.CachedChildren) bubbles.Add(b);
                }
                Console.WriteLine("Children cache #" + rep + ": " + bubbles.Count + " bubbles in " + (sw.ElapsedMilliseconds - t) + " ms");
            }
            catch (Exception ex) { Console.WriteLine("Children cache failed " + ex.GetType().Name + " " + (sw.ElapsedMilliseconds - t) + " ms"); }
        }
        if (bubbles.Count == 0) { Console.WriteLine("no bubbles"); return; }
        int visible = 0; foreach (var b in bubbles) { var r = b.Cached.BoundingRectangle; if (r.Bottom > wr.T && r.Top < wr.B) visible++; }
        Console.WriteLine("  visible bubbles=" + visible + " first=" + R(bubbles[0].Cached.BoundingRectangle) + " last=" + R(bubbles[^1].Cached.BoundingRectangle));

        var textCr = new CacheRequest();
        textCr.TreeScope = TreeScope.Element;
        textCr.Add(AutomationElement.NameProperty); textCr.Add(AutomationElement.BoundingRectangleProperty);
        textCr.AutomationElementMode = AutomationElementMode.None;
        var textCond = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text);
        int done = 0;
        for (int i = bubbles.Count - 1; i >= 0 && done < 5; i--)
        {
            var b = bubbles[i]; var r = b.Cached.BoundingRectangle; if (!(r.Bottom > wr.T && r.Top < wr.B)) continue;
            t = sw.ElapsedMilliseconds; int nodes = 0, chars = 0;
            try { using (textCr.Activate()) { var found = b.FindAll(TreeScope.Descendants, textCond); foreach (AutomationElement e in found) { nodes++; try { chars += (e.Cached.Name ?? "").Length; } catch { } } } }
            catch (Exception ex) { Console.WriteLine("  FindAll Text failed " + ex.GetType().Name); }
            Console.WriteLine("  bubble[" + i + "] rect=" + R(r) + " FindAll Text: " + nodes + " nodes, " + chars + " chars, " + (sw.ElapsedMilliseconds - t) + " ms");
            done++;
        }
        var sub = new CacheRequest(); sub.TreeScope = TreeScope.Subtree; sub.Add(AutomationElement.NameProperty); sub.Add(AutomationElement.ControlTypeProperty); sub.Add(AutomationElement.BoundingRectangleProperty); sub.AutomationElementMode = AutomationElementMode.None;
        for (int i = bubbles.Count - 1; i >= 0; i--)
        {
            var b = bubbles[i]; var r = b.Cached.BoundingRectangle; if (!(r.Bottom > wr.T && r.Top < wr.B)) continue;
            t = sw.ElapsedMilliseconds;
            try { int n = CountSubtree(b, sub); Console.WriteLine("  bubble[" + i + "] Subtree cache: " + n + " nodes in " + (sw.ElapsedMilliseconds - t) + " ms"); }
            catch (Exception ex) { Console.WriteLine("  bubble Subtree failed " + ex.GetType().Name + " " + (sw.ElapsedMilliseconds - t) + " ms"); }
            break;
        }
        t = sw.ElapsedMilliseconds;
        try { int n = CountSubtree(container, sub); Console.WriteLine("Container Subtree cache: " + n + " nodes in " + (sw.ElapsedMilliseconds - t) + " ms"); }
        catch (Exception ex) { Console.WriteLine("Container Subtree failed " + ex.GetType().Name + " " + (sw.ElapsedMilliseconds - t) + " ms"); }
        t = sw.ElapsedMilliseconds;
        try { int nodes = 0, chars = 0; using (textCr.Activate()) { var found = container.FindAll(TreeScope.Descendants, textCond); foreach (AutomationElement e in found) { nodes++; try { chars += (e.Cached.Name ?? "").Length; } catch { } } } Console.WriteLine("Container FindAll Text: " + nodes + " nodes, " + chars + " chars in " + (sw.ElapsedMilliseconds - t) + " ms"); }
        catch (Exception ex) { Console.WriteLine("Container FindAll Text failed " + ex.GetType().Name); }

        // Compose box by geometric descent to a point near the bottom of the chat column.
        double cx = wr.L + W * 0.55, cy = wr.B - 60;
        t = sw.ElapsedMilliseconds; cur = root; AutomationElement? edit = null; int enumd = 0;
        for (int depth = 0; depth < 40 && edit == null; depth++)
        {
            var kids = Kids(cur); enumd += kids.Count; AutomationElement? next = null; double bestArea = double.MaxValue;
            foreach (var k in kids)
            {
                System.Windows.Rect r; try { r = k.Current.BoundingRectangle; } catch { continue; }
                if (r.Width <= 0 || r.Height <= 0 || !r.Contains(new System.Windows.Point(cx, cy))) continue;
                if (Ct(k) == "Edit") { edit = k; break; }
                if (r.Width * r.Height < bestArea) { bestArea = r.Width * r.Height; next = k; }
            }
            if (edit != null || next == null) break;
            cur = next;
        }
        if (edit != null && edit.TryGetCurrentPattern(ValuePattern.Pattern, out object vp))
            Console.WriteLine("Compose Edit: rect=" + R(edit.Current.BoundingRectangle) + " value len=" + ((ValuePattern)vp).Current.Value.Length + " found after enumerating " + enumd + " children in " + (sw.ElapsedMilliseconds - t) + " ms");
        else Console.WriteLine("Compose Edit not found (enumerated " + enumd + ", " + (sw.ElapsedMilliseconds - t) + " ms); last=" + Ct(cur) + " " + R(cur.Current.BoundingRectangle));
        Console.WriteLine("total " + sw.ElapsedMilliseconds + " ms");
    }
}
