# MSTrans 1.10.3 — đọc trước khi dùng

Bản này sửa lỗi Zalo bị giật vì bộ đọc ngầm. Mọi tính năng và cài đặt khác giữ nguyên như 1.10.2.

## Vì sao Zalo bị giật

Từ 1.9.4 đến 1.10.2, app đọc ngữ cảnh Zalo bằng cách hỏi cây giao diện của Zalo. Mỗi câu hỏi phải chờ luồng giao diện của chính Zalo trả lời, khoảng 17 ms mỗi phần tử, nên Zalo khựng đúng lúc bạn đang cuộn hoặc gõ.

Log thật từ 19 đến 23/10:

| Chỉ số | Giá trị |
|---|---|
| Thời gian đọc ngầm Zalo, trên khoảng 4 giờ Zalo mở ở phía trước | khoảng 2 giờ |
| Một lượt đọc | trung vị 3,9 s, p90 10,4 s |
| Lần dịch có ngữ cảnh | 38/163 (23 %) |

Từ 24/10 bạn đã tắt "Đọc ngầm". Sau đó 58/58 lần dịch không có ngữ cảnh, và mỗi lần bấm dịch app vẫn hỏi giao diện Zalo rồi chờ hết giờ (0,65 s).

## Thay đổi

### 1. Zalo: đọc ngữ cảnh từ màn hình, không hỏi Zalo nữa

- App chụp vùng cửa sổ Zalo, tự tìm khung tin theo màu nền, rồi nhận diện chữ ngay trên máy (OCR tiếng Việt, Anh, Trung giản thể).
- Tin bên trái được ghi là của người kia, tin bên phải là của bạn. Dòng giờ và dòng "Đã nhận" bị lọc bỏ.
- Ảnh chỉ nằm trong bộ nhớ, không ghi ra đĩa và không gửi lên mạng. Log chỉ ghi số liệu, không ghi chữ.
- Khi Zalo ở phía trước nhưng bị cửa sổ khác che (kể cả popup của MSTrans), app lấy hình cửa sổ qua Windows thay vì chụp màn hình.

| Chỉ số (đo trên Zalo thật) | 1.10.2 | 1.10.3 |
|---|---:|---:|
| Số câu hỏi gửi vào Zalo | hàng nghìn mỗi giờ | 0 |
| Một lượt đọc | 3,9 s, chiếm luồng của Zalo | 0,4–0,5 s, chỉ trong MSTrans |
| Tin đọc được mỗi lượt | — | 16–28 tin, biết người gửi 85–100 % |
| CPU của MSTrans khi để Zalo mở | 2 % một nhân | 3 % một nhân |
| CPU của Zalo | — | không tăng (Zalo tự dùng khoảng 35 % một nhân kể cả khi tắt MSTrans) |

### 2. Đọc ngầm chỉ chạy khi bạn ngừng tay

- Zalo và WhatsApp chỉ được đọc ngầm sau 1 giây không gõ phím, không dùng chuột.
- Khi bạn đang gõ hay cuộn, app không làm gì với cửa sổ chat.
- Màn hình chat không đổi thì app cũng không đọc lại.

### 3. Lấy ngữ cảnh khi bấm dịch

- Nếu tin bạn chọn đã có trong bộ nhớ, app dùng ngay, không chờ đọc lại.
- **Kể cả khi "Đọc ngầm" đang tắt**, bấm dịch trên Zalo vẫn có ngữ cảnh: app nhận diện màn hình một lần (khoảng 0,8 s). Lần dịch sau trong cùng màn hình gần như tức thì.
- Không còn đường dự phòng nào hỏi giao diện Zalo.

Đo thật, đọc ngầm tắt: lần dịch đầu lấy ngữ cảnh mất 0,83 s, có 15 tin, biết người gửi 13/15. Lần sau: 0 ms.

## Công tắc

Cài đặt → **Tối ưu & chi phí** → **"Zalo: đọc ngữ cảnh từ màn hình"**, mặc định bật. Tắt đi thì quay về cách đọc giao diện Zalo như 1.10.2.

## Gợi ý

- Bạn có thể bật lại **"Đọc ngầm ngữ cảnh hội thoại"**: Zalo không còn bị hỏi giao diện nữa, nên ngữ cảnh luôn sẵn khi bấm dịch.
- Nếu Zalo vẫn chậm, hãy thoát hẳn Zalo rồi mở lại một lần. Các bản trước đã bật chế độ hỗ trợ đọc màn hình trong Zalo, và chế độ này có thể còn bật cho tới khi Zalo khởi động lại. Đây là suy đoán, chưa đo được.

## Chưa làm

- **Smart Translate (F3) và "Thay vào ô chat" trên Zalo** vẫn hỏi giao diện Zalo một lần mỗi lần bấm, để đọc và thay bản nháp. Đây là thao tác bạn chủ động bấm, không chạy ngầm.
- **Nhớ theo người** và **dịch trước** cần tên cuộc chat. Hai tính năng này chưa nhận được tên khi Zalo đọc bằng màn hình (cả hai đang tắt trong cài đặt của bạn).
- **Ảnh động trong khung chat** (sticker, GIF) có thể làm màn hình "đổi" liên tục, khiến app nhận diện lại nhiều hơn. Phần tốn thêm nằm ở CPU của MSTrans, không ảnh hưởng Zalo.
- Chưa thử với giao diện Zalo nền sáng. Phần tách chữ có xử lý cả nền sáng, nhưng mới đo thật trên nền tối.
