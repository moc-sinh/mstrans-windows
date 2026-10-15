using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Interop.UIAutomationClient;

// Probe "wa3": WhatsApp Desktop (WinUI 3 + WebView2) through UIA3 COM (CUIAutomation8) instead of the
// managed UIA2 client, before and after nudging Chromium accessibility with WM_GETOBJECT /
// AccessibleObjectFromWindow on the WebView2 HWNDs. Read-only, no focus change; names are reported as lengths.
static class Wa3
{
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent, EnumProc cb, IntPtr l);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr result);
    [DllImport("oleacc.dll")] static extern int AccessibleObjectFromWindow(IntPtr h, uint id, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object acc);
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
    delegate bool EnumProc(IntPtr h, IntPtr l);

    const uint WM_GETOBJECT = 0x003D, SMTO_ABORTIFHUNG = 2;
    const int OBJID_CLIENT = -4, UiaRootObjectId = -25;

    static string Cls(IntPtr h) { var sb = new StringBuilder(256); GetClassName(h, sb, 256); return sb.ToString(); }
    static string Proc(IntPtr h) { GetWindowThreadProcessId(h, out uint pid); try { return Process.GetProcessById((int)pid).ProcessName; } catch { return "?"; } }

    static readonly Dictionary<int, string> Types = new()
    {
        [50000] = "Button", [50004] = "Edit", [50005] = "Hyperlink", [50006] = "Image", [50007] = "ListItem", [50008] = "List",
        [50010] = "MenuBar", [50011] = "MenuItem", [50020] = "Text", [50025] = "Custom", [50026] = "Group", [50030] = "Document",
        [50032] = "Window", [50033] = "Pane", [50037] = "TitleBar", [50021] = "ToolBar", [50018] = "Tab", [50019] = "TabItem", [50028] = "DataGrid", [50029] = "DataItem", [50038] = "Separator", [50015] = "Slider", [50036] = "Table", [50014] = "ScrollBar",
    };
    static string Ct(IUIAutomationElement e) { try { int t = e.CurrentControlType; return Types.TryGetValue(t, out var n) ? n : t.ToString(); } catch { return "?"; } }
    static string Rc(IUIAutomationElement e) { try { var r = e.CurrentBoundingRectangle; return r.left + "," + r.top + " " + (r.right - r.left) + "x" + (r.bottom - r.top); } catch { return "?"; } }
    static string S(Func<string> f) { try { return f() ?? ""; } catch { return "?"; } }
    // Structural strings only (class, automation id, framework); anything long could be content, so length only.
    static string Safe(string s) => s.Length <= 40 ? s : "len" + s.Length;

    static int Walk(IUIAutomation uia, IUIAutomationElement root, string label, int printDepth, int maxNodes = 4000, int budgetMs = 20000)
    {
        var walker = uia.RawViewWalker;
        var sw = Stopwatch.StartNew();
        var stack = new Stack<(IUIAutomationElement el, int depth)>();
        stack.Push((root, 0));
        int n = 0, maxDepth = 0, named = 0, nameChars = 0;
        var types = new Dictionary<string, int>();
        while (stack.Count > 0 && n < maxNodes && sw.ElapsedMilliseconds < budgetMs)
        {
            var (el, d) = stack.Pop(); n++; maxDepth = Math.Max(maxDepth, d);
            string t = Ct(el); types[t] = types.GetValueOrDefault(t) + 1;
            string name = S(() => el.CurrentName); if (name.Length > 0) { named++; nameChars += name.Length; }
            var kids = new List<IUIAutomationElement>();
            try { var c = walker.GetFirstChildElement(el); while (c != null && kids.Count < 500) { kids.Add(c); c = walker.GetNextSiblingElement(c); } } catch (Exception ex) { Console.WriteLine("    walk error " + ex.GetType().Name + " 0x" + ex.HResult.ToString("X")); }
            if (d <= printDepth)
                Console.WriteLine("    " + new string(' ', d * 2) + t + " cls=" + Safe(S(() => el.CurrentClassName)) + " aid=" + Safe(S(() => el.CurrentAutomationId))
                    + " fw=" + S(() => el.CurrentFrameworkId) + " name.len=" + name.Length + " kids=" + kids.Count + " rect=" + Rc(el));
            for (int i = kids.Count - 1; i >= 0; i--) stack.Push((kids[i], d + 1));
        }
        Console.WriteLine("  [" + label + "] nodes=" + n + " maxDepth=" + maxDepth + " named=" + named + " nameChars=" + nameChars + " ms=" + sw.ElapsedMilliseconds
            + (stack.Count > 0 ? " (stopped, " + stack.Count + " pending)" : ""));
        Console.WriteLine("    types: " + string.Join(" ", types.OrderByDescending(kv => kv.Value).Select(kv => kv.Key + "=" + kv.Value)));
        return n;
    }

    // "wa3 tree": skeleton under each web Document (one tree copy, via Chrome_WidgetWin_0): containers and rows only.
    public static void Tree()
    {
        IntPtr wa = IntPtr.Zero, cw = IntPtr.Zero;
        EnumWindows((h, _) => { if (IsWindowVisible(h) && Proc(h) == "WhatsApp.Root" && Cls(h) == "WinUIDesktopWin32WindowClass") wa = h; return true; }, IntPtr.Zero);
        if (wa == IntPtr.Zero) { Console.WriteLine("no WhatsApp window"); return; }
        EnumChildWindows(wa, (h, _) => { if (Cls(h) == "Chrome_WidgetWin_0") cw = h; return true; }, IntPtr.Zero);
        var uia = new CUIAutomation8();
        var sw = Stopwatch.StartNew();
        var host = uia.ElementFromHandle(cw);
        var docs = host.FindAll(TreeScope.TreeScope_Descendants, uia.CreatePropertyCondition(30003, 50030));
        Console.WriteLine("documents=" + docs.Length + " in " + sw.ElapsedMilliseconds + " ms");
        var walker = uia.RawViewWalker;
        for (int i = 0; i < docs.Length; i++)
        {
            var doc = docs.GetElement(i);
            Console.WriteLine("DOC[" + i + "] rect=" + Rc(doc) + " name.len=" + S(() => doc.CurrentName).Length);
            var st = new Stack<(IUIAutomationElement, int, string)>(); st.Push((doc, 0, ""));
            int n = 0;
            while (st.Count > 0 && n < 3000)
            {
                var (el, d, path) = st.Pop(); n++;
                var kids = new List<IUIAutomationElement>();
                try { var c = walker.GetFirstChildElement(el); while (c != null && kids.Count < 300) { kids.Add(c); c = walker.GetNextSiblingElement(c); } } catch { }
                string t = Ct(el);
                bool show = kids.Count >= 3 || t is "DataItem" or "DataGrid" or "Edit" or "List" or "ListItem" or "Table";
                if (show)
                {
                    string role = S(() => (string)el.GetCurrentPropertyValue(30101));
                    Console.WriteLine("  " + path + " " + t + " role=" + Safe(role) + " aid=" + Safe(S(() => el.CurrentAutomationId)) + " name.len=" + S(() => el.CurrentName).Length
                        + " kids=" + kids.Count + " rect=" + Rc(el) + " text=" + Pat(el, 10014) + " value=" + Pat(el, 10002));
                }
                if (t == "DataItem") continue; // rows: do not descend (content)
                for (int k = kids.Count - 1; k >= 0; k--) st.Push((kids[k], d + 1, path + "/" + k));
            }
            Console.WriteLine("  visited=" + n + " total ms=" + sw.ElapsedMilliseconds);
        }
    }
    // "wa3 rows": message rows under aid=main, their inner skeleton (types/classes, name lengths) and read cost.
    public static void Rows()
    {
        IntPtr wa = IntPtr.Zero, cw = IntPtr.Zero;
        EnumWindows((h, _) => { if (IsWindowVisible(h) && Proc(h) == "WhatsApp.Root" && Cls(h) == "WinUIDesktopWin32WindowClass") wa = h; return true; }, IntPtr.Zero);
        EnumChildWindows(wa, (h, _) => { if (Cls(h) == "Chrome_WidgetWin_0") cw = h; return true; }, IntPtr.Zero);
        var uia = new CUIAutomation8();
        var sw = Stopwatch.StartNew();
        var host = uia.ElementFromHandle(cw);
        var doc0 = host.FindFirst(TreeScope.TreeScope_Descendants, uia.CreatePropertyCondition(30003, 50030));
        Console.WriteLine("doc found=" + (doc0 != null) + " in " + sw.ElapsedMilliseconds + " ms");
        var main = doc0?.FindFirst(TreeScope.TreeScope_Descendants, uia.CreatePropertyCondition(30011, "main"));
        if (main == null && doc0 != null)
        {   // fall back: manual walk for aid=main
            var q = new Queue<IUIAutomationElement>(); q.Enqueue(doc0); int seen = 0;
            while (q.Count > 0 && main == null && seen < 3000) { var e = q.Dequeue(); seen++; if (S(() => e.CurrentAutomationId) == "main") { main = e; break; } var c = uia.RawViewWalker.GetFirstChildElement(e); while (c != null) { q.Enqueue(c); c = uia.RawViewWalker.GetNextSiblingElement(c); } }
            Console.WriteLine("manual walk seen=" + seen);
        }
        Console.WriteLine("main found=" + (main != null) + " in " + sw.ElapsedMilliseconds + " ms rect=" + (main == null ? "" : Rc(main)));
        if (main == null) return;
        IUIAutomationElement? banner = null;
        for (var c0 = uia.RawViewWalker.GetFirstChildElement(main); c0 != null; c0 = uia.RawViewWalker.GetNextSiblingElement(c0))
        {
            var cc = c0; string role = S(() => Convert.ToString(cc.GetCurrentPropertyValue(30101)) ?? "");
            Console.WriteLine("  main child " + Ct(cc) + " role=" + role + " rect=" + Rc(cc));
            if (role == "banner" && banner == null) banner = cc;
        }
        if (banner != null)
        {
            var tpb = (IUIAutomationTextPattern)doc0!.GetCurrentPattern(10014);
            Console.WriteLine("banner shape: " + Shape(tpb.RangeFromChild(banner).GetText(-1)));
            var q2 = new Stack<(IUIAutomationElement, int)>(); q2.Push((banner, 0));
            while (q2.Count > 0)
            {
                var (e, d) = q2.Pop();
                Console.WriteLine("    " + new string(' ', d * 2) + Ct(e) + " role=" + Safe(S(() => Convert.ToString(e.GetCurrentPropertyValue(30101)) ?? "")) + " name.len=" + S(() => e.CurrentName).Length + " rect=" + Rc(e));
                var l = new List<IUIAutomationElement>();
                for (var c = uia.RawViewWalker.GetFirstChildElement(e); c != null; c = uia.RawViewWalker.GetNextSiblingElement(c)) l.Add(c);
                for (int k = l.Count - 1; k >= 0; k--) if (d < 7) q2.Push((l[k], d + 1));
            }
        }
        long t = sw.ElapsedMilliseconds;
        var rows = main.FindAll(TreeScope.TreeScope_Descendants, uia.CreatePropertyCondition(30003, 50029));
        Console.WriteLine("rows=" + rows.Length + " FindAll ms=" + (sw.ElapsedMilliseconds - t));
        var doc = host.FindFirst(TreeScope.TreeScope_Descendants, uia.CreatePropertyCondition(30003, 50030));
        try
        {
            var tp = (IUIAutomationTextPattern)doc.GetCurrentPattern(10014);
            Console.WriteLine("Document TextPattern=" + (tp != null) + (tp == null ? "" : " selection ranges=" + tp.GetSelection().Length + " sel.len=" + (tp.GetSelection().Length > 0 ? tp.GetSelection().GetElement(0).GetText(-1).Length : 0)));
        }
        catch (Exception ex) { Console.WriteLine("Document TextPattern error " + ex.GetType().Name); }
        var walker = uia.RawViewWalker;
        var cr = uia.CreateCacheRequest(); cr.TreeScope = TreeScope.TreeScope_Subtree;
        foreach (int pid in new[] { 30005, 30003, 30012, 30001 }) cr.AddProperty(pid); // Name, ControlType, ClassName, BoundingRectangle
        int show = Environment.GetEnvironmentVariable("WA3_ROWS") is string rs ? int.Parse(rs) : 4;
        for (int i = rows.Length - 1; i >= Math.Max(0, rows.Length - show); i--)
        {
            var row = rows.GetElement(i);
            Console.WriteLine("ROW[" + i + "] rect=" + Rc(row));
            t = sw.ElapsedMilliseconds;
            var cached = row.BuildUpdatedCache(cr);
            long cacheMs = sw.ElapsedMilliseconds - t;
            int n = 0, chars = 0, allChars = 0, bl = int.MaxValue, bR = int.MinValue; var hist = new SortedDictionary<string, int>();
            var st = new Stack<(IUIAutomationElement, int)>(); st.Push((cached, 0));
            while (st.Count > 0)
            {
                var (el, d) = st.Pop(); n++;
                string name = S(() => el.CachedName); string cls = S(() => el.CachedClassName);
                int ct = 0; try { ct = el.CachedControlType; } catch { }
                if (ct == 50020) chars += name.Length; allChars += name.Length;
                string tk = Types.TryGetValue(ct, out var tn0) ? tn0 : ct.ToString(); hist[tk] = hist.GetValueOrDefault(tk) + 1;
                var kids = el.GetCachedChildren();
                int kc = kids?.Length ?? 0;
                try { var br = el.CachedBoundingRectangle; var rr = cached.CachedBoundingRectangle; int w = br.right - br.left; if (d >= 1 && w > 0 && w < (rr.right - rr.left) * 0.9) { bl = Math.Min(bl, br.left - rr.left); bR = Math.Max(bR, rr.right - br.right); } } catch { }
                if (d <= 9 && show <= 4) Console.WriteLine("    " + new string(' ', d * 2) + (Types.TryGetValue(ct, out var tn) ? tn : ct.ToString()) + " cls=" + (cls.Length > 90 ? cls[..90] + "…" : cls) + " name.len=" + name.Length + " kids=" + kc);
                for (int k = kc - 1; k >= 0; k--) st.Push((kids.GetElement(k), d + 1));
            }
            int rangeLen = -1; long rt = sw.ElapsedMilliseconds;
            try { var tp2 = (IUIAutomationTextPattern)doc.GetCurrentPattern(10014); var txt = tp2.RangeFromChild(row).GetText(-1); rangeLen = txt.Length; Console.WriteLine("  shape: " + Shape(txt)); } catch (Exception ex) { Console.WriteLine("  RangeFromChild error " + ex.GetType().Name); }
            Console.WriteLine("  bubble minLeftGap=" + bl + " (gap from row left) ; note right gap computed per node max=" + bR);
            Console.WriteLine("  RangeFromChild text.len=" + rangeLen + " ms=" + (sw.ElapsedMilliseconds - rt) + " allNameChars=" + allChars);
            Console.WriteLine("  subtree nodes=" + n + " textChars=" + chars + " cache ms=" + cacheMs + " types=" + string.Join(",", hist.Select(kv => kv.Key + ":" + kv.Value)));
        }
    }
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();

    // "wa3 sel": the Document's current selection, the same calls as WhatsAppWebReader.ReadSelection.
    // Reports length, line shape, rect, whether it sits inside aid=main and whether the app would use it
    // (no U+FFFC left after trimming the ends); never the text. "wa3 sel test" (only while WhatsApp is not in
    // front, so typing is never disturbed) selects the first line, then the whole of the last message row
    // through UIA, reads each back, then collapses the selection to a caret. No focus change, no keys.
    public static void Sel(bool test)
    {
        IntPtr wa = IntPtr.Zero, cw = IntPtr.Zero;
        EnumWindows((h, _) => { if (IsWindowVisible(h) && Proc(h) == "WhatsApp.Root" && Cls(h) == "WinUIDesktopWin32WindowClass") wa = h; return true; }, IntPtr.Zero);
        if (wa == IntPtr.Zero) { Console.WriteLine("no WhatsApp window"); return; }
        EnumChildWindows(wa, (h, _) => { if (Cls(h) == "Chrome_WidgetWin_0") cw = h; return true; }, IntPtr.Zero);
        var uia = new CUIAutomation8();
        var sw = Stopwatch.StartNew();
        var doc = uia.ElementFromHandle(cw).FindFirst(TreeScope.TreeScope_Descendants, uia.CreatePropertyCondition(30003, 50030));
        IUIAutomationElement? main = null; // FindFirst by AutomationId misses it; breadth-first like the reader
        var q = new Queue<IUIAutomationElement>(); if (doc != null) q.Enqueue(doc);
        for (int seen = 0; q.Count > 0 && main == null && seen < 400; seen++) { var e = q.Dequeue(); if (S(() => e.CurrentAutomationId) == "main") main = e; for (var c = uia.RawViewWalker.GetFirstChildElement(e); c != null; c = uia.RawViewWalker.GetNextSiblingElement(c)) q.Enqueue(c); }
        Console.WriteLine("doc=" + (doc != null) + " main=" + (main == null ? "none" : Rc(main)) + " find ms=" + sw.ElapsedMilliseconds);
        if (doc == null) return;
        var tp = (IUIAutomationTextPattern)doc.GetCurrentPattern(10014);
        void Report(string label)
        {
            long t = sw.ElapsedMilliseconds;
            var ranges = tp.GetSelection();
            if (ranges.Length == 0) { Console.WriteLine(label + ": no range"); return; }
            var range = ranges.GetElement(0);
            string txt = range.GetText(4001);
            object raw = range.GetBoundingRectangles();
            double[] r = raw as double[] ?? Array.Empty<double>();
            long ms = sw.ElapsedMilliseconds - t;
            int l = int.MaxValue, top = int.MaxValue, rt = int.MinValue, b = int.MinValue;
            for (int i = 0; i + 3 < r.Length; i += 4) { l = Math.Min(l, (int)r[i]); top = Math.Min(top, (int)r[i + 1]); rt = Math.Max(rt, (int)Math.Ceiling(r[i] + r[i + 2])); b = Math.Max(b, (int)Math.Ceiling(r[i + 1] + r[i + 3])); }
            var m = main?.CurrentBoundingRectangle;
            bool inMain = m != null && r.Length >= 4 && l >= m.Value.left && top >= m.Value.top && rt <= m.Value.right && b <= m.Value.bottom;
            string trimmed = txt.Replace("\r", "").Trim('\uFFFC', ' ', '\n', '\t', '\u00A0');
            bool used = inMain && trimmed.Length > 0 && !trimmed.Contains('\uFFFC');
            Console.WriteLine(label + ": ranges=" + ranges.Length + " len=" + txt.Length + " trimmed.len=" + trimmed.Length + " rects=" + r.Length / 4 + " (" + (raw?.GetType().Name ?? "null") + ")"
                + (r.Length >= 4 ? " union=" + l + "," + top + " " + (rt - l) + "x" + (b - top) : "") + " inMain=" + inMain + " appUses=" + used + " surrogatePairs=" + txt.Count(char.IsHighSurrogate) + " ms=" + ms);
            if (txt.Length > 0) Console.WriteLine("  shape: " + Shape(txt));
        }
        Report("current");
        if (!test || main == null) return;
        if (GetForegroundWindow() == wa) { Console.WriteLine("WhatsApp is in front: test skipped (it would move the user's caret)"); return; }
        var rows = main.FindAll(TreeScope.TreeScope_Descendants, uia.CreatePropertyCondition(30003, 50029));
        if (rows.Length == 0) { Console.WriteLine("no rows"); return; }
        var row = tp.RangeFromChild(rows.GetElement(rows.Length - 1));
        var line = row.Clone();
        line.MoveEndpointByRange(TextPatternRangeEndpoint.TextPatternRangeEndpoint_End, line, TextPatternRangeEndpoint.TextPatternRangeEndpoint_Start);
        line.ExpandToEnclosingUnit(TextUnit.TextUnit_Line);
        IntPtr before = GetForegroundWindow();
        line.Select(); Thread.Sleep(150); Report("test first line");
        row.Select(); Thread.Sleep(150); Report("test whole row");
        row.MoveEndpointByRange(TextPatternRangeEndpoint.TextPatternRangeEndpoint_End, row, TextPatternRangeEndpoint.TextPatternRangeEndpoint_Start);
        row.Select(); Thread.Sleep(150); Report("after collapse");
        Console.WriteLine("foreground unchanged=" + (GetForegroundWindow() == before));
    }

    // Structure of a row's text without its content: per line a kind and a length.
    static string Shape(string txt)
    {
        var parts = new List<string>();
        foreach (var raw in txt.Replace("\r", "").Split('\n'))
        {
            var l = raw.Trim();
            string kind = l.Length == 0 ? "EMPTY"
                : System.Text.RegularExpressions.Regex.IsMatch(l, @"^\d{1,2}:\d{2}(\s?[AaPp][Mm])?$") ? "TIME"
                : l is "Bạn:" or "You:" or "Bạn" or "You" ? "SELF"
                : l.EndsWith(":") && l.Length < 40 ? "LABEL:" + l.Length
                : System.Text.RegularExpressions.Regex.IsMatch(l, @"\d{1,2}:\d{2}") ? "HAS_TIME:" + l.Length
                : "TEXT:" + l.Length;
            parts.Add(kind);
        }
        return string.Join(" | ", parts) + " (control chars: " + txt.Count(c => char.IsControl(c) && c != '\n' && c != '\r') + ", U+FFFC=" + txt.Count(c => c == '￼') + ", surrogatePairs=" + txt.Count(char.IsHighSurrogate) + ")";
    }
    static string Pat(IUIAutomationElement e, int id) { try { return e.GetCurrentPattern(id) != null ? "Y" : "n"; } catch { return "?"; } }

    public static void Run()
    {
        IntPtr wa = IntPtr.Zero;
        EnumWindows((h, _) => { if (IsWindowVisible(h) && Proc(h) == "WhatsApp.Root" && Cls(h) == "WinUIDesktopWin32WindowClass") wa = h; return true; }, IntPtr.Zero);
        if (wa == IntPtr.Zero) { Console.WriteLine("no WhatsApp window"); return; }
        GetWindowRect(wa, out var wr);
        Console.WriteLine("WhatsApp hwnd=" + wa + " rect=" + wr.L + "," + wr.T + " " + (wr.R - wr.L) + "x" + (wr.B - wr.T));

        var children = new List<IntPtr>();
        EnumChildWindows(wa, (h, _) => { children.Add(h); return true; }, IntPtr.Zero);
        foreach (var h in children) { GetWindowRect(h, out var r); Console.WriteLine("  child hwnd=" + h + " cls=" + Cls(h) + " vis=" + IsWindowVisible(h) + " " + (r.R - r.L) + "x" + (r.B - r.T)); }

        var uia = new CUIAutomation8();
        var root = uia.ElementFromHandle(wa);
        Console.WriteLine("UIA3 before nudge:");
        Walk(uia, root, "root RawView", 6);

        var webview = root.FindFirst(TreeScope.TreeScope_Descendants, uia.CreatePropertyCondition(30011 /*AutomationId*/, "WebView"));
        Console.WriteLine("WebView element: " + (webview == null ? "not found" : Ct(webview) + " rect=" + Rc(webview)));
        if (webview != null)
        {
            var all = webview.FindAll(TreeScope.TreeScope_Children, uia.CreateTrueCondition());
            Console.WriteLine("  WebView FindAll Children (control view): " + (all?.Length ?? -1));
        }
        int cx = wr.L + (wr.R - wr.L) * 62 / 100, cy = wr.T + (wr.B - wr.T) * 45 / 100;
        Probe(uia, "chat-center", cx, cy);
        Probe(uia, "compose", cx, wr.B - 70);

        // Nudge: the requests Chromium treats as "an accessibility client is present".
        foreach (var h in children.Prepend(wa))
        {
            foreach (int id in new[] { OBJID_CLIENT, UiaRootObjectId })
            {
                var ok = SendMessageTimeout(h, WM_GETOBJECT, IntPtr.Zero, new IntPtr(id), SMTO_ABORTIFHUNG, 1000, out var res);
                Console.WriteLine("  WM_GETOBJECT " + Cls(h) + " id=" + id + " sent=" + (ok != IntPtr.Zero) + " result=" + res);
            }
            if (Cls(h).StartsWith("Chrome_"))
            {
                var iid = new Guid("618736E0-3C3D-11CF-810C-00AA00389B71"); // IAccessible
                int hr = AccessibleObjectFromWindow(h, unchecked((uint)OBJID_CLIENT), ref iid, out var acc);
                Console.WriteLine("  AccessibleObjectFromWindow " + Cls(h) + " hr=0x" + hr.ToString("X") + " obj=" + (acc != null));
                try
                {
                    var e = uia.ElementFromHandle(h);
                    Walk(uia, e, "ElementFromHandle " + Cls(h), 3);
                }
                catch (Exception ex) { Console.WriteLine("  ElementFromHandle " + Cls(h) + " failed " + ex.GetType().Name); }
            }
        }
        Thread.Sleep(2500);
        Console.WriteLine("UIA3 after nudge (2.5 s):");
        root = uia.ElementFromHandle(wa);
        Walk(uia, root, "root RawView", 7);
        Probe(uia, "chat-center", cx, cy);
        Probe(uia, "compose", cx, wr.B - 70);
    }

    static void Probe(IUIAutomation uia, string label, int x, int y)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            var e = uia.ElementFromPoint(new tagPOINT { x = x, y = y });
            var chain = new List<string>();
            var walker = uia.RawViewWalker; var cur = e;
            for (int i = 0; cur != null && i < 30; i++) { chain.Add(Ct(cur) + "/" + Safe(S(() => cur.CurrentClassName))); cur = walker.GetParentElement(cur); }
            Console.WriteLine("  FromPoint " + label + " (" + x + "," + y + ") " + sw.ElapsedMilliseconds + " ms: " + Ct(e) + " fw=" + S(() => e.CurrentFrameworkId)
                + " name.len=" + S(() => e.CurrentName).Length + " rect=" + Rc(e) + " depth=" + chain.Count);
            Console.WriteLine("    ancestors: " + string.Join(" < ", chain));
        }
        catch (Exception ex) { Console.WriteLine("  FromPoint " + label + " failed " + ex.GetType().Name); }
    }
}
