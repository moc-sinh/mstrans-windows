import sys, pathlib, struct, zipfile, io
dll = pathlib.Path(sys.argv[1]).read_bytes()
out = pathlib.Path(sys.argv[2]); out.parent.mkdir(parents=True, exist_ok=True)
# managed resources are stored as [uint32 length][bytes]; find a zip whose EOCD lies within its length
pos = 0; found = None
while True:
    i = dll.find(b'PK\x03\x04', pos)
    if i < 0: break
    n = struct.unpack_from('<I', dll, i - 4)[0] if i >= 4 else 0
    if 1_000_000 < n < 60_000_000 and i + n <= len(dll):
        blob = dll[i:i + n]
        try:
            z = zipfile.ZipFile(io.BytesIO(blob))
            if z.testzip() is None:
                found = blob; print('zip at', i, 'len', n, 'entries', len(z.namelist())); break
        except Exception as e:
            pass
    pos = i + 4
if found is None: sys.exit('no embedded zip found')
out.write_bytes(found)
z = zipfile.ZipFile(io.BytesIO(found))
for info in z.infolist(): print(f'{info.file_size:>10} {info.filename}')
