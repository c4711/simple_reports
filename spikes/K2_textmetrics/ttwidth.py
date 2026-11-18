# Throw-away K2 helper: minimal TrueType advance-width reader (head, hhea, hmtx, cmap format 4, OS/2).
import struct

class TT:
    def __init__(self, path):
        d = self.d = open(path, 'rb').read()
        n = struct.unpack('>H', d[4:6])[0]
        self.t = {}
        for i in range(n):
            tag, _, off, ln = struct.unpack('>4sIII', d[12 + 16 * i:28 + 16 * i])
            self.t[tag.decode()] = (off, ln)
        h = self.t['head'][0]
        self.upem = struct.unpack('>H', d[h + 18:h + 20])[0]
        hh = self.t['hhea'][0]
        self.ascender, self.descender, self.linegap = struct.unpack('>hhh', d[hh + 4:hh + 10])
        self.nhm = struct.unpack('>H', d[hh + 34:hh + 36])[0]
        o = self.t['OS/2'][0]
        self.typoAsc, self.typoDesc, self.typoGap, self.winAsc, self.winDesc = struct.unpack('>hhhHH', d[o + 68:o + 78])
        m = self.t['hmtx'][0]
        self.adv = [struct.unpack('>H', d[m + 4 * i:m + 4 * i + 2])[0] for i in range(self.nhm)]
        self.cmap = self._cmap4()

    def _cmap4(self):
        d = self.d; c = self.t['cmap'][0]
        n = struct.unpack('>H', d[c + 2:c + 4])[0]
        for i in range(n):
            pid, eid, off = struct.unpack('>HHI', d[c + 4 + 8 * i:c + 12 + 8 * i])
            if pid == 3 and eid == 1:
                s = c + off
                assert struct.unpack('>H', d[s:s + 2])[0] == 4
                segx2 = struct.unpack('>H', d[s + 6:s + 8])[0]; seg = segx2 // 2
                ends = struct.unpack('>%dH' % seg, d[s + 14:s + 14 + segx2])
                starts = struct.unpack('>%dH' % seg, d[s + 16 + segx2:s + 16 + 2 * segx2])
                deltas = struct.unpack('>%dh' % seg, d[s + 16 + 2 * segx2:s + 16 + 3 * segx2])
                ro_pos = s + 16 + 3 * segx2
                ros = struct.unpack('>%dH' % seg, d[ro_pos:ro_pos + segx2])
                m = {}
                for k in range(seg):
                    for ch in range(starts[k], ends[k] + 1):
                        if ch == 0xFFFF: continue
                        if ros[k] == 0: g = (ch + deltas[k]) & 0xFFFF
                        else:
                            p = ro_pos + 2 * k + ros[k] + 2 * (ch - starts[k])
                            g = struct.unpack('>H', d[p:p + 2])[0]
                            if g: g = (g + deltas[k]) & 0xFFFF
                        m[ch] = g
                return m
        raise ValueError('no cmap 3/1')

    def advance(self, ch):
        g = self.cmap.get(ord(ch), 0)
        return self.adv[min(g, self.nhm - 1)]

    def width(self, text, size):
        return sum(self.advance(c) for c in text) * size / self.upem
