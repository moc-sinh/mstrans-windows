# Dò UIA WhatsApp Desktop 2.2639 (probe v2, 15/10/2026)

Cửa sổ `WhatsApp.Root.exe` (pid 10612), lớp `WinUIDesktopWin32WindowClass`, phóng to 3094×1870.

## Cửa sổ con (EnumChildWindows)

```
InputNonClientPointerSource           2048x32    (thanh tiêu đề WinUI)
ReunionWindowingCaptionControls       138x32     (nút Minimize/Restore/Close)
Microsoft.UI.Content.DesktopChildSiteBridge  2048x1232  (toàn bộ nội dung)
Chrome_WidgetWin_0                    0x0        (HWND phụ của WebView2, rỗng)
InputSiteWindowClass (ẩn)             0x0
```

## Cây UIA (RawView, 15 nút, 53 ms)

```
Window WinUIDesktopWin32WindowClass 'WhatsApp'
├─ Pane InputNonClientPointerSource
├─ Pane ReunionWindowingCaptionControls ── Button Minimize/Restore/Close
├─ Pane Microsoft.UI.Content.DesktopChildSiteBridge
│  └─ Pane (fw=XAML) InputSiteWindowClass
│     └─ Pane Microsoft.UI.Xaml.Controls.WebView2  aid='WebView'  rect 0,0 3072x1848  kids=0  ← KHÔNG CÓ CON
└─ TitleBar 'WhatsApp' ── MenuBar/Button
```

`AutomationElement.FromPoint` tại giữa vùng chat, ô soạn, danh sách trái đều trả về `Pane DesktopChildSiteBridge` (không đi sâu hơn). HWND `Chrome_WidgetWin_0` có 1 nút, rect rỗng.

## Kết luận

- **WhatsApp 2.2639 không phơi nội dung chat qua UI Automation** trên máy này: WebView2 chạy ở chế độ visual hosting và cây accessibility của Chromium không được nối vào cây XAML (hoặc bị tắt). Mọi cách đọc ngữ cảnh/vùng chọn/draft bằng UIA trên WhatsApp đều không có dữ liệu — khớp với log (không có `context.background.*` cho whatsapp) và probe ngày 09/10.
- Vẫn còn 94 lần `quick.context app=whatsapp` trong log, nghĩa là người dùng dịch được trên WhatsApp bằng đường khác (clipboard/phím tắt). Bản đồ `capture-uia` cần xác nhận đường nào.
- Hướng khả thi cho WhatsApp: (1) lấy vùng chọn bằng **Ctrl+C mô phỏng + đọc clipboard + khôi phục**; (2) draft: Ctrl+A/Ctrl+C để đọc, Ctrl+V để thay (đã có cơ chế dán với guard fail-closed); (3) ngữ cảnh: OCR cục bộ vùng chat (đã có Tesseract; cân nhắc Windows.Media.Ocr nhanh/chính xác hơn) chỉ khi người dùng bấm dịch, không quét liên tục; (4) toạ độ tin cho popup: dò khung bong bóng bằng pixel (đã có `PopupLayout199Patch.DetectBubble`).
- Hướng cần thử thêm (chưa chứng minh): bật accessibility của WebView2 từ phía client bằng cách gửi `WM_GETOBJECT` tới HWND `Chrome_WidgetWin_0`, hoặc dùng `IUIAutomation` COM (UIA3, `IUIAutomationElement::FindAll` với `TreeScope_Subtree` qua `CUIAutomation8`) thay vì `System.Windows.Automation` (UIA2 managed, cũ) — UIA3 đôi khi thấy cây WebView2 mà UIA2 không thấy.
