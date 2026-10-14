# Port 1:1 của Align/Apply trong ConversationContextTracker.cs để kiểm tra logic gộp
def align(buf, vis):
    c, c2 = len(buf), len(vis)
    if c == 0 or c2 == 0: return (0, 0)
    best, off = 0, 0
    for d in range(c - 1, -(c2 - 1) - 1, -1):
        lo, hi = max(0, -d), min(c2, c - d)
        ov = hi - lo
        if ov <= 0: continue
        m = chars = mis = 0; tol = ov // 5; ok = True
        for i in range(lo, hi):
            if buf[i + d] == vis[i]:
                m += 1; chars += min(40, len(vis[i])); continue
            mis += 1
            if mis > tol: ok = False; break
        if ok and (m >= 3 or (m >= 1 and chars >= 24)) and chars > best:
            best, off = chars, d
    return best, off

def apply(buf, vis, d):
    pre = []
    c = len(buf)
    for i, v in enumerate(vis):
        k = i + d
        if k < 0: pre.append(v)
        elif k < c: buf[k] = v
        else: buf.append(v)
    buf[:0] = pre

msgs = [f"tin nhắn số {i} về đơn hàng" for i in range(40)]
buf = msgs[10:20]
# 1) tin mới đến: khung nhìn trượt xuống 2
s, d = align(buf, msgs[12:22]); assert s > 0 and d == 2; apply(buf, msgs[12:22], d); assert buf == msgs[10:22]
# 2) cuộn lên
s, d = align(buf, msgs[5:15]); assert s > 0 and d == -5; apply(buf, msgs[5:15], d); assert buf == msgs[5:22], buf
# 3) đổi sang hội thoại khác: không được ghép
other = ["ok", "vâng", "ok", "anh gửi chưa", "rồi em"]
assert align(buf, other)[0] == 0
# 4) tin ngắn lặp lại thật ('ok','ok') trong cùng hội thoại vẫn ghép được
b2 = ["chào anh, hàng về chưa ạ", "ok", "ok", "mai em qua lấy nhé"]
v2 = ["ok", "ok", "mai em qua lấy nhé", "ok"]
s, d = align(b2, v2); assert s > 0 and d == 1; apply(b2, v2, d); assert b2 == ["chào anh, hàng về chưa ạ", "ok", "ok", "mai em qua lấy nhé", "ok"]
# 5) hai hội thoại có đuôi trùng 'ok','vâng' ngắn -> không ghép nhầm
assert align(["a"*30, "ok", "vâng"], ["ok", "vâng", "b"*30])[0] == 0
print("align tests OK")
