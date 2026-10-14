import struct, zlib, pathlib, sys
SIG = bytes.fromhex('8b1202b96a612038727b930214d7a03213f5b9e6efae3318ee3b2dce24b36aae')
def extract(exe, out):
    data = pathlib.Path(exe).read_bytes()
    marker = data.index(SIG)
    pos = struct.unpack_from('<q', data, marker - 8)[0]
    def rd(fmt):
        nonlocal pos
        v = struct.unpack_from(fmt, data, pos); pos += struct.calcsize(fmt)
        return v[0] if len(v) == 1 else v
    def s():
        nonlocal pos
        n = shift = 0
        while True:
            b = rd('<B'); n |= (b & 127) << shift
            if b < 128: break
            shift += 7
        t = data[pos:pos + n].decode('utf-8'); pos += n
        return t
    major, minor, count = rd('<III')
    bid = s()
    if major >= 2: rd('<qqqqQ')
    out = pathlib.Path(out); out.mkdir(parents=True, exist_ok=True)
    print('bundle', major, minor, count, bid)
    for _ in range(count):
        start, size = rd('<qq')
        comp = rd('<q') if major >= 6 else 0
        kind = rd('<B'); name = s()
        blob = data[start:start + (comp or size)]
        if comp: blob = zlib.decompress(blob, -15)
        assert len(blob) == size, name
        p = out / name; p.parent.mkdir(parents=True, exist_ok=True); p.write_bytes(blob)
        if size > 300000 or name.startswith('MSTrans') or name.endswith('.json'):
            print(f'{size:>12} kind={kind} {name}')
extract(sys.argv[1], sys.argv[2])
