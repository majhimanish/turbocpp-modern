"""Draws the app icon (the Modern QBasic logo with TC++ letters) at every size and writes Mtc.Ide/icon.ico. Needs only Python."""
import pathlib, struct, zlib
root = pathlib.Path(__file__).resolve().parent.parent
GLYPHS = {'T': '##### ..#.. ..#.. ..#.. ..#.. ..#.. ..#..', 'C': '.###. #...# #.... #.... #.... #...# .###.', '+': '... ... .#. ### .#. ... ...'}
WORD = [('T', 0), ('C', 6), ('+', 12), ('+', 16)]  # letter and its left edge
SMALLC = '.####. ###### ##..## ##.... ##.... ##.... ##..## ###### .####.'
SMALLPLUS = '.#. ### .#.'
YELLOW, RED = (255, 255, 85), (170, 0, 0)
BLUE, GREY, CYAN, WHITE, BLACK = (0, 0, 170), (170, 170, 170), (0, 170, 170), (255, 255, 255), (0, 0, 0)
def hit(art, x, y):
    rows = art.split(); return 0 <= y < len(rows) and 0 <= x < len(rows[0]) and rows[int(y)][int(x)] == '#'
def corner(x, y, n, r):
    cx = min(max(x, r), n - r); cy = min(max(y, r), n - r); return (x - cx) ** 2 + (y - cy) ** 2 <= r * r
def full(x, y, ox, oy):
    if not corner(x, y, 24, 5): return None
    if y < 5: return RED if 2 <= y < 3 and 4 <= x < 7 else GREY
    if y >= 19: return CYAN
    return next((YELLOW if c == '+' else WHITE for c, at in WORD if hit(GLYPHS[c], x - ox - at, y - oy)), BLUE)
def small(x, y):  # 16-unit grid: a bold C and two pluses, because TC++ does not fit
    if not corner(x, y, 16, 3): return None
    return GREY if y < 3 else CYAN if y >= 14 else WHITE if hit(SMALLC, x - 1, y - 4) else YELLOW if hit(SMALLPLUS, x - 8, y - 7) or hit(SMALLPLUS, x - 12, y - 7) else BLUE
def encode(w, h, rows):
    ch = lambda t, d: struct.pack('>I', len(d)) + t + d + struct.pack('>I', zlib.crc32(t + d))
    return b'\x89PNG\r\n\x1a\n' + ch(b'IHDR', struct.pack('>IIBBBBB', w, h, 8, 6, 0, 0, 0)) + ch(b'IDAT', zlib.compress(bytes(rows), 9)) + ch(b'IEND', b'')
def png(n):
    s = 8 if n < 128 else 4; rows = bytearray()
    f = (lambda x, y: small(x * 16 / n, y * 16 / n)) if n < 24 else (lambda x, y: full(x * 24 / n, y * 24 / n, *((3, 8) if n == 24 else (2.5, 8.5))))
    for py in range(n):
        rows.append(0)
        for px in range(n):
            c = [p for j in range(s) for i in range(s) if (p := f(px + (i + .5) / s, py + (j + .5) / s)) is not None]
            rows += bytes([round(sum(p[k] for p in c) / len(c)) for k in range(3)] + [round(255 * len(c) / s / s)]) if c else bytes(4)
    return encode(n, n, rows)
sizes = (16, 20, 24, 32, 48, 64, 128, 256); data = [png(n) for n in sizes]; off = 6 + 16 * len(sizes); head = struct.pack('<HHH', 0, 1, len(sizes))
for n, d in zip(sizes, data): head += struct.pack('<BBBBHHII', n % 256, n % 256, 0, 0, 1, 32, len(d), off); off += len(d)
(root / 'Mtc.Ide/icon.ico').write_bytes(head + b''.join(data))
import base64; img = lambda n, z: f'<img src="data:image/png;base64,{base64.b64encode(data[sizes.index(n)]).decode()}" width="{n*z}" style="image-rendering:pixelated;margin:8px">'
(root / 'design/preview.html').write_text('<body style="background:linear-gradient(90deg,#fff 50%,#222 50%)">' + ''.join(f'<div style="display:flex"><div style="width:50%">{h}</div><div>{h}</div></div>' for h in (img(128, 1) + img(64, 1), ''.join(img(n, 1) for n in sizes[:5]), img(16, 6) + img(24, 4))), 'utf-8')

def side(w=328, h=628):  # tall picture for the setup wizard, drawn like the Turbo C++ screen
    rows = bytearray(); u = w / 41
    for y in range(h):
        rows.append(0)
        for x in range(w):
            gx, gy = x / u, y / u; c = BLUE
            if gy < 4: c = RED if 1.5 <= gy < 2.5 and 3 <= gx < 8 else GREY
            elif gy >= h / u - 3: c = CYAN
            elif (l := next((l for l, at in WORD if hit(GLYPHS[l], (gx - 1.5 - at * 2) // 2, (gy - 26) // 2)), None)): c = YELLOW if l == '+' else WHITE
            elif 27.5 <= gx < 37.5 and 43 <= gy < 45: c = (255, 255, 85)
            rows += bytes(c) + b'\xff'
    return encode(w, h, rows)
(root / 'setup/wizard-side.png').write_bytes(side()); (root / 'setup/wizard-small.png').write_bytes(data[sizes.index(128)])

def path(c, ox, oy): return ''.join(f'M{ox + x:g} {oy + y:g}h1v1h-1z' for y, r in enumerate(GLYPHS[c].split()) for x, p in enumerate(r) if p == '#')
(root / 'design/logo.svg').write_text('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 24" shape-rendering="crispEdges"><rect width="24" height="24" rx="5" fill="#0000AA"/><path fill="#AAAAAA" d="M0 5a5 5 0 0 1 5-5h14a5 5 0 0 1 5 5z"/><path fill="#00AAAA" d="M0 19h24a5 5 0 0 1-5 5H5a5 5 0 0 1-5-5z"/><path fill="#AA0000" d="M4 2h3v1h-3z"/>' + ''.join(f'<path fill="{"#FFFF55" if c == "+" else "#FFFFFF"}" d="{path(c, 2.5 + at, 8.5)}"/>' for c, at in WORD) + '</svg>', 'utf-8')
