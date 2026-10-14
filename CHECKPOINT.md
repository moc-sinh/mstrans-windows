# MSTrans 1.10 — Checkpoint 15/10/2026

## Trạng thái

- Cây nguồn mới `MSTrans-1.10/` (git, nhánh `main`): mã 1.9.9 bản vá popup ngang (dịch ngược bằng ILSpy 9.1) + XAML thật của 1.9.3 (BAML trùng byte với 1.9.9).
- **Build trên Windows: 0 lỗi.** Đã sửa 4 lỗi dịch ngược (tên phần tử tuple trong LINQ).
- **Publish single-file self-contained: OK**, `dist/MSTrans-1.10.0-win-x64/MSTrans.exe` 82,6 MB, self-check 7/7 PASS (OCR Anh/Việt/Trung, phím F, ngôn ngữ).
- Phiên bản 1.10.0 (csproj, app.manifest, RuntimeSelfCheck, OcrStore).
- **Chưa sửa tính năng hay giao diện nào.** EXE 1.10.0 hiện hành vi y hệt 1.9.9.
- `tests/ctx` (59 bài của 1.9.5) chép sang nhưng chưa cập nhật cho mã 1.9.9, chưa chạy.

## Bằng chứng đã thu (chi tiết trong `docs/research/`)

- `01-evidence-logs.md`: log thật 07–14/10. Dịch nhanh p50 2,3 s, p90 3,8 s; chờ OpenAI p50 2,0 s; chữ đầu tiên p50 1,4 s. Đọc ngầm Zalo p50 12 s/lượt, có lượt 7 phút. `uia.selection.timeout` 4 122 lần. **51 % lần dịch không có ngữ cảnh.**
- `02-uia-probe.md`: Zalo ≈ 1 435 nút, ≈ 17 ms/nút; truy vấn Subtree/Descendants từ gốc 30–46 s; **không nút nào có TextPattern**; ô soạn chỉ có ValuePattern. Khung tin: `Custom` 32 con ở độ sâu 18.
- `03-uia-probe-whatsapp.md`: WhatsApp 2.2639 là WinUI 3 + WebView2, **nội dung chat không lộ ra UIA** (WebView2 có 0 con).
- `screenshots/main-window.png`: cửa sổ chính 1.10 (dữ liệu test cô lập).

## Nguyên nhân gốc đã xác định

1. **Chip "Dịch"** (`SelectionTranslateService.cs`): mỗi 420 ms sau thao tác, gọi `ChatSurfaceReader.ReadSelection` (FromPoint + FocusedElement + FromHandle, leo 7 cha, thử `TextPattern.GetSelection`). Zalo/WhatsApp không có TextPattern nên luôn thất bại hoặc quá 650 ms, tốn UIA và làm Zalo giật.
2. **Đọc ngầm** (`ConversationContextTracker.cs`): `Tick` → `Signature` (Children cache) → khi chữ ký đổi hoặc mỗi 12 s gọi `ReadMessages` = `GetUpdatedCache(SubtreeRequest())` trên **toàn bộ khung tin** → 10–30 s mỗi lượt. Không có bộ nhớ đệm theo từng bong bóng.
3. Đường hotkey F1 (khi không có `surfaceCapture`) đã lấy chữ bằng **Ctrl+C mô phỏng** (`MainWindow.CaptureTextAsync`, dòng ~1074) — đường này chạy được trên cả Zalo và WhatsApp.

## Việc tiếp theo (thứ tự đã thống nhất)

1. **Chip Dịch theo cử chỉ chuột** cho Zalo/WhatsApp (và app nào dò TextPattern thất bại 3 lần liên tiếp): theo dõi nhả chuột trái sau khi kéo ≥ 8 px hoặc nhấp đúp trong vùng chat (GetAsyncKeyState ~30 ms, chỉ khi app chat ở phía trước); hiện chip tại điểm nhả; bấm chip → gọi `TranslateQuickAsync(chat, read)` không kèm `surfaceCapture` để dùng đường Ctrl+C sẵn có. Bỏ hẳn dò UIA vùng chọn cho các app này.
2. **Đọc ngầm tăng dần**: thêm `RuntimeIdProperty` vào `ChildrenRequest`; dùng kết quả Children của `Signature`; giữ cache `runtimeId → (text, union tương đối, chiều cao)`; chỉ đọc Subtree cho bong bóng mới hoặc đổi chiều cao, từ dưới lên, ngân sách ~2,5 s mỗi lượt (trả phần đuôi liên tục đã đọc để `Align/Merge` vẫn đúng); xoá cache khi `ResetContainer` hoặc quá 600 mục.
3. Kiểm thử trực tiếp trên Zalo đang mở (đo `context.background.*`, `uia.selection.timeout`, CPU khi rảnh) bằng dữ liệu test cô lập, không gọi API thật.
4. Giao diện: popup (trạng thái lỗi dễ hiểu, stale draft, clipboard đổi), Cài đặt phụ thuộc cha–con, menu khay gọn — theo `D:\Download\MSTrans 1.8 → Production UI-UX Handoff cho Codex.md`.
5. Build, publish, ghi chú bản `DOC-TRUOC-1.10.0.md`.

## Cách build lại

```powershell
cd D:\Download\MSrans-1.9.9\MSTrans-1.10\src
dotnet build -c Release
cd ..
dotnet publish src/MSTrans.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o dist/MSTrans-1.10.0-win-x64
```

Self-check: đặt `MSTRANS_TEST_MODE=1` và `MSTRANS_TEST_DATA_DIR=<thư mục tạm>` rồi chạy `MSTrans.exe --self-check`.

## Công cụ (đã chép vào `tools/`)

- `tools/assemble_src.py`: ghép mã ILSpy + XAML 1.9.3, bỏ thành phần do XAML sinh.
- `tools/bundle_extract.py`, `tools/extract_ocrpack.py`: tách bundle single-file và gói OCR.
- `uiaprobe/`: probe UIA chỉ đọc (v4 đo chi phí đọc từng bong bóng, chưa chạy xong).
