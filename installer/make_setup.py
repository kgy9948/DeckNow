# 설치 파일 만들기: 껍데기 exe + zip(setup.ini, app/…, extra/…) + 길이(8, little-endian) + b"RNSETUP1"
#   python make_setup.py <stub.exe> <out.exe> <setup.ini> app=<폴더> [extra=<폴더>]
import os, struct, sys, zipfile, io

stub, out, ini = sys.argv[1], sys.argv[2], sys.argv[3]
parts = [a.split('=', 1) for a in sys.argv[4:]]

buf = io.BytesIO()
with zipfile.ZipFile(buf, 'w', zipfile.ZIP_DEFLATED, compresslevel=9) as z:
    z.write(ini, 'setup.ini')
    for prefix, src in parts:
        for root, _, files in os.walk(src):
            for n in sorted(files):
                p = os.path.join(root, n)
                rel = os.path.relpath(p, src).replace(os.sep, '/')
                # 이미 압축된 큰 exe/apk 는 그대로 저장 (설치가 빨라짐)
                comp = zipfile.ZIP_STORED if n.lower().endswith(('.apk',)) else zipfile.ZIP_DEFLATED
                z.write(p, prefix + '/' + rel, compress_type=comp)
data = buf.getvalue()
with open(out, 'wb') as o:
    with open(stub, 'rb') as s:
        o.write(s.read())
    o.write(data)
    o.write(struct.pack('<q', len(data)))
    o.write(b'RNSETUP1')
print('%s  %.1f MB (zip %.1f MB)' % (out, os.path.getsize(out) / 1048576, len(data) / 1048576))
