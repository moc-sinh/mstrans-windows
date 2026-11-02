# MSTrans 1.10.4 — đọc trước khi dùng

Bản này làm hai việc: **giữ nguyên @tên (tag) khi dịch tin gửi đi**, và **dịch tin của bạn mà không cần bôi đen**. Mọi tính năng khác giữ nguyên như 1.10.3.

## Vì sao trước đây mất tag

Nhật ký thật từ 26/10 đến 02/11:

| Chỉ số | Giá trị |
|---|---|
| Lần dịch tin gửi đi | 144 (WhatsApp 110, Zalo 34), tất cả đều qua bôi đen + F2 |
| Lần bấm "Thay vào ô chat" | 0 |
| F3 (Smart Translate) trên Zalo | hết giờ 6/6 lần, chưa lần nào đọc được ô soạn |

Cách dùng quen là bôi đen cả câu (kể cả @tên), bấm F2, rồi Ctrl+V dán đè. Trong Zalo và WhatsApp, @tên là một **thẻ**, không phải chữ. Dán lại chữ "@Olga Kashparova" chỉ ra chữ thường màu đen, người kia không được tag. Ngoài ra AI đôi khi viết lại phần @tên.

## Thay đổi

### 1. Phím Soạn tin (F2) không cần bôi đen

- Gõ xong trong ô soạn của Zalo hoặc WhatsApp, bấm **F2**: MSTrans tự lấy cả ô soạn để dịch.
- Nếu bạn có bôi đen một đoạn, F2 vẫn dịch đúng đoạn đó như cũ.
- MSTrans lấy chữ bằng Ctrl+A, Ctrl+C trong ô soạn, rồi đưa con trỏ về cuối dòng. App không bấm Enter và không gửi tin.
- **WhatsApp:** app biết ngay con trỏ đang ở ô soạn (hỏi giao diện WhatsApp, khoảng 10 ms), nên không phải chờ.
- **Zalo:** app thử Ctrl+C trước. Nếu sau 0,48 s không có gì được chép thì mới lấy cả ô soạn. Không hỏi giao diện Zalo, nên Zalo không bị giật.
- Nếu con trỏ không ở ô soạn (ví dụ bạn vừa bấm vào một tin), Ctrl+A có thể bôi xanh cả khung chat. App thấy chữ chép được dài hơn 20 dòng nên không dịch, và popup nhắc bạn bấm vào ô soạn. Bấm chuột ra chỗ khác để bỏ vùng xanh.

### 2. Giữ nguyên @tag khi thay vào ô chat

- Sau khi dịch, popup ghi **"bấm Thay vào ô chat để giữ nguyên @tag"**. Bấm nút đó: MSTrans chỉ thay phần chữ trước và sau @tên, không đụng vào thẻ @tên.
- Mỗi phần được chọn bằng Shift + phím mũi tên, rồi chép ngược ra để so với bản nháp trước khi dán. Lệch một ký tự là dừng ngay, ô chat giữ nguyên.
- Thay xong, app đọc lại cả ô chat để chắc nội dung đúng bằng bản dịch. Bản dịch đầy đủ nằm trong clipboard.
- Câu lệnh gửi AI có thêm luật: chép nguyên từng @tên, không dịch, không phiên âm, giữ đúng chỗ.
- **Với tin có @tag, đừng dùng Ctrl+A rồi Ctrl+V như trước**, vì cách đó vẫn làm mất tag.

| Tin trong ô soạn | Kết quả khi bấm "Thay vào ô chat" |
|---|---|
| `@Olga Kashparova Tôi muốn dịch` | thay phần sau, giữ tag |
| `Chào @Olga, em gửi hóa đơn` | thay phần trước và phần sau, giữ tag |
| `@Olga @Elena xin chào` | giữ cả hai tag (đứng liền nhau) |
| `@Olga chào chị, @Elena cảm ơn` | không thay, báo "Các @tag nằm rải rác…": dồn tag lên đầu câu rồi dịch lại |
| AI viết lại @tên | không thay, báo để bạn bấm F2 dịch lại |
| Bạn gõ thêm trong lúc chờ dịch | không thay ("Bạn đã sửa nội dung…") |
| Tin không có @tag | thay cả ô soạn |

### 3. Công tắc

- Cài đặt → **Tối ưu & chi phí** → **"Phím Soạn tin: không bôi đen thì dịch cả ô soạn, giữ nguyên @tag"**. Mặc định bật; tắt thì F2 chạy như 1.10.3.
- Công tắc có sẵn **"Tự thay toàn bộ bản nháp khi có thể xác minh an toàn"** (mục Smart Translate, đang tắt trên máy bạn) giờ áp dụng cả cho cách mới. Nếu bật, F2 dịch xong sẽ tự thay vào ô chat và giữ tag, không cần bấm nút. App chỉ tự thay khi bạn đã ngừng gõ 0,6 s.

## Đã kiểm

- `SELF-CHECK` 12/12, thêm mục `mentions` (tách phần giữ và phần thay quanh @tên).
- Bấm phím thật vào một ô soạn giả lập bằng Chromium (cùng lõi với Zalo và WhatsApp), trong đó @tên là thẻ không sửa được: **12/12 tình huống đạt**. Các tình huống gồm: tag đầu câu, tag giữa câu, hai tag liền nhau, nhiều dòng, emoji, dấu cách cuối, tag rải rác, AI đổi tên, bạn gõ thêm, con trỏ ngoài ô soạn, tag kiểu chữ thường. Đọc ô soạn mất 46–156 ms, thay mất 0,28–0,85 s.
- WhatsApp: dò cây giao diện (chỉ đọc) xác nhận ô soạn nằm trong khung chat, ô tìm kiếm thì nằm ngoài.

## Chưa kiểm, còn rủi ro

- **Chưa thử trên Zalo và WhatsApp thật.** Cần bạn bấm thử với một tin thật. Nếu ô soạn của Zalo xử lý phím khác ô soạn Chromium chuẩn, MSTrans sẽ dừng với lời báo "Không chọn đúng được phần cần thay…" chứ không sửa sai ô chat.
- Biểu tượng cảm xúc dạng ảnh của Zalo trong ô soạn có thể làm việc chọn bằng phím bị lệch. Khi đó app dừng, bạn dùng Sao chép.
- Trình duyệt Edge có tính năng gợi ý chữ. Khi thử trên Edge, phím End/→ có lần nhận luôn một chữ gợi ý. Dữ liệu WebView2 của WhatsApp không có cài đặt này, và Zalo không chạy trên Edge, nên rủi ro thấp.
- Tin có nhiều @tag nằm rải rác chưa thay được (app từ chối, không làm mất tag).
- Nếu bạn chuyển sang cửa sổ khác đúng lúc app đang thay (dưới 1 s), một phần chữ trong ô chat có thể còn đang được chọn. Gõ tiếp sẽ đè lên phần đó.
