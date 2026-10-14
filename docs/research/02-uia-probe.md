# Dò cây UI Automation của Zalo và WhatsApp đang mở (15/10/2026, máy chủ app)

Công cụ: console .NET 8 dùng `System.Windows.Automation` (UIAutomationClient), chỉ đọc, không in nội dung tin (tên nút lá chỉ ghi độ dài). Cửa sổ Zalo 26.10.11 (`Chrome_WidgetWin_1`, Electron) và WhatsApp Store 2.2639 (`WinUIDesktopWin32WindowClass`) đều phóng to trên màn hình 3094×1870 (DPI 150 %).

## Zalo (Electron/Chromium)

```
root fw=Win32 cls=Chrome_WidgetWin_1 rect=-11,-11,3094,1870
BFS ControlView (TreeWalker, mỗi nút đọc Name/ControlType/ClassName/AutomationId/BoundingRect):
  nodes=1435 maxDepth=29 textLike=394 bfsMs=24621
  perDepth: 0:1 1:4 2:1 3:1 ... 9:1 10:4 11:7 12:9 13:20 14:26 15:36 16:37 17:37 18:54 19:95 20:198 21:227 22:184 23:122 24:130 25:55 26:44 27:72 28:53 29:12
  types: Custom=993 Text=390 Hyperlink=18 ListItem=10 Image=10 Pane=7 Document=3 TitleBar=1 Edit=1 Table=1 List=1
Container lớn (>=4 con):
  d9  Custom rect=0,0 3073x1850 kids=4            (khung app)
  d17 Custom rect=100,-127 543x196061 kids=21     (danh sách hội thoại bên trái, ảo hoá, cao 196 061 px)
  d18 Custom rect=644,-1704 1888x3410 kids=32     (KHUNG TIN NHẮN: 32 bong bóng, cao 3410 px, một phần ngoài màn hình)  path=/3/0/0/0/0/0/0/0/0/2/1/0/1/1/1/0/0/1
  d18 Custom rect=2532,144 542x2494 kids=23       (bảng thông tin bên phải)
Thời gian các truy vấn từ root:
  CacheRequest TreeScope.Subtree (Name, ControlType, BoundingRect): 2860 nút trong 36 971 ms
  FindAll Descendants ControlType.ListItem: 20 trong 36 582 ms
  FindAll Descendants ControlType.Text:     780 trong 46 262 ms
  FindAll Descendants ControlType.Group:    0 trong 38 597 ms
  FindAll Descendants IsTextPatternAvailable=true: 0 trong 32 504 ms
  FindAll Descendants ControlType.Edit: 2 trong 30 048 ms  (ô soạn: ValuePattern=True, TextPattern=False)
```

Kết luận cho Zalo:

1. **Mỗi nút tốn ≈ 13 ms** qua UIA của Chromium. Bất kỳ truy vấn `Descendants`/`Subtree` từ root đều mất 30–46 s. Đây là nguyên nhân trực tiếp của `context.background.slow` (p50 12 s) trong log.
2. **Không nút nào hỗ trợ TextPattern** → mọi cách đọc "vùng đang bôi đen" bằng `TextPattern.GetSelection()` đều thất bại trên Zalo. Đây là nguyên nhân của 4 074 lần `uia.selection.timeout`.
3. Bong bóng tin là `Custom` không có `Name` (named=0); chữ nằm ở các nút `Text` sâu hơn 3–8 tầng. Khung tin nhắn chỉ có 32 con, cao hơn màn hình (ảo hoá nhẹ).
4. Ô soạn là `Edit` với `ValuePattern` (đọc/ghi draft được, một lượt gọi) nhưng không có `TextPattern` (không biết vùng chọn trong draft).
5. Hướng xử lý: định vị khung tin **một lần** (theo hình học: `Custom` rộng ≥ 60 % vùng chat, có ≥ 4 con xếp dọc), cache phần tử; chỉ dùng `TreeScope.Children` + `CacheRequest` trên khung tin để lấy hình chữ nhật 32 bong bóng (≈ 0,4 s); đọc chữ **tăng dần** chỉ cho bong bóng mới (mỗi bong bóng ≈ 0,2–0,5 s); không bao giờ đọc lại toàn bộ theo chu kỳ; lấy vùng chọn bằng **Ctrl+C mô phỏng + đọc clipboard rồi khôi phục** thay vì TextPattern.

## WhatsApp (WinUI 3 + WebView2)

```
root fw=Win32 cls=WinUIDesktopWin32WindowClass rect=-11,-11,3094,1870
BFS ControlView: nodes=15 maxDepth=3 (Button=6 Pane=5 Window=1 TitleBar=1 MenuBar=1 MenuItem=1)
CacheRequest Subtree từ root: IndexOutOfRangeException sau 30 458 ms
FindAll ListItem/Text/Group/Edit từ root: 0 (13–18 ms)
(Dòng "phần tử đang focus" của probe là cửa sổ app Claude đang chạy probe, không liên quan WhatsApp.)
```

Kết luận cho WhatsApp: từ cửa sổ WinUI chỉ thấy 15 nút khung (nút tiêu đề, menu); **vùng nội dung chat không đi tới được bằng ControlView từ root** và CacheRequest Subtree làm UIA client ném IndexOutOfRangeException. Vì vậy MSTrans chưa bao giờ tìm thấy container tin trên WhatsApp (log không có `context.background.*` cho whatsapp; probe 09/10 ghi containerFound=false). Cần xác định bằng probe v2 (RawView, EnumChildWindows, `AutomationElement.FromPoint` giữa vùng chat) xem nội dung nằm ở cây WinUI (XAML Islands) hay WebView2, rồi vào đúng cây đó. Kết quả probe v2 sẽ được bổ sung ở `docs/research/03-uia-probe-whatsapp.md` nếu có.
