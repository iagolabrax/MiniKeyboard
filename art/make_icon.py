# Icono del programa: el mini teclado en posición "recto" (ruedas arriba).
# Estilo sobrio: carcasa negra, teclas blancas, ruedas plateadas y un único detalle de color
# (una tecla con el degradado violeta→cian de la marca).
from PIL import Image, ImageDraw, ImageFilter
import os

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))  # carpeta del repositorio

ACCENT_A = (168, 85, 247)   # violeta
ACCENT_B = (6, 182, 212)    # cian

def lerp(a, b, t): return tuple(int(a[i] + (b[i] - a[i]) * t) for i in range(len(a)))

def grad(w, h, c0, c1, diagonal=False):
    g = Image.new("RGBA", (max(1, w), max(1, h)))
    px = g.load()
    for y in range(h):
        for x in range(w):
            t = ((x / max(1, w - 1)) + (y / max(1, h - 1))) / 2 if diagonal else y / max(1, h - 1)
            px[x, y] = lerp(c0, c1, t)
    return g

def paste_rr(img, box, r, c0, c1, diagonal=False):
    x0, y0, x1, y1 = [int(round(v)) for v in box]
    w, h = x1 - x0, y1 - y0
    m = Image.new("L", (w, h), 0)
    ImageDraw.Draw(m).rounded_rectangle((0, 0, w - 1, h - 1), r, fill=255)
    img.paste(grad(w, h, c0, c1, diagonal), (x0, y0), m)

def shadow(img, box, r, offset, blur, alpha):
    layer = Image.new("RGBA", img.size, (0, 0, 0, 0))
    x0, y0, x1, y1 = box
    ImageDraw.Draw(layer).rounded_rectangle([x0, y0 + offset, x1, y1 + offset], r, fill=(0, 0, 0, alpha))
    img.alpha_composite(layer.filter(ImageFilter.GaussianBlur(blur)))

def knob(img, cx, cy, R, simple):
    if not simple:
        layer = Image.new("RGBA", img.size, (0, 0, 0, 0))
        ImageDraw.Draw(layer).ellipse([cx - R, cy - R + R * 0.14, cx + R, cy + R + R * 0.14], fill=(0, 0, 0, 160))
        img.alpha_composite(layer.filter(ImageFilter.GaussianBlur(R * 0.12)))
    s = int(R * 2)
    m = Image.new("L", (s, s), 0); ImageDraw.Draw(m).ellipse([0, 0, s - 1, s - 1], fill=255)
    img.paste(grad(s, s, (248, 249, 251, 255), (140, 145, 154, 255), True), (int(cx - R), int(cy - R)), m)
    r2 = R * 0.80; s2 = int(r2 * 2)
    m2 = Image.new("L", (s2, s2), 0); ImageDraw.Draw(m2).ellipse([0, 0, s2 - 1, s2 - 1], fill=255)
    img.paste(grad(s2, s2, (170, 175, 184, 255), (250, 251, 253, 255), True), (int(cx - r2), int(cy - r2)), m2)
    d = ImageDraw.Draw(img)
    if not simple:
        k = r2 * 0.2
        while k < r2 * 0.95:
            d.ellipse([cx - k, cy - k, cx + k, cy + k], outline=(255, 255, 255, 40), width=max(1, int(R * 0.02)))
            k += r2 * 0.12
    d.line([(cx, cy - r2 * 0.88), (cx, cy - r2 * 0.45)], fill=(60, 64, 72, 255), width=max(1, int(R * 0.12)))

def draw(N, simple=False):
    img = Image.new("RGBA", (N, N), (0, 0, 0, 0))
    bh = N * 0.95; bw = bh * 0.62
    x0 = (N - bw) / 2; y0 = (N - bh) / 2; x1 = x0 + bw; y1 = y0 + bh
    rad = bw * 0.12
    if not simple:
        shadow(img, (x0, y0, x1, y1), rad, N * 0.02, N * 0.02, 150)
    paste_rr(img, (x0, y0, x1, y1), rad, (44, 46, 52, 255), (12, 12, 14, 255))
    d = ImageDraw.Draw(img)
    d.rounded_rectangle([x0, y0, x1, y1], rad, outline=(92, 96, 106, 255), width=max(1, int(N * (0.008 if not simple else 0.03))))
    if not simple:
        inset = bw * 0.04
        d.rounded_rectangle([x0 + inset, y0 + inset, x1 - inset, y1 - inset], rad * 0.7, outline=(255, 255, 255, 22), width=max(1, int(N * 0.004)))
        for (sx, sy) in [(x0 + bw * 0.07, y0 + bw * 0.07), (x1 - bw * 0.07, y0 + bw * 0.07), (x0 + bw * 0.07, y1 - bw * 0.07), (x1 - bw * 0.07, y1 - bw * 0.07)]:
            s = bw * 0.022
            d.ellipse([sx - s, sy - s, sx + s, sy + s], fill=(110, 114, 122, 255))

    kr = bw * (0.150 if not simple else 0.165)
    ky = y0 + bh * 0.15
    knob(img, x0 + bw * 0.30, ky, kr, simple)
    knob(img, x0 + bw * 0.70, ky, kr, simple)

    gx0 = x0 + bw * 0.09; gx1 = x1 - bw * 0.09
    gy0 = y0 + bh * 0.29; gy1 = y1 - bh * 0.045
    gap = (gx1 - gx0) * (0.085 if not simple else 0.12)
    ks = min(((gx1 - gx0) - 2 * gap) / 3, ((gy1 - gy0) - 3 * gap) / 4)
    tw = 3 * ks + 2 * gap; th = 4 * ks + 3 * gap
    ox = x0 + (bw - tw) / 2; oy = gy0 + ((gy1 - gy0) - th) / 2
    for r in range(4):
        for c in range(3):
            kx0 = ox + c * (ks + gap); ky0 = oy + r * (ks + gap)
            hot = (r == 0 and c == 2)          # el detalle de color
            krad = ks * 0.18
            if simple:
                if hot: paste_rr(img, (kx0, ky0, kx0 + ks, ky0 + ks), krad, ACCENT_A + (255,), ACCENT_B + (255,), True)
                else: d.rounded_rectangle([kx0, ky0, kx0 + ks, ky0 + ks], krad, fill=(238, 240, 243, 255))
                continue
            shadow(img, (kx0, ky0, kx0 + ks, ky0 + ks), krad, ks * 0.07, ks * 0.06, 190)
            if hot:
                # un brillo suave del color, solo en esta tecla
                glow = Image.new("RGBA", (N, N), (0, 0, 0, 0))
                ImageDraw.Draw(glow).rounded_rectangle([kx0 - ks * 0.06, ky0 - ks * 0.06, kx0 + ks * 1.06, ky0 + ks * 1.06], krad * 1.3, fill=lerp(ACCENT_A, ACCENT_B, 0.5) + (120,))
                img.alpha_composite(glow.filter(ImageFilter.GaussianBlur(ks * 0.12)))
                paste_rr(img, (kx0, ky0, kx0 + ks, ky0 + ks), krad, lerp(ACCENT_A, (0, 0, 0), 0.30) + (255,), lerp(ACCENT_B, (0, 0, 0), 0.30) + (255,), True)
                m = ks * 0.09
                paste_rr(img, (kx0 + m, ky0 + m * 0.6, kx0 + ks - m, ky0 + ks - m * 1.5), krad * 0.8, lerp(ACCENT_A, (255, 255, 255), 0.15) + (255,), ACCENT_B + (255,), True)
            else:
                paste_rr(img, (kx0, ky0, kx0 + ks, ky0 + ks), krad, (196, 200, 208, 255), (176, 180, 188, 255))
                m = ks * 0.09
                paste_rr(img, (kx0 + m, ky0 + m * 0.6, kx0 + ks - m, ky0 + ks - m * 1.5), krad * 0.8, (255, 255, 255, 255), (232, 234, 238, 255))
    return img

big = draw(1024)
frames = {s: big.resize((s, s), Image.LANCZOS) for s in [256, 128, 64, 48]}
for s in [32, 24, 16]:
    frames[s] = draw(s * 8, simple=True).resize((s, s), Image.LANCZOS)

order = [256, 128, 64, 48, 32, 24, 16]
frames[256].save(os.path.join(ROOT, "docs", "icono.png"))
frames[256].save(os.path.join(ROOT, "app.ico"), format="ICO", sizes=[(s, s) for s in order], append_images=[frames[s] for s in order[1:]])
big.resize((96, 96), Image.LANCZOS).save(os.path.join(ROOT, "logo.png"))

print("ok")
