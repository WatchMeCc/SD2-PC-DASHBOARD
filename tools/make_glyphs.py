"""Pack Montserrat labels and purpose-drawn slanted numerals for the SD2 LCD."""
from hashlib import sha256
from pathlib import Path
import re
import sys
import urllib.request

ROOT = Path(__file__).resolve().parents[1]
URL = "https://raw.githubusercontent.com/lvgl/lvgl/v8.3.11/src/font/lv_font_montserrat_14.c"
EXPECTED = "cb0e6923dd76cceecdb655135f0d2f85e5a978571226149640bf30135bce8d28"
CHARS = [chr(i) for i in range(32, 127)] + ["℃"]
SMALL = set("CPU Temp.GFrqowUsagMEV-RA0123456789%/W℃")
LARGE = set("0123456789.- W℃")

# Angular display figures in a 17-pixel cap height. Points describe the upright
# strokes before the common rightward slant. Inner paths cut counters.
FIGURES = {
    "0": (15, "2,0 9.7,0 11.7,2 11.7,15 9.7,17 2,17 0,15 0,2",
          "3.4,2.8 8.3,2.8 9,3.5 9,13.5 8.3,14.2 3.4,14.2 2.7,13.5 2.7,3.5"),
    "1": (10, "-1,3 4.5,0 7,0 7,17 4.2,17 4.2,4 0.6,5.5"),
    "2": (13, "0,0 8.5,0 10.5,2 10.5,7 9,8.5 3.5,11 2.7,12 2.7,14 10,14 10,17 0,17 0,11.3 1.6,9 7.1,6.5 7.8,5.6 7.8,3 7,2.2 0,2.2"),
    "3": (12, "0,0 7.8,0 10,2.2 10,6.7 8.3,8.3 10,10 10,14.8 7.8,17 0,17 0,14.7 6.4,14.7 7.2,13.7 7.2,10.6 6.3,9.4 2.2,9.4 2.2,7 6.3,7 7.2,6.3 7.2,3.4 6.3,2.4 0,2.4"),
    "4": (14, "4.6,0 7.5,0 3.6,10 7.5,10 7.5,4 10.2,4 10.2,10 11.8,10 11.8,12 10.2,12 10.2,17 7.5,17 7.5,12 0,12 0,10.5"),
    "5": (13, "0,0 10,0 10,2.4 2.8,2.4 2.8,6 8,6 10,8 10,14 7,17 0,17 0,14.7 6,14.7 7.3,13.4 7.3,9.7 6.4,8.8 0,8.8"),
    "6": (13, "2,0 10,0 10,3 3.7,3 3,3.7 3,6 8.4,6 10.5,8 10.5,15 8.5,17 2,17 0,15 0,2",
          "3,9 6.9,9 7.6,9.7 7.6,13.3 6.9,14 3.7,14 3,13.3"),
    "7": (12, "0,0 11,0 11,2.6 5,17 1.6,17 7.5,3 0,3"),
    "8": (14, "2,0 9,0 11,2 11,6.6 9.4,8.1 11,9.7 11,15 9,17 2,17 0,15 0,9.7 1.6,8.1 0,6.6 0,2",
          "3.7,2.8 7.3,2.8 8,3.5 8,6.1 7.3,6.8 3.7,6.8 3,6.1 3,3.5",
          "3.7,9.5 7.3,9.5 8,10.2 8,13.5 7.3,14.2 3.7,14.2 3,13.5 3,10.2"),
    "9": (13, "2,0 8.5,0 10.5,2 10.5,15 8.5,17 0.4,17 0.4,14 6.8,14 7.5,13.3 7.5,11 2,11 0,9 0,2",
          "3.7,3 6.8,3 7.5,3.7 7.5,8 3.7,8 3,7.3 3,3.7"),
    ".": (6, "0,14 3,14 3,17 0,17"),
    "-": (12, "0,7 9,7 9,10 0,10"),
    "W": (21, "0,0 3,0 4.2,12 8.6,0 11.7,0 12.9,12 17.3,0 20.5,0 14,17 10.6,17 9.3,5.5 5.1,17 1.7,17"),
    "℃": (21, "1.5,1 6,1 7.5,2.5 7.5,6.5 6,8 1.5,8 0,6.5 0,2.5",
          "2.2,3.1 5.3,3.1 5.3,5.9 2.2,5.9",
          "11,1 19,1 19,3.7 12.3,3.7 11.5,4.5 11.5,13.5 12.3,14.3 19,14.3 19,17 11,17 8.6,14.6 8.6,3.4"),
}


def figure(ch):
    if ch == " ":
        return 0, 0, 0, 0, 4, []
    advance, *paths = FIGURES[ch]
    edges = []
    for path in paths:
        points = [tuple(map(float, pair.split(","))) for pair in path.split()]
        edges.extend(zip(points, points[1:] + points[:1]))
    width = advance + 1
    alpha = [0] * (width * 17)
    # Scan the polygons at 6x resolution, then quantize to four bits per pixel.
    for v in range(17 * 6):
        y = (v + .5) / 6
        slant = 0 if ch == "W" else (17 - y) * .155
        cuts = sorted(a + (y-b)*(c-a)/(d-b) + slant for (a,b),(c,d) in edges if (b>y) != (d>y))
        for x0, x1 in zip(cuts[::2], cuts[1::2]):
            for u in range(max(0, round(x0*6)), min(width*6, round(x1*6))):
                alpha[(v//6)*width + u//6] += 1
    return width, 17, 1 if ch in "1℃" else 0, 1, advance, [round((a/36)**1.5*15) for a in alpha]


def montserrat(source):
    if sha256(source).hexdigest() != EXPECTED:
        raise ValueError("Expected the original LVGL v8.3.11 Montserrat 14 file")
    text = source.decode()
    def values(name):
        body = text.split(name+"[] = {", 1)[1].split("};", 1)[0]
        body = re.sub(r"/\*.*?\*/", "", body, flags=re.S)
        return [int(v, 0) for v in re.findall(r"0x[0-9a-f]+|-?\d+", body)]
    bitmap = values("glyph_bitmap")
    table = [list(map(int, re.findall(r"= (-?\d+)", line)[:6]))
             for line in text.splitlines() if ".adv_w" in line]
    left, right, kern = map(values, ("kern_left_class_mapping", "kern_right_class_mapping", "kern_class_values"))
    def glyph(i):
        start, adv, w, h, x, y = table[i]
        alpha = [(bitmap[start+j//2] >> (0 if j%2 else 4)) & 15 for j in range(w*h)]
        return w, h, x, 13-h-y, (adv+8)//16, alpha
    def pair(a, b):
        i, j = ord(a)-31, ord(b)-31
        l, r = left[i], right[j]
        k = kern[(l-1)*49+r-1] if l and r else 0
        return (table[i][1]+k+8)//16 - (table[i][1]+8)//16
    def small(ch):
        if ch != "℃":
            return glyph(ord(ch)-31)
        # Small fallback when a value is too long for the main figures.
        alpha = [0] * (16*10)
        for index, dx in [(96, 0), (ord("C")-31, 6)]:
            w, h, x, y, _, mask = glyph(index)
            for j, a in enumerate(mask):
                px, py = dx+x+j%w, y-3+j//w
                if 0 <= px < 16 and 0 <= py < 10:
                    alpha[py*16+px] = a
        return 16, 10, 0, 3, 16, alpha
    return small, pair


def array(name, kind, entries, columns):
    lines = [", ".join(entries[i:i+columns]) for i in range(0, len(entries), columns)]
    return f"static const {kind} {name}[] PROGMEM = {{\n    " + ",\n    ".join(lines) + "\n};\n"


def generate(source):
    small, pair = montserrat(source)
    masks, glyphs, pairs = [], [], []
    spacing = {"4.": -1, "4℃": -2, "5℃": -1, "6℃": -1, "8℃": -1,
               "24": -1, "41": -1, "47": -1, "7.": -2, ".1": -2, ".4": -1}
    for big, subset in [(False, SMALL), (True, LARGE)]:
        for ch in CHARS:
            if ch not in subset:
                glyphs.append("{0,0,0,0,0,0,0,0}")
                continue
            w, h, x, y, advance, alpha = figure(ch) if big else small(ch)
            first = len(pairs)
            for i, other in enumerate(CHARS):
                if other not in subset or (not big and "℃" in (ch, other)):
                    continue
                delta = spacing.get(ch+other, 0) if big else pair(ch, other)
                if delta:
                    pairs.append("{%d,%d}" % (i+32, delta))
            glyphs.append("{%d,%d,%d,%d,%d,%d,%d,%d}" %
                          (len(masks), first, w, h, x, y, advance, len(pairs)-first))
            alpha.append(0)
            masks.extend("0x%02x" % ((a<<4)|b) for a,b in zip(alpha[::2], alpha[1::2]))
    assert len(masks) < 65536 and len(pairs) < 65536
    return """// Generated by tools/make_glyphs.py. See licenses/Montserrat.txt and licenses/LVGL.txt.
// Dashboard LCD: Montserrat Medium 14 subset and hand-drawn slanted display figures.
#pragma once
struct Glyph { uint16_t offset,kern; uint8_t w,h; int8_t x,y; uint8_t advance,count; };
struct Adjustment { uint8_t next; int8_t pixels; };
""" + array("glyphs", "Glyph", glyphs, 3) + array("pairs", "Adjustment", pairs, 7) + array("masks", "uint8_t", masks, 16)


if __name__ == "__main__":
    source = Path(sys.argv[1]).read_bytes() if len(sys.argv) > 1 else urllib.request.urlopen(URL, timeout=30).read()
    (ROOT / "firmware/Sd2Display/Glyphs.h").write_text(generate(source), encoding="utf-8", newline="\n")
