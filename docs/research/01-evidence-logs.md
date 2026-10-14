# Bằng chứng từ log chạy thật (1.9.6 → 1.9.9, máy của chủ app, 07–14/10/2026)

Nguồn: `%LOCALAPPDATA%\MSTrans\Logs\mstrans-2026100[7-9].log`, `…1010/1011/1012/1014.log` (tổng ~850 KB). Log chỉ có số liệu, không có nội dung tin.

## Máy và app chat

- Windows 11 Pro 26300, DPI 144 (150%), Text scale 105%, 3 màn hình (một màn hình ở Y âm phía trên, một ở X âm bên trái).
- Zalo 26.10.11 (Electron/Chromium, class `Chrome_WidgetWin_1`), WhatsApp Store 2.2639 (`WhatsApp.Root.exe`, hiện qua `ApplicationFrameHost`).
- Cài đặt đang dùng: phím F1 (đọc) / F2 (soạn) / F3 (smart) / F4 (hội thoại), direct OpenAI, read vi / write en, ngữ cảnh 15 tin, streaming, cache, đọc ngầm, bộ nhớ dịch, adaptive speaker, number check, meaning check (thủ công) đều bật; contact memory tắt; compact popup bật; auto-copy bật.

## Số liệu

| Chỉ số | n | min | p50 | p90 | max |
|---|---:|---:|---:|---:|---:|
| `quick.end ms` (tổng một lần dịch nhanh) | 252 | 59 | 2 300 | 3 824 | 7 775 |
| `ai.request.success ms` (chờ OpenAI trọn câu) | 189 | 1 010 | 2 009 | 3 357 | 7 138 |
| `first_delta_ms` (chữ đầu tiên khi streaming) | 163 | 773 | 1 392 | 2 431 | 6 843 |
| `context.background.slow ms` (một lượt đọc ngầm UIA trên Zalo) | 2 025 | 269 | 12 302 | 31 326 | 445 017 |
| `http.warmup ms` | 338 | 201 | 302 | 443 | 1 183 |

Sự kiện đếm được (tất cả log): `uia.selection.timeout` 4 122 (Zalo 4 074, WhatsApp 39, Telegram 9); `context.background.slow` 2 025 (Zalo 2 007); `context.background.container` 1 140; `context.background.hit` 59; `context.background.fallback` 23; `uia.smart.timeout` 18; `uia.context.timeout` 11; `conversation.capture.failed` 6 (TargetInvocationException); `conversation.translate.failed` 2.

`quick.context` (236 lần): `source=selection_only confidence=low count=0` **121 lần (51 %)**, `source=background_buffer` 115 lần; `cache=hit` 46 / `miss` 163. Theo app: Zalo 142, WhatsApp 94. Theo chiều: incoming 102, outgoing 134.

## Kết luận rút ra

1. **Đọc ngầm UIA trên Zalo gần như không dùng được**: trung vị 12 s, 10 % lượt đọc trên 31 s, có lượt 7,4 phút. App chỉ "hit" 59 lần trên hàng nghìn lượt đọc. Một nửa số lần dịch không có ngữ cảnh.
2. **Chip "Dịch" (SelectionTranslateService) hỏi UIA về vùng chọn và hết thời gian chờ hàng nghìn lần**, chủ yếu trên Zalo. Mỗi lần timeout là một lượt gọi vào Chromium accessibility, gây giật Zalo.
3. **Thời gian chờ OpenAI (p50 2,0 s) chiếm phần lớn `quick.end` (p50 2,3 s)**; phần app tự thêm vào khoảng 0,3 s ở trung vị, nhưng đuôi dài (p90 3,8 s) đến từ chờ UIA/ngữ cảnh.
4. `http.warmup` trả 401 mỗi lần (HEAD không kèm key) — vô hại nhưng 338 lượt vô ích.
5. WhatsApp hầu như không có `context.background.*` → không tìm thấy container tin nhắn; probe độc lập ngày 09/10 cũng ghi "WhatsApp: containerFound=false".

## Đo thêm cần làm

- Dò cây UIA Zalo/WhatsApp đang mở: kích thước cây, độ sâu, container tin, hỗ trợ TextPattern, thời gian `FindAll`/`CacheRequest Subtree`.
- Đo lại sau khi sửa: tỉ lệ hit ngữ cảnh ≥ 70 %, `uia.selection.timeout` ≈ 0, CPU khi rảnh ≈ 0 %.
