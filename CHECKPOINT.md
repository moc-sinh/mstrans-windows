# MSTrans 1.10 — Checkpoint 15/10/2026 (tối)

## Trạng thái

- **Bản 1.10.1 đã đóng gói:** `dist/MSTrans-1.10.1-win-x64.zip`, kèm file `.sha256`. EXE một file 82,8 MB, `SELF-CHECK` đạt (9/9).
- Ghi chú phát hành cho người dùng: [DOC-TRUOC-1.10.1.md](DOC-TRUOC-1.10.1.md) (bản trước: [DOC-TRUOC-1.10.0.md](DOC-TRUOC-1.10.0.md)).
- Mã nguồn: git nhánh `main` trong thư mục này (mã 1.9.9 dịch ngược bằng ILSpy + XAML thật 1.9.3).

## Đã làm (theo commit)

1. **Nền:** build được trên Windows, đã sửa 4 lỗi dịch ngược.
2. **Chip Dịch** (`SelectionTranslateService.cs`, `SelectionTranslateWindow.cs`, nối ở `MainWindow.cs`):
   - Zalo và WhatsApp dùng chế độ cử chỉ chuột: kéo ≥ 6 px hoặc nhấp đúp trong vùng tin thì chip hiện; bấm chip gọi `TranslateQuickAsync(chat, read, null, anchor)`, tức đường Ctrl+C của F1.
   - App khác giữ cách dò UIA cũ, tự chuyển sang cử chỉ sau 3 lần quá thời gian.
3. **Đọc ngầm** (`ConversationContextTracker.cs`):
   - Nhớ chữ theo mã định danh UIA của từng bong bóng; đọc từ dưới lên, giới hạn 2,5 s mỗi lượt.
   - Lượt kiểm tra chỉ xem khung chứa và 2 bong bóng cuối (`TailSignature`, khoảng 80 ms).
   - Nhịp kiểm tra giãn còn 4 s khi rảnh; đọc lại toàn bộ 60 s một lần.
   - Giữ khung tin khi quay lại cùng cửa sổ; khung đang cuộn được kiểm bằng phần giao (`Visible`).
   - Bong bóng ngoài màn hình (hình chữ nhật rỗng) vẫn trúng bộ nhớ.
4. **Popup** (`QuickResultWindow.cs`): lỗi và thông báo hiện ở cỡ chữ đọc; lỗi cấu hình hiện nút "Mở cài đặt" (`MainWindow.NeedsSettings`).
5. **Cài đặt:** thẻ đồng bộ, bỏ thuật ngữ kỹ thuật, mục con phụ thuộc "Dịch nhanh". **Khay:** "Cài đặt…", đường kẻ trước "Thoát".

## 1.10.1 (chưa commit lúc viết)

Ba thay đổi, mỗi cái một công tắc trong `AppSettings` + `OptimizationOptions` (mục "Tối ưu & chi phí", không ở khay), mặc định bật:

1. **Ngữ cảnh WhatsApp qua UIA3** (`WhatsAppDeepReadEnabled`):
   - `WhatsAppWebReader.cs` dùng COM `CUIAutomation8` (gói NuGet `Interop.UIAutomationClient` 10.19041.0, MIT, 150 KB).
   - Đường đọc: HWND `Chrome_WidgetWin_0` → `Document` → `aid=main` → `DataItem` (dòng tin) → `TextPattern.RangeFromChild(row).GetText()`.
   - Người nói: theo vị trí bong bóng, thiếu thì theo nhãn "Bạn:"/"Tên:". Tên chat lấy từ nút rộng nhất trong `role=banner`.
   - `ConversationContextTracker.TickWhatsApp` dùng cùng chu trình với Zalo: kiểm chữ ký rẻ, chỉ đọc khi đổi, rồi `Merge` + `Pretranslator`.
   - Phần sau đọc tách thành `Publish()` và `CleanRowText()`, Zalo dùng chung.
   - Bằng chứng: `docs/research/03-uia-probe-whatsapp.md` (probe v3), `tools/uiaprobe` chế độ `wa3`/`wa2`.
2. **Khởi động dịch nhanh** (`QuickFastStartEnabled`), trong `MainWindow.TranslateQuickAsync`:
   - Gửi Ctrl+C trước, rồi hiện popup "Đang lấy nội dung…".
   - Cùng lúc gọi `AssistantClient.WarmUp` và `ConversationContextTracker.Prefetch()`.
3. **Thứ tự prompt cho caching** (`PromptCacheLayoutEnabled`), trong `AssistantClient.DirectBody`:
   - Thứ tự input: glossary, translation_memory, conversation_context, context_meta, direction, selected_message.
   - `contact_profile` chèn sau glossary. Gợi ý hồ sơ chuyển xuống cuối instructions.
   - Thêm log `ai.usage input/cached/output` (chỉ số token).

Ước lượng: phần cố định của prompt khoảng 650 token (instructions ~480 + đuôi dịch ~100 + tone/mã ngôn ngữ + schema). OpenAI chỉ cache từ 1 024 token trùng đầu. Bộ nhớ dịch và ngữ cảnh trượt mỗi tin, nên caching có thể ít khi trúng. Cần xem `ai.usage` từ log dùng thật.

Log thật 1.9.x: `quick.start` → `quick.context` trung vị 301 ms, p90 729 ms. Khoảng giữa các bước UI khác không đáng kể (trung vị 2 ms và 18 ms). Thời gian chờ OpenAI vẫn là phần lớn (trung vị 2,0 s).

## Số liệu đo trực tiếp (Zalo 26.10.11, dữ liệu thử tách riêng, không có API key)

| Chỉ số | Trước | Sau |
|---|---:|---:|
| Lượt đọc ngầm khi không có tin mới | trung vị 12 s | 0,9 s |
| Lượt kiểm tra thay đổi | 0,7 s | 0,08 s |
| CPU khi rảnh trong Zalo | 14 % một nhân | 2 % một nhân |
| `uia.selection.timeout` | hơn 4 000 lần trong log | 0 |

## Chưa làm / chưa kiểm

- Chưa dịch thật qua OpenAI với 1.10.0/1.10.1; chưa bấm chip đến lúc ra bản dịch; chưa xem tận mắt popup hiện sớm; chưa đo `ai.usage` thật.
- WhatsApp: đã có ngữ cảnh bằng UIA3 (1.10.1). Chưa dùng `TextPattern.GetSelection()` của Document để lấy vùng bôi đen không cần Ctrl+C (probe cho thấy chạy được). Chưa đo CPU của WhatsApp khi bật accessibility.
- `tests/ctx` chưa cập nhật cho mã 1.9.9; chưa có test tự động cho chip cử chỉ và bộ nhớ theo bong bóng (đã kiểm bằng chạy thật).
- Độ trễ còn lại nằm ở OpenAI (chữ đầu tiên trung vị 1,4 s). Hướng còn lại cần chủ app quyết vì tốn phí: `service_tier: "priority"` của OpenAI; hoặc đổi model (luật hiện giữ `gpt-6-luna`).
- EXE chưa ký số.

## Cách build lại

```powershell
cd D:\Download\MSrans-1.9.9\MSTrans-1.10
dotnet publish src/MSTrans.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none --configfile NuGet.Config -o dist/MSTrans-1.10.1-win-x64
```

Xem trước giao diện không cần API: `tools/preview` (xuất PNG popup và Cài đặt).

## Công cụ trong `tools/`

- `assemble_src.py`, `bundle_extract.py`, `extract_ocrpack.py`: dựng nguồn từ EXE và tách gói OCR.
- `uiaprobe/`: dò cây UIA Zalo/WhatsApp, chỉ đọc. Không tham số: Zalo. `wa3` / `wa3 tree` / `wa3 rows`: WhatsApp qua UIA3. `wa2`: so với UIA2.
- `preview/`: ảnh xem trước giao diện.
- `live-tracker.ps1`, `live-chip.ps1`: chạy thật (đưa app chat lên trước, dữ liệu thử tách riêng). `live-tracker.ps1 -App WhatsApp.Root` cho WhatsApp; xong trả lại cửa sổ trước đó.
