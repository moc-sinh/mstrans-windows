# MSTrans 1.11 — Checkpoint 02/11/2026

## Trạng thái

- **Bản 1.11.0 đã đóng gói, chưa cài, chưa commit:** `dist/MSTrans-1.11.0-win-x64.zip` (+ `.sha256`), `SELF-CHECK` 14/14 trên EXE đóng gói. Ghi chú cho người dùng: [DOC-TRUOC-1.11.0.md](DOC-TRUOC-1.11.0.md). Gồm cả 1.10.4. Máy vẫn chạy 1.10.3.
- 1.11.0, theo nhật ký 26/10–02/11 (197 lần dịch nhanh, 184 yêu cầu AI đều là `translate`):
  - **Đã gỡ** (mỗi mục 0 lần dùng, hoặc hỏng):
    - F3 Smart Translate; F4 dịch hội thoại (`ConversationWindow`, `ChatRegionWindow`, phần UIA/CapturePixels của `VisibleConversationCapture`); viết lại / gợi ý trả lời.
    - Kiểm tra nghĩa (giữ `MeaningCheck.cs`, vì đó là bộ kiểm số trên máy); nhớ theo người (`Contact*`); dịch trước (`Pretranslator*`).
    - Gateway; Telegram/Messenger; chế độ tiết kiệm; chế độ clipboard; `OptimizationOptions` cùng 17 công tắc (các công tắc đang bật nay luôn bật); `ChatContextCapture` (UIA2 lúc bấm dịch).
  - **`AppSettings`** chỉ còn các mục đang dùng; file cũ vẫn nạp được, khoá lạ bị bỏ qua.
  - **Cài đặt** viết lại thành hai thẻ: "Dịch" và "Kết nối AI". **Khay** còn 5 mục.
  - **Nhóm 1–5 từ bản mobile** nằm ở `TranslationRules.cs`:
    - Phần chung và `TradeTerms` (~80 thuật ngữ, công tắc `TradeTermsEnabled`) đứng đầu câu lệnh, để cache được.
    - Luật theo ngôn ngữ đích (`For`): đổi 万/亿 ↔ nghìn/triệu/tỷ; văn phong zh/en/ja/ko; Hán Việt; xưng hô.
    - `MeaningCheck.Numbers` hiểu 万/萬/亿/億/千, số sát chữ Hán, bỏ số chú thích trong ngoặc.
  - **Ngữ cảnh:**
    - `CaptureExclusion` (`WDA_EXCLUDEFROMCAPTURE`) áp cho `PassiveWindow` (popup, chip). `ChatWindows.IsRegionUnobscured` và `ChatScreen.OwnWindowOver` bỏ qua các cửa sổ này, nên Zalo luôn được chụp từ màn hình.
    - `ScreenRefreshBudget` 1,5 → 2,5 s; WhatsApp có mức riêng 0,9 s. Lượt ép đọc WhatsApp bằng UIA3 kể cả khi tắt đọc ngầm.
    - Thêm log `context.background.miss`.
  - **Đã kiểm:**
    - `tools/draftprobe`: 12 ca phím; `exclude` (1500/1500 → 0/1500); `screen <ảnh>` trên ảnh Zalo thật (khung 396,133 1250x972; OCR 1,9 s); `settings <file>` nạp đúng `settings.json` thật.
    - `tools/preview`: ảnh Cài đặt, popup, cửa sổ chính.
  - **API thật** (`draftprobe api <settings.json>`, key người dùng, đã được đồng ý 02/11):
    - 8/8 câu mẫu đạt: @mention đầu/giữa câu, 2,5 triệu → 250万, 1.2亿 → 120 triệu, 5万 → 50 nghìn tệ, 40斤 → 40 cân (20 kg), Hán Việt, 正关/浦寨, viết tắt, chứng từ.
    - Đầu vào 2.622–2.793 token; 5/8 lần `cached` = 2.529–2.658 (chỉ trượt ở lần đầu và lần đầu khi đổi ngôn ngữ đích); mỗi câu 1,4–3,9 s.
  - **Chưa kiểm:** Zalo/WhatsApp thật.
  - **Còn mã chết vô hại:** khối UIA2 trong `ConversationContextTracker` (`EnsureContainer`… `ReadTitle`); hàm UIA trong `ChatContextAdapter`; `SelectionTranslateService` chế độ dò UIA; nhánh Selection/Draft của `QuickInsertService`.
- Nguồn từ 84 file / 15.329 dòng (1.10.3) còn 75 file / 13.150 dòng.

## 1.10.4 (gộp vào 1.11.0)

- **Bản 1.10.4 đã đóng gói, chưa cài, chưa commit:** `dist/MSTrans-1.10.4-win-x64.zip` (+ `.sha256`), `SELF-CHECK` 12/12 trên EXE đóng gói. Ghi chú: [DOC-TRUOC-1.10.4.md](DOC-TRUOC-1.10.4.md). Máy vẫn chạy 1.10.3.
- 1.10.4: phím Soạn tin (F2) không có vùng chọn thì đọc cả ô soạn bằng Ctrl+A, Ctrl+C (`DraftKeys.CopyDraftAsync`, nguồn `ChatTextOrigin.DraftCopy`, công tắc `DraftTranslateEnabled`). "Thay vào ô chat" cho nguồn này chỉ thay phần trước/sau khối @mention (`MentionText.PlanFor` + `DraftKeys.ReplaceAsync`: chọn bằng Shift+mũi tên từ hai đầu ô, chép lại để đối chiếu trước Ctrl+V, đọc lại cả ô sau khi thay). Prompt có luật chép nguyên @mention. WhatsApp: `ReadSelection` trả `Text ""` khi không chọn gì, `ComposerFocused` (UIA3) bỏ qua bước chờ Ctrl+C.
- Đã kiểm: `tools/draftprobe` (Edge `--app`, hồ sơ tạm, `mock.html` có @mention `contenteditable=false`) 12/12 ca đạt; `uiaprobe wa3 tree` xác nhận ô soạn WhatsApp nằm trong `aid=main`. **Chưa thử trên Zalo/WhatsApp thật.**
- Lý do (log 26/10–02/11): 144 lần dịch tin đi đều qua bôi đen + F2, 0 lần "Thay vào ô chat", F3 trên Zalo hết giờ 6/6; người dùng dán đè bằng Ctrl+V nên tag thành chữ thường. OpenAI cached=0 trên 184 lần dịch.
- So sánh bản iPhone/Android và đề xuất cho Windows: [docs/research/04-mobile-vs-windows.md](docs/research/04-mobile-vs-windows.md).

## Trước đó (1.10.3)

- **Bản 1.10.3 đang chạy trên máy** (cài đặt thật, từ 26/10 19:44): `dist/MSTrans-1.10.3-win-x64.zip`, commit 546b01c, `SELF-CHECK` 11/11. Ghi chú: [DOC-TRUOC-1.10.3.md](DOC-TRUOC-1.10.3.md).
- 1.10.3: Zalo đọc ngữ cảnh từ màn hình (chụp + dò khung theo màu + OCR Tesseract `vie+eng+chi_sim` trên ảnh chữ đen/trắng), không còn hỏi cây UIA của Zalo trong nền hay khi bấm dịch (`ChatScreen.cs`, `ConversationContextTracker.TickScreen`, công tắc `ZaloScreenContextEnabled`). Đọc ngầm Zalo/WhatsApp chỉ khi người dùng rảnh tay 1 s. Bấm dịch: tin đã có trong bộ nhớ thì dùng ngay; đọc ngầm tắt vẫn có ngữ cảnh Zalo bằng một lần OCR (~0,8 s).
- Lý do: log thật 19–23/10, đọc UIA chiếm Zalo ~2 giờ trên ~4 giờ dùng, chỉ 23 % lần dịch có ngữ cảnh; người dùng đã tắt đọc ngầm từ 24/10 vì lag.
- Còn hỏi UIA Zalo: F3 (đọc bản nháp) và "Thay vào ô chat", chỉ khi bấm. Nhớ theo người/dịch trước chưa có tên chat ở chế độ màn hình.

## Trước đó (1.10.2)


- **Bản 1.10.2 đã đóng gói:** `dist/MSTrans-1.10.2-win-x64.zip`, kèm file `.sha256`. EXE một file 82,8 MB, `SELF-CHECK` đạt (10/10). Commit a17a37e. Đang chạy trên máy với cài đặt thật từ 15:58.
- Ghi chú phát hành cho người dùng: [DOC-TRUOC-1.10.2.md](DOC-TRUOC-1.10.2.md) (bản trước: [DOC-TRUOC-1.10.1.md](DOC-TRUOC-1.10.1.md), [DOC-TRUOC-1.10.0.md](DOC-TRUOC-1.10.0.md)).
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

## 1.10.1 (commit 5cfe597)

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

## 1.10.2 (commit a17a37e)

**Lấy đoạn bôi đen trên WhatsApp không qua clipboard** (`WhatsAppSelectionEnabled`, mục "Tối ưu & chi phí", mặc định bật):

- `WhatsAppWebReader.ReadSelection(chat)`: `TextPattern.GetSelection()` của `Document` → `GetText(4001)` + `GetBoundingRectangles()`.
- `WhatsAppWebReader.Selected()` (hàm thuần, có self-check `whatsapp_selection`):
  - bỏ biểu tượng (U+FFFC) và khoảng trắng ở hai đầu;
  - trả `null` khi rỗng, khi còn U+FFFC ở giữa (ảnh/emoji mà Ctrl+C chép được thành ký tự), khi không dòng nào hiện trên màn hình, hoặc khi có dòng nằm ngoài khung `aid=main` (ví dụ danh sách chat bên trái).
- `MainWindow.CaptureTextAsync`: với app `whatsapp` (chế độ bôi đen, không phải chế độ clipboard) đọc qua UIA3 trước, trên luồng nền, chờ tối đa 500 ms; `null` hoặc quá giờ thì gửi Ctrl+C như cũ.
  - Không cần chờ nhả phím tắt như đường Ctrl+C.
  - F1, chip cử chỉ và đường dự phòng của Smart Translate đều đi qua đây. F1 khi tắt Dịch nhanh (`CaptureSelectionAndTranslateAsync`) cũng vậy.
- `TranslateQuickAsync`: khi chưa có vị trí (F1), hình chữ nhật của vùng chọn dùng làm `_quickAnchor` / `_quickSourceBounds`, nên popup đặt cạnh tin. Chip giữ vị trí cử chỉ như cũ.
- Mỗi lần đọc một dòng log `capture.whatsapp.uia result=text|none|timeout|<lỗi> chars=N ms=N`. Chỉ có độ dài, không có chữ.
- `MainWindow` dùng bản `WhatsAppWebReader` riêng, không chung với bộ đọc ngầm. Trong `ReadSelection` có `lock`, để một lần đọc quá giờ không giẫm lên lần sau.

Chạy thật (WhatsApp 2.2639 đang mở, không ở trước; dùng `wa3 sel test` và một chương trình thử gọi đúng `ReadSelection` trong `MSTrans.dll`):

| Tình huống | Kết quả |
|---|---|
| Không bôi đen | `null`; lần đầu 33–63 ms (tìm `Document` + `main`), sau đó 0–1 ms |
| Bôi đen một dòng trong tin | 3 ký tự, hình chữ nhật trong khung chat, 3 ms |
| Cả dòng tin có biểu tượng ở giữa | `null` → Ctrl+C |
| Bôi đen trong danh sách chat bên trái | `null` → Ctrl+C |
| Cửa sổ ở trước | không đổi |

Vùng chọn khi thử được tạo bằng `TextRange.Select()` qua UIA, không bằng chuột. Thử xong thu về con trỏ.

Dùng thật (log sản xuất, WhatsApp, API thật): đọc vùng bôi đen 42 ký tự trong 124 ms qua UIA3; 15 tin ngữ cảnh, tin cậy cao; OpenAI 2,1 s (chữ đầu 1,8 s); cả lần dịch 2,4 s; `ai.usage` 1 139 token vào, 0 cached, 35 ra.

## Số liệu đo trực tiếp (Zalo 26.10.11, dữ liệu thử tách riêng, không có API key)

| Chỉ số | Trước | Sau |
|---|---:|---:|
| Lượt đọc ngầm khi không có tin mới | trung vị 12 s | 0,9 s |
| Lượt kiểm tra thay đổi | 0,7 s | 0,08 s |
| CPU khi rảnh trong Zalo | 14 % một nhân | 2 % một nhân |
| `uia.selection.timeout` | hơn 4 000 lần trong log | 0 |

## Chưa làm / chưa kiểm

- Đã dịch thật 1 lần với 1.10.2 trên WhatsApp (tin gửi đi). Chưa dịch thật trên Zalo với 1.10.x; chưa bấm chip đến lúc ra bản dịch; chưa xem tận mắt popup hiện sớm; chưa đo `ai.usage` thật.
- WhatsApp: đã có ngữ cảnh (1.10.1) và lấy vùng bôi đen (1.10.2) bằng UIA3. Chưa đo CPU của WhatsApp khi bật accessibility.
- 1.10.2: chưa bôi đen bằng chuột rồi bấm F1/chip trong app thật (cần API key và đưa WhatsApp lên trước). Chưa biết emoji trong tin hiện ra là U+FFFC hay ký tự thật qua UIA (chat thử không có emoji). Nếu là U+FFFC, tin có emoji sẽ đi đường Ctrl+C.
- `tests/ctx` chưa cập nhật cho mã 1.9.9; chưa có test tự động cho chip cử chỉ và bộ nhớ theo bong bóng (đã kiểm bằng chạy thật).
- Độ trễ còn lại nằm ở OpenAI (chữ đầu tiên trung vị 1,4 s). Hướng còn lại cần chủ app quyết vì tốn phí: `service_tier: "priority"` của OpenAI; hoặc đổi model (luật hiện giữ `gpt-6-luna`).
- EXE chưa ký số.

## Cách build lại

```powershell
cd D:\Download\MSrans-1.9.9\MSTrans-1.10
dotnet publish src/MSTrans.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none --configfile NuGet.Config -o dist/MSTrans-1.10.2-win-x64
```

Xem trước giao diện không cần API: `tools/preview` (xuất PNG popup và Cài đặt).

## Công cụ trong `tools/`

- `assemble_src.py`, `bundle_extract.py`, `extract_ocrpack.py`: dựng nguồn từ EXE và tách gói OCR.
- `uiaprobe/`: dò cây UIA Zalo/WhatsApp, chỉ đọc. Không tham số: Zalo. `wa3` / `wa3 tree` / `wa3 rows`: WhatsApp qua UIA3. `wa3 sel`: vùng đang bôi đen (độ dài, hình dạng dòng, hình chữ nhật; không in chữ). `wa3 sel test`: chỉ chạy khi WhatsApp không ở trước; tự chọn dòng tin cuối qua UIA, đọc lại, rồi thu về con trỏ. `wa2`: so với UIA2.
- `preview/`: ảnh xem trước giao diện.
- `live-tracker.ps1`, `live-chip.ps1`: chạy thật (đưa app chat lên trước, dữ liệu thử tách riêng). `live-tracker.ps1 -App WhatsApp.Root` cho WhatsApp; xong trả lại cửa sổ trước đó.
