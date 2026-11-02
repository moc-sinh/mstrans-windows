using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TransLinguaWindows;

// Renders MSTrans surfaces with fake text to PNG for visual review. No API, no settings, no chat access.
static class Preview
{
    static System.Windows.Controls.ScrollViewer? FindScroll(DependencyObject d)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
        {
            var c = VisualTreeHelper.GetChild(d, i);
            if (c is System.Windows.Controls.ScrollViewer s && s.ScrollableHeight > 0) return s;
            var r = FindScroll(c); if (r != null) return r;
        }
        return null;
    }

    [STAThread]
    static void Main(string[] args)
    {
        string outDir = args.Length > 0 ? args[0] : "preview-out";
        Directory.CreateDirectory(outDir);
        var app = new App();
        app.InitializeComponent();
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        void Shot(Window w, string name)
        {
            w.Left = -32000; w.Top = -32000; w.ShowActivated = false;
            w.Show();
            w.UpdateLayout();
            var root = (FrameworkElement)w.Content;
            root.Measure(new Size(w.Width, double.PositiveInfinity));
            root.Arrange(new Rect(new Size(w.Width, root.DesiredSize.Height)));
            var bmp = new RenderTargetBitmap((int)Math.Ceiling(w.Width * 1.5), (int)Math.Ceiling(root.DesiredSize.Height * 1.5), 144, 144, PixelFormats.Pbgra32);
            var bg = new DrawingVisual();
            using (var dc = bg.RenderOpen()) dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0xE9, 0xED, 0xF1)), null, new Rect(0, 0, w.Width, root.DesiredSize.Height));
            bmp.Render(bg);
            bmp.Render(root);
            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp));
            using var fs = File.Create(Path.Combine(outDir, name + ".png")); enc.Save(fs);
            w.Hide();
            Console.WriteLine("saved " + name + " " + w.Width + "x" + root.DesiredSize.Height);
        }
        QuickResultWindow Q() => new QuickResultWindow(() => { }, () => { }, () => { }, () => { }, () => { }, () => { }) { Width = 520 };
        const string vi = "Anh ơi, bên em gửi lại bảng báo giá đã cập nhật trước 4 giờ chiều nay nhé. Giá FOB giữ nguyên 12,5 USD/kg, đơn tối thiểu 2 container.";
        var q = Q(); q.SetState("vi", "", "Đang dịch với ngữ cảnh hội thoại…", busy: true, canEdit: false, canApply: false, "15 tin ngữ cảnh · tin cậy cao · đọc ngầm", showRetry: false, outgoing: false); Shot(q, "popup-1-loading");
        q = Q(); q.SetState("vi", vi, "Đã sao chép · Ctrl+V để dán", busy: false, canEdit: true, canApply: false, "15 tin ngữ cảnh · tin cậy cao · đọc ngầm", false, false); Shot(q, "popup-2-incoming");
        q = Q(); q.SetState("en", "@Olga Kashparova I'll double-check the quotation and get back to you this afternoon.", "Đã sao chép · bấm Thay vào ô chat để giữ nguyên @tag", false, true, true, "12 tin ngữ cảnh · tin cậy cao", false, true); Shot(q, "popup-3-outgoing");
        q = Q(); q.SetState("vi", "", "OpenAI API key không đúng hoặc đã hết hiệu lực.", false, false, false, "", showRetry: true, outgoing: false); q.ShowSettingsAction(); Shot(q, "popup-4-error-key");
        q = Q(); q.SetState("vi", "", "Không kết nối được. Kiểm tra Internet rồi bấm Thử lại.", false, false, false, "15 tin ngữ cảnh · tin cậy cao", showRetry: true, outgoing: false); Shot(q, "popup-6-error-network");
        q = Q(); q.SetState("vi", vi, "Đã sao chép · Ctrl+V để dán", false, true, false, "15 tin ngữ cảnh · tin cậy cao", false, false); q.SetNote("Số trong bản dịch khác bản gốc: 12,5 → 12.5", true); Shot(q, "popup-5-number-warning");
        void ShotWindow(Window w, string name)
        {
            w.Left = -32000; w.Top = -32000; w.ShowActivated = false; if (!w.IsVisible) w.Show(); w.UpdateLayout();
            var root = (FrameworkElement)w.Content;
            double width = w.ActualWidth - 16, height = w.ActualHeight - 39;
            var bmp = new RenderTargetBitmap((int)Math.Ceiling(width * 1.5), (int)Math.Ceiling(height * 1.5), 144, 144, PixelFormats.Pbgra32);
            var bg = new DrawingVisual();
            using (var dc = bg.RenderOpen()) dc.DrawRectangle((Brush)Application.Current.FindResource("PageBrush"), null, new Rect(0, 0, width, height));
            bmp.Render(bg); bmp.Render(root);
            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp));
            using (var fs = File.Create(Path.Combine(outDir, name + ".png"))) enc.Save(fs);
            Console.WriteLine("saved " + name + " " + width + "x" + height);
        }
        void ClickButton(DependencyObject d, string text)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
            {
                var c = VisualTreeHelper.GetChild(d, i);
                if (c is System.Windows.Controls.Button b && (b.Content?.ToString() ?? "").Contains(text)) { b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); return; }
                ClickButton(c, text);
            }
        }
        var settings = new AppSettings();
        var sw = new SettingsWindow(settings, (a, b) => null);
        ShotWindow(sw, "settings-0-connection");
        ClickButton(sw, "Dịch"); sw.UpdateLayout();
        ShotWindow(sw, "settings-1");
        var sv = FindScroll(sw);
        if (sv != null) { for (int i = 2; i <= 5; i++) { sv.ScrollToVerticalOffset((i - 1) * sv.ViewportHeight * 0.9); sw.UpdateLayout(); ShotWindow(sw, "settings-" + i); } }
        sw.Close();
        // Main window in safe mode: no hotkeys, no tray, no chat-app access.
        var main = new MainWindow(new AppSettings(), _ => { }, (s, r, t) => System.Threading.Tasks.Task.FromResult(new AssistantResult("", "und", Array.Empty<string>())), createTray: false, safeMode: true);
        ShotWindow(main, "main-window");
        app.Shutdown();
    }
}
