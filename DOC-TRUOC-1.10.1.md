# MSTrans 1.10.1 — đọc trước khi dùng

Bản này dựa trên 1.10.0. Cài đặt, API key và phím F1–F4 dùng chung với bản cũ. Ba thay đổi mới đều có công tắc trong **Cài đặt → Tối ưu & chi phí**, bật sẵn.

## Thay đổi

### 1. WhatsApp có ngữ cảnh hội thoại

Trước đây app không đọc được khung chat WhatsApp. Lần dịch nào trên WhatsApp cũng không có tin trước đó đi kèm.

Giờ app đọc ngầm khung chat WhatsApp giống Zalo:

- Đọc các tin đang có trong khung chat, kèm người nói ("Bạn" hay người kia) và tên cuộc chat.
- Mỗi lượt đọc mất 26–98 ms, nhanh hơn Zalo nhiều. MSTrans gần như không tốn CPU (0,36 s trong 45 s).
- Chỉ đọc khi WhatsApp đang ở trước. Không bấm, không gõ gì vào WhatsApp. Không lưu nội dung tin ra đĩa hay log.
- Tên chat giúp "Bộ nhớ dịch" và "Nhớ theo người" (nếu bạn bật) nhận đúng người trên WhatsApp.

Công tắc: **Đọc ngữ cảnh trên WhatsApp**. Lưu ý: khi app đọc, WhatsApp bật chế độ hỗ trợ đọc màn hình nên có thể tốn thêm chút CPU. Nếu thấy WhatsApp chậm hơn, tắt công tắc này.

### 2. Khung dịch hiện ngay khi bấm

- Trước đây khung dịch chỉ hiện sau khi app sao chép xong đoạn bôi đen (trung vị 0,3 s, có lúc 0,7 s).
- Giờ khung "Đang lấy nội dung để dịch…" hiện ngay khi bạn bấm F1/F2 hoặc chip Dịch.
- Cùng lúc đó, app làm nóng kết nối tới OpenAI và đọc lại khung chat. Ba việc chạy song song thay vì lần lượt.

Công tắc: **Hiện khung dịch ngay khi bấm**.

### 3. Yêu cầu gửi AI xếp lại cho prompt caching

- Phần hướng dẫn cố định và thuật ngữ cá nhân đi trước. Tin cần dịch và chiều dịch đi sau cùng.
- Khi yêu cầu đủ dài, OpenAI dùng lại phần đầu đã xử lý, nên rẻ hơn và nhanh hơn một chút.
- Nội dung gửi đi không đổi, chỉ đổi thứ tự. Model vẫn là GPT-6 Luna, vẫn không lưu ở OpenAI (`store=false`).

Công tắc: **Gửi phần hướng dẫn cố định lên trước**.

Log ghi thêm dòng `ai.usage` cho mỗi lần dịch. Dòng này chỉ có số token: gửi đi, lấy từ cache, nhận về. Không có nội dung tin.

## Kỳ vọng thực tế về tốc độ

Phần lớn thời gian một lần dịch là chờ OpenAI: trung vị 2,0 s, chữ đầu tiên sau 1,4 s. Bản này rút phần app tự thêm và làm khung hiện sớm hơn. Phần chờ OpenAI gần như không đổi:

- Phần cố định của yêu cầu khoảng 650 token. OpenAI chỉ dùng cache khi phần trùng từ 1 024 token trở lên.
- Vì vậy với yêu cầu ngắn, prompt caching có thể chưa có tác dụng.
- Dòng `ai.usage` sẽ cho biết thực tế sau vài ngày dùng.

## Cách cập nhật

1. Chuột phải biểu tượng MSTrans ở khay, chọn **Thoát**.
2. Chạy `MSTrans.exe` trong gói 1.10.1. Giữ gói 1.10.0 để quay lại khi cần.
3. Mở WhatsApp, vào một cuộc chat. Sau 1–2 giây app đã có ngữ cảnh.

## Đã kiểm tra

- Build Release và đóng gói một file: 0 lỗi.
- Tự kiểm tra trên EXE đóng gói: **9/9 đạt**. Có thêm hai mục:
  - tách đúng chữ một dòng tin WhatsApp;
  - thứ tự yêu cầu gửi AI, model và `store=false`.
- Chạy thật với WhatsApp đang mở, dùng dữ liệu thử tách riêng, không có API key. Số liệu ở mục 1.
- Ảnh trang Cài đặt có ba công tắc mới: `docs/research/screenshots/settings-options-1.10.1.png`.

## Chưa kiểm tra

- **Chưa dịch thật qua OpenAI** với bản này. Kiểm thử không dùng API key của bạn. Vì vậy chưa đo được độ trễ mới và tỉ lệ cache.
- **Chưa bấm F1 hay chip đến tận lúc ra bản dịch** trên WhatsApp. Chưa xem tận mắt khung dịch hiện sớm. Đường lấy chữ vẫn là Ctrl+C như cũ.
- Chưa kiểm tra nội dung từng tin đọc được. Kiểm thử chỉ đếm số tin và số tin biết người nói.
- WhatsApp để giao diện tiếng Việt hoặc tiếng Anh. Ngôn ngữ khác vẫn đọc được tin, nhưng tin đã cuộn khỏi màn hình có thể bị nhận sai người nói.

## Nếu có vấn đề

- Log ở `%LOCALAPPDATA%\MSTrans\Logs`. Dòng `context.background.whatsapp` ghi số dòng, số tin, số tin biết người nói và thời gian mỗi lượt đọc.
- Ngữ cảnh WhatsApp sai hoặc WhatsApp chậm: tắt **Đọc ngữ cảnh trên WhatsApp**.
- Khung dịch nhảy chỗ hoặc hiện thừa: tắt **Hiện khung dịch ngay khi bấm**.
- Bản dịch khác thường: tắt **Gửi phần hướng dẫn cố định lên trước** để dùng thứ tự cũ.
- Quay lại 1.10.0: thoát 1.10.1 từ khay rồi chạy EXE cũ. Cài đặt không đổi định dạng.
