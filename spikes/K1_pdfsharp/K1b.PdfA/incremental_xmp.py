# Throw-away K1b helper: append an incremental update to a PDFsharp output that
# (1) adds our own XMP metadata stream and (2) adds a new revision of the catalog pointing to it.
# Usage: python incremental_xmp.py <in.pdf> <xmp file> <out.pdf>
import re, sys

src, xmp_path, dst = sys.argv[1:4]
d = open(src, 'rb').read()
xmp = open(xmp_path, 'rb').read()

startxref = int(re.findall(rb'startxref\s+(\d+)', d)[-1])
trailer = re.findall(rb'trailer\s*(<<.*?>>)\s*(?:%[^\n]*)?\s*startxref', d, re.S)[-1]
size = int(re.search(rb'/Size (\d+)', trailer).group(1))
root = int(re.search(rb'/Root (\d+) 0 R', trailer).group(1))
info = re.search(rb'/Info (\d+) 0 R', trailer).group(1)
ids = re.search(rb'/ID\s*(\[.*?\])', trailer, re.S).group(1)

cat = re.search(rb'\n%d 0 obj\n(<<.*?>>)\nendobj' % root, d, re.S).group(1)
new_cat = re.sub(rb'/Metadata \d+ 0 R', b'/Metadata %d 0 R' % size, cat)

out = bytearray(d)
if not out.endswith(b'\n'):
    out += b'\n'
off_meta = len(out)
out += b'%d 0 obj\n<</Type/Metadata/Subtype/XML/Length %d>>\nstream\n' % (size, len(xmp)) + xmp + b'\nendstream\nendobj\n'
off_cat = len(out)
out += b'%d 0 obj\n' % root + new_cat + b'\nendobj\n'
off_xref = len(out)
out += b'xref\n0 1\n0000000000 65535 f\r\n%d 1\n%010d 00000 n\r\n%d 1\n%010d 00000 n\r\n' % (root, off_cat, size, off_meta)
out += b'trailer\n<</Size %d/Root %d 0 R/Info %s 0 R/ID%s/Prev %d>>\nstartxref\n%d\n%%%%EOF\n' % (size + 1, root, info, ids, startxref, off_xref)
open(dst, 'wb').write(out)
print('wrote', dst, len(out))
