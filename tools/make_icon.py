#!/usr/bin/env python3
"""Генерирует src/WardogsClicker/icon.ico без сторонних библиотек.

Картинка: тёмный скруглённый квадрат с зелёным «прицелом» (кольцо + точка).
Размеры 16/32/48 кладутся как классические BMP (DIB) — их понимает любой
загрузчик иконок, 256 — как PNG (так принято для больших иконок).

Запуск из корня репозитория:  python3 tools/make_icon.py
"""
import math
import os
import struct
import zlib

BG = (28, 30, 34)
GREEN = (80, 220, 110)
SIZES = (16, 32, 48, 256)
SUPERSAMPLE = 4


def rounded_rect_inside(x, y, size, radius):
    """Точка (x, y) внутри скруглённого квадрата [0, size]."""
    if x < 0 or y < 0 or x > size or y > size:
        return False
    cx = min(max(x, radius), size - radius)
    cy = min(max(y, radius), size - radius)
    return (x - cx) ** 2 + (y - cy) ** 2 <= radius ** 2


def render(size):
    """RGBA-пиксели (список строк сверху вниз), со сглаживанием суперсэмплингом."""
    radius = size * 0.22
    c = size / 2.0
    ring_r = size * 0.29
    ring_w = max(size * 0.075, 1.15)
    dot_r = max(size * 0.095, 1.3)
    n = SUPERSAMPLE
    rows = []
    for py in range(size):
        row = []
        for px in range(size):
            bg_hits = 0
            green_hits = 0
            for sy in range(n):
                for sx in range(n):
                    x = px + (sx + 0.5) / n
                    y = py + (sy + 0.5) / n
                    if not rounded_rect_inside(x, y, size, radius):
                        continue
                    bg_hits += 1
                    d = math.hypot(x - c, y - c)
                    if abs(d - ring_r) <= ring_w / 2 or d <= dot_r:
                        green_hits += 1
            total = n * n
            alpha = bg_hits / total
            if bg_hits == 0:
                row.append((0, 0, 0, 0))
                continue
            g = green_hits / bg_hits
            r = round(BG[0] + (GREEN[0] - BG[0]) * g)
            gg = round(BG[1] + (GREEN[1] - BG[1]) * g)
            b = round(BG[2] + (GREEN[2] - BG[2]) * g)
            row.append((r, gg, b, round(alpha * 255)))
        rows.append(row)
    return rows


def png_bytes(rows):
    size = len(rows)

    def chunk(kind, data):
        body = kind + data
        return struct.pack(">I", len(data)) + body + struct.pack(">I", zlib.crc32(body) & 0xFFFFFFFF)

    raw = bytearray()
    for row in rows:
        raw.append(0)  # filter: none
        for r, g, b, a in row:
            raw += bytes((r, g, b, a))
    ihdr = struct.pack(">IIBBBBB", size, size, 8, 6, 0, 0, 0)
    return (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", ihdr)
            + chunk(b"IDAT", zlib.compress(bytes(raw), 9)) + chunk(b"IEND", b""))


def dib_bytes(rows):
    size = len(rows)
    header = struct.pack("<IiiHHIIiiII", 40, size, size * 2, 1, 32, 0, 0, 0, 0, 0, 0)
    pixels = bytearray()
    for row in reversed(rows):  # DIB хранится снизу вверх
        for r, g, b, a in row:
            pixels += bytes((b, g, r, a))
    mask_stride = ((size + 31) // 32) * 4
    mask = bytearray()
    for row in reversed(rows):
        bits = bytearray(mask_stride)
        for x, (_, _, _, a) in enumerate(row):
            if a == 0:
                bits[x // 8] |= 0x80 >> (x % 8)
        mask += bits
    return header + bytes(pixels) + bytes(mask)


def main():
    images = []
    for size in SIZES:
        rows = render(size)
        images.append((size, png_bytes(rows) if size >= 256 else dib_bytes(rows)))

    out = bytearray(struct.pack("<HHH", 0, 1, len(images)))
    offset = 6 + 16 * len(images)
    for size, data in images:
        dim = 0 if size >= 256 else size
        out += struct.pack("<BBBBHHII", dim, dim, 0, 0, 1, 32, len(data), offset)
        offset += len(data)
    for _, data in images:
        out += data

    root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
    path = os.path.join(root, "src", "WardogsClicker", "icon.ico")
    with open(path, "wb") as f:
        f.write(out)
    print("written", path, len(out), "bytes")


if __name__ == "__main__":
    main()
