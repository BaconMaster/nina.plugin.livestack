"""Makes practice frames for a one-shot color camera (RGGB): four through a dual-band filter, four without a filter."""
import sys, numpy as np
W, H, N = 1000, 800, 90
def card(k, v, c=''):
    v = ("'%-8s'" % v).ljust(20) if isinstance(v, str) else str(v if not isinstance(v, bool) else 'T').rjust(20)
    return ('%-8s= %s / %s' % (k, v, c)).ljust(80)[:80]
def write(path, img, filt, i):
    cards = [card('SIMPLE', True), card('BITPIX', 16), card('NAXIS', 2), card('NAXIS1', W), card('NAXIS2', H),
             card('BZERO', 32768), card('BSCALE', 1), card('IMAGETYP', 'LIGHT'), card('EXPOSURE', 60.0), card('EXPTIME', 60.0),
             card('OBJECT', 'Practice'), card('FILTER', filt), card('GAIN', 100), card('OFFSET', 50), card('XBINNING', 1), card('YBINNING', 1),
             card('BAYERPAT', 'RGGB'), card('XBAYROFF', 0), card('YBAYROFF', 0), card('DATE-OBS', '2026-12-20T03:%02d:00.000' % i), 'END'.ljust(80)]
    h = ''.join(cards).encode(); h += b' ' * (-len(h) % 2880)
    d = (np.clip(np.rint(img), 0, 65535).astype(np.int32) - 32768).astype('>i2').tobytes()
    open(path, 'wb').write(h + d + b'\0' * (-len(d) % 2880))
r = np.random.default_rng(7)
stars = []
while len(stars) < N:
    x, y = r.uniform(40, W - 40), r.uniform(40, H - 40)
    if all((x - a) ** 2 + (y - b) ** 2 > 45 ** 2 for a, b, _, _ in stars): stars.append((x, y, r.uniform(6000, 38000), r.uniform(.7, 1.3)))
yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
for i in range(8):
    dual = i % 2 == 0
    dx, dy = [(0, 0), (0, 0), (3.2, -2.1), (3.2, -2.1), (-2.4, 4.3), (-2.4, 4.3), (5.1, 1.7), (5.1, 1.7)][i]
    sky = (500, 420, 420) if dual else (2600, 3000, 2800)
    rgb = [np.full((H, W), s, np.float32) for s in sky]
    neb = np.exp(-(((xx - 520 - dx) / 190) ** 2 + ((yy - 390 - dy) / 130) ** 2))
    shell = np.exp(-((np.hypot((xx - 520 - dx) / 1.35, yy - 390 - dy) - 170) / 28) ** 2)
    for c, (a, b) in enumerate(((2600, 300), (250, 1500), (200, 1300)) if dual else ((500, 60), (60, 300), (50, 260))): rgb[c] += a * neb + b * shell
    for x, y, f, col in stars:
        x0, y0 = int(x), int(y); s = np.s_[y0 - 18:y0 + 19, x0 - 18:x0 + 19]
        g = f * np.exp(-((xx[s] - x - dx) ** 2 + (yy[s] - y - dy) ** 2) / (2 * 2.2 ** 2)) * (.55 if dual else 1)
        for c, k in enumerate((col, 1, 2 - col)): rgb[c][s] += g * k
    m = rgb[1].copy(); m[0::2, 0::2] = rgb[0][0::2, 0::2]; m[1::2, 1::2] = rgb[2][1::2, 1::2]
    m += r.normal(0, 1, m.shape) * np.sqrt(m * .8 + 400)
    write('%s/%02d_%s.fits' % (sys.argv[1], i + 1, 'L-eNhance' if dual else 'None'), m, 'L-eNhance' if dual else 'None', i)
