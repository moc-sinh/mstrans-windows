# MSTrans 1.11.0 — đọc trước khi dùng

Bản này gọn hơn và dịch đúng ngành hơn. Nó gồm cả phần của 1.10.4 (bản đó đóng gói nhưng chưa cài): **dịch tin của bạn không cần bôi đen** và **giữ nguyên @tag**. Chi tiết phần @tag xem [DOC-TRUOC-1.10.4.md](DOC-TRUOC-1.10.4.md).

## Cách dùng

| Việc | Làm thế nào |
|---|---|
| Đọc tin của đối tác | Bôi đen tin rồi bấm **F1**, hoặc bấm chip **Dịch** hiện cạnh vùng bôi đen |
| Gửi tin | Gõ tiếng Việt trong ô soạn, bấm **F2** (không cần bôi đen), bấm **Thay vào ô chat** (giữ @tag), rồi tự bấm Enter để gửi |
| Dịch chữ ngoài Zalo/WhatsApp | Bôi đen rồi bấm F1: cửa sổ MSTrans mở ra với bản dịch. Hoặc mở MSTrans từ khay, dán và dịch |

App không bao giờ tự gửi tin.

## 1. Dịch đúng hơn (lấy từ bản iPhone/Android)

- **Gói khoảng 80 thuật ngữ đông lạnh – hoa quả**, có cả ba thứ tiếng Việt, Trung, Anh. Ví dụ:
  - Hàng hoá: container lạnh 冷柜, cấp đông rời IQF 单冻, mạ băng 镀冰, chân gà 鸡爪, tôm HOSO/HLSO.
  - Thủ tục: GACC 海关总署, C/O 原产地证, kiểm dịch thực vật, chính ngạch 正关 / tiểu ngạch 边贸.
  - Cửa khẩu: Pò Chài 浦寨, Hữu Nghị 友谊关.
  - Thanh toán: tiền thanh toán nốt 尾款, L/C, T/T, MOQ.

  Bật/tắt ở Cài đặt → **Ngữ cảnh & thuật ngữ**.
- **Đổi số tiền đúng cách viết của từng tiếng**: 5万 → 50 nghìn; 1 tỷ → 10亿; 2,5 triệu → 2.5 million; 斤 → cân (0,5 kg).
- **Văn phong theo ngôn ngữ**:
  - Tiếng Trung giản thể: kiểu nhắn WeChat với khách hàng, nhà cung cấp.
  - Tiếng Trung phồn thể: kiểu Đài Loan.
  - Tiếng Anh: thương mại, tự nhiên.
  - Tiếng Nhật, tiếng Hàn: lịch sự.
- **Tên người và địa danh Trung Quốc đọc theo Hán Việt**: 王 Vương, 深圳 Thâm Quyến.
- **Hiểu chữ viết tắt khi chat**: ko, dc, đc, bn, sp…
- **Giữ nguyên @tên** khi dịch (từ 1.10.4).
- **Cảnh báo lệch số** nay hiểu 万/亿 và cả số đứng sát chữ Hán. Trước đây "订500台" dịch thành "đặt 500 chiếc" vẫn bị báo lệch nhầm.
- **Giọng văn** (Tự nhiên / Lịch sự / Thân mật) nay chọn được ngay trong Cài đặt.

**Chi phí** (đo bằng API thật, 8 câu):
- Mỗi lần dịch gửi khoảng 2.600–2.800 token, trước đây khoảng 950. Phần tăng thêm là gói thuật ngữ và các luật mới.
- 5/8 lần, OpenAI dùng lại 2.529–2.658 token đã xử lý (cache, khoảng 95 % đầu vào; phần này OpenAI tính rẻ hơn). Trước đây 0/184 lần được cache.
- Chỉ lần đầu tiên và lần đầu sau khi đổi ngôn ngữ đích là không trúng cache.

## 2. Bỏ những gì không dùng

Theo nhật ký từ 26/10 đến 02/11 (197 lần dịch, toàn bộ là F1, F2 và chip):

| Đã bỏ | Lý do |
|---|---|
| F3 Smart Translate | Hết giờ 7/7 lần, chưa lần nào chạy được. F2 giờ làm được việc của nó |
| F4 Dịch hội thoại (chọn vùng màn hình) | 0 lần dùng; 8 lần thử đầu tháng 10 đều lỗi |
| Viết lại, Gợi ý trả lời (cửa sổ chính) | 0 lần dùng |
| Kiểm tra nghĩa (dịch ngược) | 0 lần bấm |
| Nhớ dài hạn theo người | Đang tắt; với Zalo đọc bằng màn hình thì không chạy được |
| Dịch trước tin đến | Danh sách trống, 0 lần dùng |
| Kết nối Gateway riêng | Bạn dùng OpenAI key trực tiếp |
| Telegram/Messenger (thử nghiệm) | Đang tắt |
| Chế độ tiết kiệm, chế độ "lấy tin từ clipboard" | Không dùng |
| 17 công tắc "Tối ưu & chi phí" | Gom còn 5 ô trong Cài đặt. Các thứ bạn vẫn để bật (cache, streaming, đọc WhatsApp qua UIA3…) nay luôn bật |

Sau khi gọn:

- **Cài đặt** còn hai thẻ:
  - **Dịch**: phím F1/F2; ngôn ngữ và giọng văn; mục "Khi dịch"; mục "Ngữ cảnh & thuật ngữ".
  - **Kết nối AI**: chỉ có OpenAI key.
- **Khay** còn: Mở MSTrans · Cài đặt · Tạm dừng phím tắt · Xoá ngữ cảnh đã đọc · Thoát.
- **Popup dịch** còn: Thay vào ô chat · Sao chép · Thử lại.
- Mã nguồn từ 84 file / 15.329 dòng còn 75 file / 13.150 dòng.

Cài đặt cũ vẫn dùng được: phím, ngôn ngữ, API key và ngữ cảnh giữ nguyên (đã thử nạp file cài đặt của bạn).

## 3. Sửa lỗi hay thiếu ngữ cảnh

Nhật ký cũ cho thấy Zalo có 34/46 lần dịch không có ngữ cảnh, WhatsApp có 77/144 lần.

- **Zalo:**
  - Popup MSTrans hiện ngay khi bấm dịch và che một phần khung chat. App phải chụp Zalo bằng cách khác (`PrintWindow`), và cách này hay ra ảnh hỏng. 18/27 lần đọc lúc bấm dịch phải đi đường này.
  - Sửa: popup và chip của MSTrans được loại khỏi ảnh chụp màn hình (Windows 10 bản 2004 trở lên). App luôn chụp thẳng màn hình và thấy đúng phần Zalo dưới popup.
  - Thời gian chờ đọc màn hình lúc bấm dịch tăng từ 1,5 lên 2,5 giây, vì OCR cả khung chat đo được 1,3–2,7 giây. Thường không cần OCR lại, vì khung chat chưa đổi kể từ lần đọc sẵn.
- **WhatsApp:** khi chưa có sẵn tin trong bộ nhớ, app dùng cách đọc cũ (UIA2). Cách này không đọc được WhatsApp, chờ 0,65 giây rồi bỏ. Nay luôn đọc bằng UIA3 (khoảng 40 ms), kể cả khi tắt "Đọc sẵn khung chat".
- Khi vẫn thiếu ngữ cảnh, nhật ký ghi thêm dòng `context.background.miss` (chỉ số liệu), để lần sau đo được.

**Lưu ý:** ảnh chụp màn hình và chia sẻ màn hình (Zoom, Teams…) sẽ không thấy popup và chip MSTrans. Bạn vẫn nhìn thấy chúng bình thường trên màn hình.

## Đã kiểm

- **Dịch thật bằng API, 8 câu mẫu, đạt cả 8**, không có cảnh báo lệch số nhầm. Mỗi câu 1,4–2,9 giây; câu đầu 3,9 giây vì phải mở kết nối.

  | Câu gốc | Bản dịch |
  |---|---|
  | `@Olga Kashparova chị kiểm tra giúp em hoá đơn 26043 nhé, bên em chuyển khoản T/T hôm nay rồi ạ` | `@Olga Kashparova, could you please check invoice 26043 for me? We’ve already made the T/T payment today.` |
  | `Chào @Elena Ascherkina, bên em đã nhận đủ chứng từ, cảm ơn chị nhiều` | `Hello @Elena Ascherkina, we’ve received all the documents. Thank you so much.` |
  | `ok a, e gửi bill ngay, ko có j thì mai e chốt đơn nhé` | `Okay, I’ll send the bill right away. If there are no issues, I’ll finalize the order tomorrow.` |
  | `Giá chân gà loại B là 2,5 triệu một tấn, đặt cọc 30%…` | `B级鸡爪价格为每吨250万，定金30%，余款货到港后支付。` |
  | `Xe đi chính ngạch qua Pò Chài đang ùn ứ, chắc chậm 2 ngày` | `走正关的车在浦寨那边堵着，估计会慢2天。` |
  | `王总说这柜冻品明天到友谊关，单价5万一吨，大概40斤一件` | `Tổng giám đốc Vương nói container hàng đông lạnh này ngày mai sẽ đến cửa khẩu Hữu Nghị, giá 50 nghìn tệ một tấn, mỗi thùng khoảng 40 cân (20 kg).` |
  | `今年我们一共进了1.2亿的货` | `Năm nay bên tôi nhập tổng cộng 120 triệu tiền hàng.` |
  | `Please send the phytosanitary certificate and the original B/L by DHL, the reefer arrives in Hai Phong on 10/11.` | `Vui lòng gửi giấy chứng nhận kiểm dịch thực vật và vận đơn gốc qua DHL. Container lạnh sẽ đến Hải Phòng vào ngày 10/11.` |
- `SELF-CHECK` 14/14 trên EXE đóng gói. Hai mục mới: `numbers` (đổi 万/亿, số sát chữ Hán) và `prompt_rules` (luật theo chiều dịch, gói thuật ngữ, phần đầu câu lệnh dùng chung cho cache).
- Bấm phím thật vào ô soạn tin giả lập bằng Chromium: 12/12 tình huống đạt.
- Cửa sổ trong suốt giống popup:
  - chưa loại khỏi ảnh chụp: thấy 1500/1500 điểm;
  - sau khi loại: 0/1500.
- Bộ dò khung chat chạy trên ảnh Zalo bạn gửi: tìm đúng cột tin, bỏ qua bảng "Thông tin nhóm" và danh sách chat.
- Nạp file cài đặt thật của bạn: F1/F2, Việt/Anh, 15 tin, key giải mã được.
- Ảnh xem trước Cài đặt, popup và cửa sổ chính.

## Chưa kiểm, còn rủi ro

- Bản dịch thật mới thử 8 câu mẫu không kèm ngữ cảnh hội thoại. Khi số tiền trong tin gốc không ghi đơn vị, AI giữ nguyên là không ghi (250万, 120 triệu). Riêng câu tiếng Trung có 万, AI tự hiểu là tệ.
- **Chưa thử trên Zalo/WhatsApp thật**: F2 không bôi đen, "Thay vào ô chat" giữ tag, và ngữ cảnh lúc bấm dịch.
- Gói thuật ngữ do tôi soạn lại theo danh mục của bản mobile, vì không trích được nguyên văn phần tiếng Trung. Bạn nên xem qua vài mục chuyên ngành.
- Ảnh Zalo bạn gửi đã bị thu nhỏ, nên OCR trên đó kém hơn khi chạy thật. Riêng chữ @tên màu xanh bị mất khi chuyển ảnh sang đen trắng; ngữ cảnh vẫn dùng được, chỉ thiếu tên người được tag.
- Một ít mã cũ không còn chạy tới (đường đọc giao diện UIA cũ) vẫn nằm trong nguồn. Không ảnh hưởng gì khi dùng.

## Quay lại bản cũ

Thư mục `dist/MSTrans-1.10.3-win-x64` vẫn còn. Thoát 1.11.0 rồi mở lại `MSTrans.exe` trong đó. Cài đặt dùng chung; các mục đã bỏ sẽ quay về mặc định của bản cũ.
