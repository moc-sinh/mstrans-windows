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

## Probe v3: UIA3 (COM `CUIAutomation8`), 15/10/2026 chiều

Công cụ: `tools/uiaprobe` chế độ `wa3`, `wa3 tree`, `wa3 rows`, `wa2` (so sánh). Chỉ đọc, không đổi focus; tên nút chỉ ghi độ dài, chữ của tin chỉ ghi "hình dạng" (loại dòng + độ dài). Cửa sổ WhatsApp lúc này nằm ở màn hình trái, 1936×1048.

| Cách hỏi | Kết quả |
|---|---|
| UIA2 (`System.Windows.Automation`), RawView và ControlView | 15 nút, sâu 3, 14–20 ms (như probe v2) |
| UIA3, RawView từ cửa sổ WhatsApp | **2 048 nút, sâu 35, 0,6 s** (Group 940, Text 422, DataItem 210, Document 10…) |
| UIA3 từ HWND `Chrome_WidgetWin_0` (một bản cây) | 1 013 nút, 0,3 s |
| Gửi `WM_GETOBJECT` / `AccessibleObjectFromWindow` | không cần: UIA3 thấy cây ngay từ lần đầu |
| `ElementFromPoint` giữa khung chat (UIA3) | vẫn chỉ trả pane WebView2 (không đi sâu), nên phải đi theo cây |

Cấu trúc (một bản cây, dưới `Document`):

```
Group aid=main (khung chat bên phải)
├─ Group role=banner (đầu khung): nút rộng nhất có Name = tên người/nhóm
├─ Group … Group (cuộn) ── DataItem role=row × N (mỗi tin một dòng; N ≈ 9–22 tuỳ đã cuộn)
└─ Group role=contentinfo ── Edit role=textbox (ô soạn: TextPattern=Y, ValuePattern=Y)
Group aid=side ── DataGrid role=grid ── DataItem role=row (danh sách chat bên trái)
```

- Tìm `Document` (FindFirst theo ControlType) 16–57 ms; tìm `aid=main` theo bề rộng ~38 nút 20–40 ms; `FindAll` DataItem dưới `main` 4–10 ms.
- `Document` có **TextPattern**. `RangeFromChild(row).GetText()` trả chữ của một dòng trong 0–2 ms, kể cả dòng đã cuộn khỏi màn hình (WhatsApp chỉ giữ 2 nút cho dòng đó). `GetSelection()` cũng chạy (đọc được vùng bôi đen mà không cần Ctrl+C, chưa dùng).
- Hình dạng chữ một dòng: `[nhãn "Bạn:" hoặc "Tên:"] | dòng tin… | HH:mm | FFFC (biểu tượng) | "đã chỉnh sửa"…`. Nhãn chỉ có ở tin đầu của một loạt, và là nút `Group` không con, đứng đầu nội dung dòng. Dòng không có giờ là chip ngày / thông báo hệ thống.
- Lớp CSS là chuỗi rút gọn kiểu `x1n2onr6`, không có `message-in/out`; người nói lấy theo vị trí bong bóng (con hẹp hơn dòng): tin đến sát trái (lề trái 72 px), tin đi sát phải (lề phải 73 px).

Kết luận: **dùng UIA3 đọc được ngữ cảnh WhatsApp, nhanh hơn Zalo khoảng 100 lần mỗi tin**, không cần OCR. Đã làm trong 1.10.1 (`WhatsAppWebReader.cs`). OCR vùng chat khi bấm dịch chỉ còn là đường dự phòng nếu bản WhatsApp sau đổi cấu trúc.

Chạy thật bản 1.10.1 (dữ liệu thử tách riêng, 45 s, WhatsApp ở trước): lượt đọc đầu 98 ms (9 tin, biết người nói 9/9, có tên chat), các lượt sau 26–42 ms (16 tin, biết người nói 14/16); MSTrans dùng 0,36 s CPU trong 45 s.

## Vùng bôi đen qua UIA3 (`wa3 sel`), 15/10/2026 tối

Công cụ: `tools/uiaprobe wa3 sel` (chỉ đọc) và `wa3 sel test` (chỉ chạy khi WhatsApp không ở trước; tạo vùng chọn bằng `TextRange.Select()`, đọc lại, rồi thu về con trỏ). Chỉ in độ dài, hình dạng dòng và hình chữ nhật.

| Vùng chọn | `GetSelection()` | Hình chữ nhật | Ghi chú |
|---|---|---|---|
| Không có | 1 range rỗng, 2 ms | không có hoặc 1×19 (con trỏ) | |
| Dòng đầu của tin cuối | 3 ký tự, 2 ms | 1 hình, nằm trong `aid=main` | dùng được |
| Cả dòng tin | 94 ký tự, 4 hình | trong `aid=main` | `TEXT \| TEXT \| FFFC \| TEXT \| TIME \| FFFC \| FFFC`: còn U+FFFC ở giữa |
| Một dòng trong danh sách chat | 2 ký tự | x nằm trái `aid=main` | ngoài khung chat |

- `GetBoundingRectangles()` trả `double[]` (trái, trên, rộng, cao) cho từng dòng đang hiện; dòng đã cuộn khỏi màn hình không có hình.
- Biểu tượng trạng thái và ảnh hiện thành U+FFFC. Chat thử không có emoji, nên chưa biết emoji ra U+FFFC hay ký tự thật.
- Cửa sổ ở trước không đổi trong suốt lần thử.

Kết luận: đọc được vùng bôi đen không cần Ctrl+C. Đã làm trong 1.10.2 (`WhatsAppWebReader.ReadSelection`): còn U+FFFC ở giữa, ngoài `aid=main`, rỗng hoặc không hiện trên màn hình thì quay về Ctrl+C.
