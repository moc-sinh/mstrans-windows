# MSTrans 1.10.0 — đọc trước khi dùng

Bản này build trên Windows từ mã của 1.9.9 bản vá popup ngang (bản bạn đang dùng), cộng giao diện XAML thật của 1.9.3. Mọi tính năng và cài đặt của 1.9.9 giữ nguyên. Cài đặt, API key và phím F1–F4 dùng chung với bản cũ.

## Thay đổi

### 1. Zalo hết giật, ngữ cảnh có sẵn khi dịch

Đo trên Zalo 26.10.11 đang mở trên máy này:

| Chỉ số | 1.9.9 (log 07–14/10) | 1.10.0 |
|---|---:|---:|
| Một lượt đọc ngầm khung chat | trung vị 12 s, có lượt 7 phút | 0,9 s khi không có tin mới |
| Kiểm tra "có tin mới không" | 0,7 s, mỗi 1,5 s | 0,08 s, mỗi 1,5–4 s |
| CPU của MSTrans khi để Zalo mở | 14 % một nhân | 2 % một nhân |
| Lần hỏi Zalo "đang bôi đen chữ gì" bị quá thời gian | hơn 4 000 lần | 0 lần |

- App nhớ chữ của từng bong bóng tin. Mỗi lượt chỉ đọc tin mới, không đọc lại cả khung.
- Khi mở một cuộc chat mới, app đọc dần từ tin mới nhất lên, khoảng 10–15 giây là đủ cả khung. Các tin mới nhất có trước.
- Quay lại Zalo từ app khác không phải tìm lại khung chat.

### 2. Chip "Dịch" hoạt động trên Zalo và WhatsApp

Zalo và WhatsApp không cho app khác biết bạn đang bôi đen chữ gì. Vì vậy chip cũ gần như không bao giờ hiện, mà còn làm Zalo giật.

- Giờ chip hiện ngay sau khi bạn **kéo chuột bôi đen hoặc nhấp đúp** trong khung tin.
- Bấm chip thì app lấy đoạn đã bôi đen bằng Ctrl+C, giống hệt phím F1, rồi dịch. Clipboard sẽ nhận đoạn gốc, sau đó nhận bản dịch nếu bạn bật tự sao chép.
- Chip tự ẩn khi bạn nhấp chỗ khác, bấm Esc, chuyển cửa sổ hoặc sau 8 giây.
- Bôi đen trong ô soạn ở cuối cửa sổ thì chip dịch sang ngôn ngữ gửi.
- Kéo chuột trong danh sách cuộc chat bên trái không làm chip hiện.

### 3. Popup lỗi dễ đọc hơn

- Thông báo lỗi giờ hiện ở cỡ chữ đọc được, không còn là dòng chữ mờ nhỏ.
- Lỗi API key, hết hạn mức, Gateway hoặc thiếu quyền model: popup hiện nút **Mở cài đặt** thay cho nút Thử lại.

### 4. Cài đặt gọn và nhất quán

- Mục "Tối ưu & chi phí" và mục "Phím dịch lấy tin từ đâu" nằm trong thẻ giống các mục khác.
- Bỏ các từ kỹ thuật: transcript, draft, context, request, Fallback.
- Tắt "Dịch nhanh ngay trong app chat" thì các tuỳ chọn con cũng mờ đi.
- Menu khay: "Cài đặt…" ngắn gọn hơn, có đường kẻ trước "Thoát".

## Cách cập nhật

1. Chuột phải biểu tượng MSTrans ở khay, chọn **Thoát**. Nút X chỉ ẩn cửa sổ.
2. Chạy `MSTrans.exe` trong gói 1.10.0. Giữ gói 1.9.9 để quay lại khi cần.
3. Vào Zalo, mở một cuộc chat và chờ khoảng 15 giây để app đọc ngầm xong.

## Đã kiểm tra

- Build Release và đóng gói một file self-contained: 0 lỗi.
- Tự kiểm tra trên EXE đóng gói: 7/7 đạt (phiên bản, ngôn ngữ, phím F, OCR Anh/Việt/Trung, thư viện).
- Chạy thật với Zalo đang mở, dùng dữ liệu thử tách riêng và không có API key, để đo đọc ngầm, CPU và chip. Số liệu nằm ở bảng trên.
- Xem ảnh các trạng thái popup và trang Cài đặt trong `docs/research/screenshots/`.

## Chưa kiểm tra

- **Chưa dịch thật qua OpenAI** với bản này, vì không dùng API key của bạn trong kiểm thử. Phần gọi AI, prompt và model không đổi so với 1.9.9.
- **Chưa bấm thử chip đến tận lúc ra bản dịch.** Đường lấy chữ bằng Ctrl+C là đường F1 sẵn có.
- **WhatsApp:** chip đã chuyển sang cách mới, nhưng WhatsApp 2.2639 không cho đọc nội dung khung chat. Vì vậy đọc ngầm ngữ cảnh trên WhatsApp vẫn chưa có (1.9.9 cũng vậy).
- **Bộ kiểm thử tự động `tests/ctx`** (59 bài từ 1.9.5) chưa được cập nhật cho mã 1.9.9.

## Nếu có vấn đề

- Log ở `%LOCALAPPDATA%\MSTrans\Logs` (không chứa nội dung tin). Dòng `context.background.slow` giờ ghi thêm số tin đọc mới và số tin lấy từ bộ nhớ. Dòng `context.background.stats` tóm tắt mỗi 30 giây.
- Thấy chip hiện lúc không mong muốn: tắt "Hiện nút Dịch cạnh đoạn bôi đen" trong Cài đặt.
- Quay lại 1.9.9: thoát 1.10.0 từ khay rồi chạy EXE cũ. Cài đặt không đổi định dạng.
