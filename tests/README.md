# Kiểm thử kèm MSTrans 1.9.5

- `ctx/`: 59 bài kiểm thử logic (net8.0, chạy trên Windows/Linux, không gọi API thật — HTTP giả).
  Chạy: `cd ctx && dotnet run` → phải in `ALL PASS`.
  - `Program.cs`: 20 bài của 1.9.4 (JSON gửi AI, bộ nhớ dịch, Gateway, nâng cấu hình).
  - `Tests195.cs`: 39 bài của 1.9.5 (đọc JSON dở dang, streaming SSE, bộ nhớ đệm, 60 tin).
  - `Stubs.cs` thay `SecretProtector`/`ShortcutBinding` (phụ thuộc Windows).
- `align_test.py`: thuật toán ghép các lần đọc hội thoại. Chạy: `python align_test.py`.

`mstrans-1.9.4.patch` = 1.9.3 → 1.9.4, `mstrans-1.9.5.patch` = 1.9.4 → 1.9.5 (trên mã dịch ngược; dùng làm tham chiếu khi port vào source thật).
