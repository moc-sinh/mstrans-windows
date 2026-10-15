# MSTrans 1.10.2 — đọc trước khi dùng

Bản này dựa trên 1.10.1. Cài đặt, API key và phím F1–F4 dùng chung với bản cũ. Thay đổi mới có công tắc trong **Cài đặt → Tối ưu & chi phí**, bật sẵn.

## Thay đổi

### Dịch trên WhatsApp không còn ghi đè clipboard

Trước đây, khi bạn bôi đen tin trên WhatsApp rồi bấm F1 hoặc chip Dịch, app bấm Ctrl+C thay bạn để lấy chữ. Thứ bạn đã sao chép trước đó bị thay bằng đoạn tin vừa bôi đen.

Giờ app đọc thẳng đoạn bôi đen từ WhatsApp, không bấm Ctrl+C:

- Clipboard giữ nguyên thứ bạn đã sao chép.
- Lấy chữ nhanh hơn: khoảng 3 ms, lần đầu sau khi mở app khoảng 60 ms. Không phải chờ bạn nhả phím tắt.
- Khi bấm F1, khung dịch hiện cạnh đoạn bôi đen thay vì cạnh con trỏ chuột.
- Không bấm, không gõ gì vào WhatsApp. Không lưu nội dung tin ra đĩa hay log. Log chỉ ghi số ký tự lấy được.

Một số trường hợp app vẫn dùng Ctrl+C như cũ (clipboard sẽ bị thay như trước):

- Đoạn bôi đen có hình, biểu tượng hoặc emoji dạng ảnh ở giữa. Đọc thẳng sẽ mất các ký tự đó, Ctrl+C thì không.
- Đoạn bôi đen nằm ngoài khung chat, ví dụ trong danh sách chat bên trái.
- Đoạn bôi đen đã cuộn khỏi màn hình.
- WhatsApp không trả lời trong 0,5 s.

Công tắc: **Lấy đoạn bôi đen trên WhatsApp không qua clipboard**. Zalo chưa đổi, vẫn dùng Ctrl+C.

Lưu ý: nếu bạn bật **Tự sao chép kết quả nếu không thay trực tiếp**, bản dịch vẫn được chép vào clipboard như trước. Thay đổi này chỉ bỏ việc chép đoạn tin gốc.

## Cách cập nhật

1. Chuột phải biểu tượng MSTrans ở khay, chọn **Thoát**.
2. Chạy `MSTrans.exe` trong gói 1.10.2. Giữ gói 1.10.1 để quay lại khi cần.

## Đã kiểm tra

- Build Release và đóng gói một file: 0 lỗi.
- Tự kiểm tra trên EXE đóng gói: **10/10 đạt**. Mục mới kiểm cách app xử lý đoạn bôi đen:
  - bỏ biểu tượng ở hai đầu;
  - trả về Ctrl+C khi có ảnh ở giữa, khi nằm ngoài khung chat, hoặc khi rỗng.
- Chạy thật với WhatsApp đang mở, gọi đúng phần đọc đoạn bôi đen của app, không có API key:
  - Không bôi đen: app chuyển sang Ctrl+C.
  - Bôi đen một dòng trong tin: lấy đúng số ký tự và vị trí, mất 3 ms.
  - Cả dòng tin có biểu tượng ở giữa: chuyển sang Ctrl+C.
  - Bôi đen trong danh sách chat: chuyển sang Ctrl+C.
  - WhatsApp không bị đưa lên trước hay mất focus.
- Ảnh trang Cài đặt có công tắc mới: `docs/research/screenshots/settings-options-1.10.2.png`.

## Chưa kiểm tra

- **Chưa bôi đen bằng chuột rồi bấm F1 hay chip đến tận lúc ra bản dịch.** Việc này cần API key và đưa WhatsApp lên trước. Khi thử, vùng bôi đen được tạo qua UI Automation, không bằng chuột.
- Chưa thử tin có emoji. Nếu WhatsApp đưa emoji ra dạng ảnh, tin có emoji sẽ đi đường Ctrl+C như cũ.
- Chưa dịch thật qua OpenAI với bản này. Model vẫn là GPT-6 Luna, vẫn không lưu ở OpenAI (`store=false`).

## Nếu có vấn đề

- Log ở `%LOCALAPPDATA%\MSTrans\Logs`. Dòng `capture.whatsapp.uia` ghi kết quả mỗi lần lấy chữ trên WhatsApp:
  - `result=text` là lấy thẳng được;
  - `none` hoặc `timeout` là đã chuyển sang Ctrl+C;
  - kèm số ký tự và thời gian.
- Chữ lấy được thiếu hoặc thừa so với đoạn bôi đen: tắt **Lấy đoạn bôi đen trên WhatsApp không qua clipboard** để quay lại Ctrl+C.
- Quay lại 1.10.1: thoát 1.10.2 từ khay rồi chạy EXE cũ. Cài đặt không đổi định dạng; công tắc mới bị bản cũ bỏ qua.
