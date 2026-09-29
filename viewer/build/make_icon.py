"""調査結果ビューアー用のアイコン（app.ico）を外部ライブラリなしで作る。

意匠：濃紺の角丸タイル＋白い仕様書のページ（本文の罫線）＋右下に虫めがね。
各サイズを 3 倍で描いてから縮小し、32bpp の BMP エントリとして ICO に詰める。
"""

import struct
import sys
import zlib

ACCENT = (0x1F, 0x4E, 0x79)       # 見出しの濃紺（HTML/Word と同じ）
ACCENT2 = (0x2B, 0x6C, 0xB0)      # 明るい青
PAPER = (0xFF, 0xFF, 0xFF)
LINE = (0xB7, 0xC6, 0xD9)
MARK = (0xE0, 0xB9, 0x5C)         # 「推測」を示す帯（注意色）

SS = 3                            # スーパーサンプリング倍率


def rounded_rect(x, y, w, h, r):
    def inside(px, py):
        if px < x or py < y or px > x + w or py > y + h:
            return False
        cx = min(max(px, x + r), x + w - r)
        cy = min(max(py, y + r), y + h - r)
        return (px - cx) ** 2 + (py - cy) ** 2 <= r * r
    return inside


def rect(x, y, w, h):
    return lambda px, py: x <= px <= x + w and y <= py <= y + h


def ring(cx, cy, outer, inner):
    def inside(px, py):
        d2 = (px - cx) ** 2 + (py - cy) ** 2
        return inner * inner <= d2 <= outer * outer
    return inside


def disc(cx, cy, r):
    return lambda px, py: (px - cx) ** 2 + (py - cy) ** 2 <= r * r


def segment(x0, y0, x1, y1, width):
    """太さのある線分。"""
    dx, dy = x1 - x0, y1 - y0
    length2 = dx * dx + dy * dy

    def inside(px, py):
        if length2 == 0:
            return (px - x0) ** 2 + (py - y0) ** 2 <= width * width
        t = ((px - x0) * dx + (py - y0) * dy) / length2
        t = min(max(t, 0.0), 1.0)
        nx, ny = x0 + t * dx, y0 + t * dy
        return (px - nx) ** 2 + (py - ny) ** 2 <= width * width
    return inside


def shapes(size):
    """1 辺 size の座標系で、描く順に (判定関数, 色) を返す。"""
    u = size / 32.0          # 32 基準でレイアウトする
    out = []

    # 背景のタイル
    out.append((rounded_rect(1 * u, 1 * u, 30 * u, 30 * u, 6 * u), ACCENT))

    # 仕様書のページ
    page_x, page_y, page_w, page_h = 7 * u, 5.5 * u, 15 * u, 21 * u
    out.append((rounded_rect(page_x, page_y, page_w, page_h, 1.2 * u), PAPER))

    # 見出し帯と本文の罫線
    out.append((rect(page_x + 2 * u, page_y + 2.6 * u, 8.4 * u, 1.6 * u), ACCENT2))
    for i in range(4):
        top = page_y + 7.0 * u + i * 3.0 * u
        out.append((rect(page_x + 2 * u, top, 11 * u, 1.0 * u), LINE))

    # 確度バッジ（「推測」を落とさないという趣旨の目印）
    out.append((rect(page_x + 2 * u, page_y + 17.4 * u, 3.4 * u, 1.4 * u), MARK))

    # 虫めがね
    cx, cy, r = 22.0 * u, 21.5 * u, 5.6 * u
    out.append((disc(cx, cy, r + 1.1 * u), ACCENT))
    out.append((ring(cx, cy, r, r - 1.9 * u), PAPER))
    out.append((disc(cx, cy, r - 1.9 * u), ACCENT2))
    out.append((segment(cx + 3.7 * u, cy + 3.7 * u, cx + 7.4 * u, cy + 7.4 * u, 1.5 * u), ACCENT))
    out.append((segment(cx + 3.9 * u, cy + 3.9 * u, cx + 7.2 * u, cy + 7.2 * u, 1.0 * u), PAPER))
    return out


def render(size):
    """RGBA のピクセル列（上から下）を返す。"""
    layers = shapes(size)
    big = size * SS
    acc = [[0, 0, 0, 0] for _ in range(size * size)]

    for by in range(big):
        py = (by + 0.5) / SS
        row = by // SS
        for bx in range(big):
            px = (bx + 0.5) / SS
            color = None
            for hit, c in layers:
                if hit(px, py):
                    color = c
            if color is None:
                continue
            a = acc[row * size + bx // SS]
            a[0] += color[0]
            a[1] += color[1]
            a[2] += color[2]
            a[3] += 255

    n = SS * SS
    pixels = bytearray(size * size * 4)
    for i, (r, g, b, a) in enumerate(acc):
        cover = a / (255 * n)
        if cover <= 0:
            continue
        # 色は塗られたサンプルだけの平均、alpha は被覆率
        filled = a / 255
        pixels[i * 4 + 0] = int(round(r / filled))
        pixels[i * 4 + 1] = int(round(g / filled))
        pixels[i * 4 + 2] = int(round(b / filled))
        pixels[i * 4 + 3] = int(round(cover * 255))
    return bytes(pixels)


def bmp_entry(size, rgba):
    """ICO 用の BITMAPINFOHEADER + XOR(BGRA, 下から上) + AND マスク。"""
    header = struct.pack('<IiiHHIIiiII', 40, size, size * 2, 1, 32, 0,
                         size * size * 4, 0, 0, 0, 0)
    xor = bytearray()
    for y in range(size - 1, -1, -1):
        base = y * size * 4
        for x in range(size):
            i = base + x * 4
            xor += bytes((rgba[i + 2], rgba[i + 1], rgba[i + 0], rgba[i + 3]))
    mask_row = ((size + 31) // 32) * 4
    and_mask = bytes(mask_row * size)
    return header + bytes(xor) + and_mask


def png_entry(size, rgba):
    """256x256 は PNG 形式で入れる（BMP だと 256 を読めない実装がある）。"""
    raw = bytearray()
    for y in range(size):
        raw.append(0)                       # フィルターなし
        raw += rgba[y * size * 4:(y + 1) * size * 4]

    def chunk(kind, payload):
        body = kind + payload
        return struct.pack('>I', len(payload)) + body + struct.pack('>I', zlib.crc32(body))

    signature = bytes((137, 80, 78, 71, 13, 10, 26, 10))
    return (signature
            + chunk(b'IHDR', struct.pack('>IIBBBBB', size, size, 8, 6, 0, 0, 0))
            + chunk(b'IDAT', zlib.compress(bytes(raw), 9))
            + chunk(b'IEND', b''))


def main(path):
    sizes = [16, 20, 24, 32, 48, 64, 128, 256]
    images = []
    for s in sizes:
        rgba = render(s)
        images.append((s, png_entry(s, rgba) if s == 256 else bmp_entry(s, rgba)))

    out = bytearray(struct.pack('<HHH', 0, 1, len(images)))
    offset = 6 + 16 * len(images)
    for s, data in images:
        out += struct.pack('<BBBBHHII', 0 if s == 256 else s, 0 if s == 256 else s,
                           0, 0, 1, 32, len(data), offset)
        offset += len(data)
    for _, data in images:
        out += data

    with open(path, 'wb') as f:
        f.write(bytes(out))
    print(f'{path}: {len(out):,} bytes / {len(images)} sizes')


if __name__ == '__main__':
    main(sys.argv[1])
