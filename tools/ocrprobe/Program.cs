using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Tesseract;
using TransLinguaWindows;

// Probe: can the Zalo message area be read from screen pixels only (no UI Automation)?
// Captures the window into memory with PrintWindow, finds the message column by colour,
// OCRs it and groups lines into bubbles. Prints geometry, timing and short text snippets only.
static class OcrProbe
{
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr c);
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
    delegate bool EnumProc(IntPtr h, IntPtr l);

    static void Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "ctx") { Context(); return; }
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        Console.OutputEncoding = Encoding.UTF8;
        string app = args.Length > 0 ? args[0] : "Zalo";
        IntPtr hwnd = IntPtr.Zero;
        EnumWindows((h, _) =>
        {
            if (!IsWindowVisible(h)) return true;
            GetWindowThreadProcessId(h, out uint pid);
            string name; try { name = Process.GetProcessById((int)pid).ProcessName; } catch { return true; }
            var t = new StringBuilder(64); GetWindowText(h, t, 64);
            if (name.StartsWith(app, StringComparison.OrdinalIgnoreCase) && t.Length > 0 && hwnd == IntPtr.Zero) hwnd = h;
            return true;
        }, IntPtr.Zero);
        if (hwnd == IntPtr.Zero) { Console.WriteLine("no window"); return; }
        GetWindowRect(hwnd, out var r);
        int W = r.R - r.L, H = r.B - r.T;
        var sw = Stopwatch.StartNew();
        using var bmp = new Bitmap(W, H, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp)) { IntPtr dc = g.GetHdc(); PrintWindow(hwnd, dc, 2); g.ReleaseHdc(dc); }
        long capMs = sw.ElapsedMilliseconds;
        var data = bmp.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        int[] px = new int[W * H];
        for (int y = 0; y < H; y++) Marshal.Copy(data.Scan0 + y * data.Stride, px, y * W, W);
        bmp.UnlockBits(data);
        Console.WriteLine($"{app} window {W}x{H}, PrintWindow {capMs} ms");

        double fx = args.Length > 1 ? double.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture) : 0.6;
        double fy = args.Length > 2 ? double.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture) : 0.5;
        sw.Restart();
        var area = ChatScreen.FindMessageArea(px, W, H, (int)(W * fx), (int)(H * fy));
        Console.WriteLine($"area detect {sw.ElapsedMilliseconds} ms -> " + (area.HasValue ? $"L={area.Value.Left} T={area.Value.Top} R={area.Value.Right} B={area.Value.Bottom} ({area.Value.Width}x{area.Value.Height}, {100.0 * area.Value.Left / W:0}%..{100.0 * area.Value.Right / W:0}% of width)" : "none"));
        if (!area.HasValue) return;
        var a = area.Value;

        Environment.SetEnvironmentVariable("MSTRANS_TEST_MODE", "1");
        Environment.SetEnvironmentVariable("MSTRANS_TEST_DATA_DIR", Path.Combine(Path.GetTempPath(), "mstrans-ocrprobe"));
        string root = OcrStore.EnsureRoot();
        TesseractEnviornment.CustomSearchPath = root;
        using var crop0 = bmp.Clone(new Rectangle(a.Left, a.Top, a.Width, a.Height), PixelFormat.Format32bppArgb);
        foreach (var (lang, scale, psm, mode) in new[] { ("vie+eng", 1.0, PageSegMode.SparseText, "invert"), ("vie+eng", 1.0, PageSegMode.SparseText, "binary"), ("vie+eng", 1.5, PageSegMode.SparseText, "binary"), ("vie+eng", 2.0, PageSegMode.SparseText, "binary"), ("vie+eng+chi_sim", 1.5, PageSegMode.SparseText, "binary") })
        {
            sw.Restart();
            using var engine = new TesseractEngine(Path.Combine(root, "tessdata"), lang, EngineMode.LstmOnly);
            long initMs = sw.ElapsedMilliseconds;
            sw.Restart();
            using var scaled = new Bitmap((int)(a.Width * scale), (int)(a.Height * scale), PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(scaled)) { g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic; g.DrawImage(crop0, 0, 0, scaled.Width, scaled.Height); }
            ChatScreen.PrepareForOcr(scaled, mode == "binary");
            using var ms = new MemoryStream(); scaled.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
            long prepMs = sw.ElapsedMilliseconds;
            sw.Restart();
            using var pix = Pix.LoadFromMemory(ms.ToArray());
            using var page = engine.Process(pix, psm);
            var lines = new List<ChatScreen.Line>();
            using (var it = page.GetIterator())
            {
                it.Begin();
                do
                {
                    string? text = it.GetText(PageIteratorLevel.TextLine)?.Trim();
                    if (!string.IsNullOrWhiteSpace(text) && it.TryGetBoundingBox(PageIteratorLevel.TextLine, out var b))
                        lines.Add(new ChatScreen.Line((int)(b.X1 / scale), (int)(b.Y1 / scale), (int)(b.X2 / scale), (int)(b.Y2 / scale), text));
                } while (it.Next(PageIteratorLevel.TextLine));
            }
            long ocrMs = sw.ElapsedMilliseconds;
            var bubbles = ChatScreen.Group(lines, a.Width);
            Console.WriteLine($"[{lang} x{scale} {psm} {mode}] init {initMs} ms, prep {prepMs} ms, OCR {ocrMs} ms, conf {page.GetMeanConfidence() * 100:0}%, lines {lines.Count}, bubbles {bubbles.Count} (them {bubbles.Count(b => b.Speaker == "them")}, me {bubbles.Count(b => b.Speaker == "me")}, other {bubbles.Count(b => b.Speaker == "unknown")})");
            foreach (var b in bubbles.Where(b => b.Text.Length > 8).TakeLast(3))
                Console.WriteLine($"   {b.Speaker,-7} '{Snip(b.Text)}'");
        }
    }

    // Real on-demand path: background reading off, Zalo screen reader on, one CaptureAsync for a visible message.
    static void Context()
    {
        Console.OutputEncoding = Encoding.UTF8;
        Environment.SetEnvironmentVariable("MSTRANS_TEST_MODE", "1");
        Environment.SetEnvironmentVariable("MSTRANS_TEST_DATA_DIR", Path.Combine(Path.GetTempPath(), "mstrans-ocrprobe"));
        IntPtr hwnd = IntPtr.Zero;
        EnumWindows((h, _) => { GetWindowThreadProcessId(h, out uint pid); try { if (IsWindowVisible(h) && Process.GetProcessById((int)pid).ProcessName == "Zalo" && hwnd == IntPtr.Zero) { var t2 = new StringBuilder(16); GetWindowText(h, t2, 16); if (t2.Length > 0) hwnd = h; } } catch { } return true; }, IntPtr.Zero);
        keybd_event(0x12, 0, 0, UIntPtr.Zero); keybd_event(0x12, 0, 2, UIntPtr.Zero); SetForegroundWindow(hwnd);
        System.Threading.Thread.Sleep(600);
        if (!ChatWindows.TryGet(hwnd, out ChatWindowInfo? chat) || chat == null) { Console.WriteLine("Zalo not recognised"); return; }
        var settings = new AppSettings { BackgroundContextEnabled = false, ZaloScreenContextEnabled = true, ContextEnabled = true, ContextMessageLimit = 15 };
        var bubbles = ChatScreen.Read(chat, "", true, out _, out _, out string stats);
        var pick = bubbles?.Where(b => b.Speaker == "them" && b.Text.Length > 12).Skip(1).LastOrDefault();
        if (pick == null) { Console.WriteLine("no incoming bubble to pick: " + stats); return; }
        string selected = pick.Text.Split('\n')[0];
        ConversationContextTracker.Shared.Start(() => settings, () => true);
        foreach (int round in new[] { 1, 2 })
        {
            var sw = Stopwatch.StartNew();
            var snap = ConversationContextTracker.Shared.CaptureAsync(chat, selected, null, (0, 0), settings, System.Threading.CancellationToken.None, "incoming").GetAwaiter().GetResult();
            Console.WriteLine($"round {round}: {sw.ElapsedMilliseconds} ms, source={snap.Source}, confidence={snap.Confidence}, messages={snap.Messages.Count}, speakers known={snap.Messages.Count(m => m.Speaker != "unknown")}, selected chars={selected.Length}");
        }
        ConversationContextTracker.Shared.Dispose();
    }

    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);

    static string Snip(string s) { s = s.Replace('\n', ' '); return s.Length <= 44 ? s : s.Substring(0, 44) + "…"; }
}
