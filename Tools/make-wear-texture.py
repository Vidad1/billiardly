"""Billiardly: the wear texture for the room's wood and walls (Assets/Textures/Wear.png).
A seamless 512×512 greyscale tile (2 m of surface): mostly a fine wood grain, with only a light touch of wear
(a few faint blotches, scratches and dents — the first version was ten times stronger and looked dirty).
It is multiplied with each material's own color, so it stays light (0.86…1.0).
Run: python3 Tools/make-wear-texture.py"""
import math, random, struct, zlib

N = 512
rnd = random.Random(11)
img = [[0.975] * N for _ in range(N)]
DETAIL = 0.5  # the whole texture at half strength (the full grain was too busy)
WEAR = 0.1 * DETAIL  # how much of the original wear (blotches, scratches, dents) is left


def lattice(freq, seed):
    r = random.Random(seed)
    return [[r.random() for _ in range(freq)] for _ in range(freq)]


def value_noise(x, y, grid, freq):
    """Tileable value noise: the lattice wraps around."""
    fx, fy = x * freq / N, y * freq / N
    x0, y0 = int(fx) % freq, int(fy) % freq
    x1, y1 = (x0 + 1) % freq, (y0 + 1) % freq
    tx, ty = fx - int(fx), fy - int(fy)
    tx, ty = tx * tx * (3 - 2 * tx), ty * ty * (3 - 2 * ty)
    a = grid[y0][x0] + (grid[y0][x1] - grid[y0][x0]) * tx
    b = grid[y1][x0] + (grid[y1][x1] - grid[y1][x0]) * tx
    return a + (b - a) * ty


# soft blotches (big, faint) and grain (fine)
octaves = [(4, 0.06 * WEAR), (9, 0.035 * WEAR), (24, 0.02 * WEAR), (64, 0.012 * DETAIL)]  # the finest octave is wood texture, kept
grids = [lattice(f, 100 + i) for i, (f, _) in enumerate(octaves)]
for y in range(N):
    row = img[y]
    for x in range(N):
        v = 0.0
        for (f, amp), g in zip(octaves, grids):
            v += (value_noise(x, y, g, f) - 0.5) * 2 * amp
        row[x] += v + (rnd.random() - 0.5) * 0.02


def put(x, y, d):
    x, y = int(x) % N, int(y) % N
    img[y][x] += d


# wood grain: long streaks along V (along the planks on the walls) — two layers, broad and fine
def grain_layer(gx, gy, seed, amp):
    rows = [[random.Random(seed + j * 1000 + i).random() for i in range(gx)] for j in range(gy)]
    for y in range(N):
        fy = y * gy / N
        y0 = int(fy) % gy
        y1 = (y0 + 1) % gy
        ty = fy - int(fy)
        r0, r1 = rows[y0], rows[y1]
        line = img[y]
        for x in range(N):
            fx = x * gx / N
            x0 = int(fx) % gx
            x1 = (x0 + 1) % gx
            tx = fx - int(fx)
            tx = tx * tx * (3 - 2 * tx)
            a_ = r0[x0] + (r0[x1] - r0[x0]) * tx
            b_ = r1[x0] + (r1[x1] - r1[x0]) * tx
            line[x] += (a_ + (b_ - a_) * ty - 0.5) * amp


grain_layer(70, 4, 7, 0.10 * DETAIL)
grain_layer(230, 6, 31, 0.06 * DETAIL)

# scratches: thin lines at random angles, darker in the middle, a few light ones
for i in range(11):
    x, y = rnd.uniform(0, N), rnd.uniform(0, N)
    a = rnd.uniform(0, math.pi)
    length = rnd.uniform(10, 70)
    depth = rnd.uniform(0.05, 0.14) * (-1 if i % 5 else 0.6) * DETAIL  # every 5th scratch is lighter (worn to bare wood)
    bend = rnd.uniform(-0.0006, 0.0006)
    steps = int(length * 2)
    for s in range(steps):
        t = s / steps
        fade = math.sin(t * math.pi)
        a2 = a + bend * s
        px, py = x + math.cos(a2) * s * 0.5, y + math.sin(a2) * s * 0.5
        put(px, py, depth * fade)
        put(px + 0.7, py, depth * fade * 0.35)

# dents and old stains: soft round spots
for i in range(3):
    cx, cy = rnd.uniform(0, N), rnd.uniform(0, N)
    r = rnd.uniform(4, 26)
    d = rnd.uniform(0.04, 0.1) * DETAIL
    for yy in range(int(-r * 1.5), int(r * 1.5)):
        for xx in range(int(-r * 1.5), int(r * 1.5)):
            k = math.exp(-(xx * xx + yy * yy) / (r * r))
            if k > 0.02:
                put(cx + xx, cy + yy, -d * k)

raw = bytearray()
for row in img:
    raw.append(0)
    for v in row:
        c = max(0, min(255, int(round(max(0.93, min(1.0, v)) * 255))))
        raw += bytes((c, c, c))


def chunk(tag, data):
    return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data) & 0xFFFFFFFF)


png = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", N, N, 8, 2, 0, 0, 0)) + chunk(b"IDAT", zlib.compress(bytes(raw), 9)) + chunk(b"IEND", b"")
open("Assets/Textures/Wear.png", "wb").write(png)
print("Assets/Textures/Wear.png", len(png), "bytes")
