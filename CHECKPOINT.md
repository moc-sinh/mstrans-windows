# MSTrans 1.10 — Checkpoint 15/10/2026 (chiều)

## Trạng thái

- **Bản 1.10.0 đã đóng gói:** `dist/MSTrans-1.10.0-win-x64.zip`, kèm file `.sha256`. EXE một file 82,7 MB, `SELF-CHECK` đạt (7/7).
- Ghi chú phát hành cho người dùng: [DOC-TRUOC-1.10.0.md](DOC-TRUOC-1.10.0.md).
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

## Số liệu đo trực tiếp (Zalo 26.10.11, dữ liệu thử tách riêng, không có API key)

| Chỉ số | Trước | Sau |
|---|---:|---:|
| Lượt đọc ngầm khi không có tin mới | trung vị 12 s | 0,9 s |
| Lượt kiểm tra thay đổi | 0,7 s | 0,08 s |
| CPU khi rảnh trong Zalo | 14 % một nhân | 2 % một nhân |
| `uia.selection.timeout` | hơn 4 000 lần trong log | 0 |

## Chưa làm / chưa kiểm

- Chưa dịch thật qua OpenAI với 1.10.0; chưa bấm chip đến lúc ra bản dịch.
- WhatsApp 2.2639 không phơi nội dung qua UIA, nên chưa có ngữ cảnh trên WhatsApp. Hướng làm: OCR vùng chat khi bấm dịch, hoặc thử UIA3 (COM) với WebView2.
- `tests/ctx` chưa cập nhật cho mã 1.9.9; chưa có test tự động cho chip cử chỉ và bộ nhớ theo bong bóng (đã kiểm bằng chạy thật).
- Đề xuất còn lại từ nghiên cứu: rút gọn prompt và tận dụng prompt caching của OpenAI; hiện popup sớm hơn và chạy lấy ngữ cảnh song song với gọi AI.
- EXE chưa ký số.

## Cách build lại

```powershell
cd D:\Download\MSrans-1.9.9\MSTrans-1.10
dotnet publish src/MSTrans.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o dist/MSTrans-1.10.0-win-x64
```

Xem trước giao diện không cần API: `tools/preview` (xuất PNG popup và Cài đặt).

## Công cụ trong `tools/`

- `assemble_src.py`, `bundle_extract.py`, `extract_ocrpack.py`: dựng nguồn từ EXE và tách gói OCR.
- `uiaprobe/`: dò cây UIA Zalo/WhatsApp, chỉ đọc.
- `preview/`: ảnh xem trước giao diện.
- `live-tracker.ps1`, `live-chip.ps1`: chạy thật trên Zalo (đưa Zalo lên trước, dữ liệu thử tách riêng).
