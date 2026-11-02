# Bản iPhone/Android có gì Windows dùng được (02/11/2026)

Nguồn: mã nguồn mobile làm trong dự án claude.ai "MSTrans" (không có trên máy). Đọc chuỗi chữ trong gói đã build:

- iPhone: `D:\Download\Chomre Download\MSTrans-ipa (13)\MSTrans.ipa` (31/10). App SwiftUI, bàn phím `MSTransKeyboard.appex`, App Intents.
- Android: `D:\Download\Chomre Download\MSTrans (7).apk` (31/10). Kotlin, package `vn.mocsinh.mstrans`, bàn phím riêng, "Dịch bằng MSTrans" trong menu chọn chữ, nhận Chia sẻ.

Chỉ đọc chuỗi (prompt, nhãn giao diện), không chạy gói.

**Cập nhật 02/11/2026:** mục 1–5 đã làm trong 1.11.0 (`TranslationRules.cs`). Mục 6–9 chưa làm.

## Mobile có, Windows chưa có

| # | Tính năng mobile | Windows hiện tại | Đáng làm? |
|---|---|---|---|
| 1 | Gói "Thuật ngữ đông lạnh, hoa quả" (~80 mục: IQF, HOSO/HLSO, GACC, C/O, kiểm dịch, cửa khẩu, L/C, MOQ…) | Ô glossary trống, tự gõ | Có. Glossary đứng đầu input, nên còn làm phần cố định vượt 1.024 token, giúp OpenAI dùng lại cache (hiện cached=0 trên 184 lần) |
| 2 | Luật số tiền theo ngôn ngữ: 万/亿 ↔ nghìn/triệu/tỷ, 斤 = 0,5 kg, 元/块 = tệ, dấu phẩy thập phân kiểu Việt; tiếng Anh viết 1,000,000 | Chỉ "giữ nguyên số" và cảnh báo lệch số | Có, chỉ sửa prompt |
| 3 | Văn phong theo ngôn ngữ đích: Trung giản thể kiểu WeChat, phồn thể kiểu Đài Loan, Anh thương mại | Một câu "tone" chung | Có, chỉ sửa prompt |
| 4 | Tên người, địa danh Trung Quốc đọc Hán Việt (王 Vương, 深圳 Thâm Quyến) | Không có | Có, chỉ sửa prompt |
| 5 | Hiểu chữ viết tắt chat tiếng Việt (ko, k, dc, đc, j, bn, sp, đh) | Không có | Có, chỉ sửa prompt |
| 6 | "Về bạn" và "Xưng hô" nhập tay (tôi xưng em, gọi đối tác là anh) | Chỉ có nhớ tự động theo người (đang tắt) | Nên làm: một ô trong Cài đặt |
| 7 | Bàn phím: "Hoàn tác, lấy lại câu gốc" sau khi thay | Không có | Nên làm: nút Hoàn tác trong popup, dùng lại `DraftKeys` |
| 8 | "Tự động theo đối tác": một thao tác cho cả hai chiều | F1/F2 tách; F3 trên Zalo luôn hết giờ (6/6) | Nên làm: F3 trên Zalo không hỏi giao diện; chữ tiếng Việt thì dịch đi, chữ nước ngoài thì dịch đến |
| 9 | Chọn model: Chuẩn nhất (GPT-6.1 Sol, ~0,003 USD/tin) / Tiết kiệm (GPT-6 Luna) | Cố định `gpt-6-luna` | Chủ app quyết (chi phí) |
| 10 | Lịch sử dịch, đánh dấu câu hay dùng | Không lưu nội dung ra đĩa (luật bất biến 3) | Chỉ khi chủ app đổi luật; phải mã hoá và có nút xoá |
| 11 | Tab Hội thoại: dịch cuộc họp trực tiếp (Soniox, realtime), biên bản họp | Không có | Dự án riêng nếu cần dịch cuộc gọi trên máy tính |

Không áp dụng cho Windows: bộ gõ Telex, chạm lưng iPhone, chẩn đoán ký app.

## Windows đã có, mobile cũng có

Kiểm tra nghĩa (dịch ngược), chặn tin giả làm lệnh, ngữ cảnh vài tin gần nhất, glossary, tone.

## @mention

Không bản nào (mobile hay Windows ≤ 1.10.3) xử lý @mention riêng. 1.10.4 thêm luật vào prompt Windows. Bản mobile nên chép cùng câu: xem `AssistantClient.InstructionsFor`, đoạn "Every @mention…".
