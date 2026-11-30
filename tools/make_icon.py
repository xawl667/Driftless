"""Génère l'icône Driftless : un « D » dont la courbe est une bande de lumière (bleu -> violet -> magenta).

Redessin vectoriel du visuel choisi (branding/icon-source.webp), pour un rendu net à toutes les tailles.
Sorties :
  src/Driftless/Assets/icon.ico   (16 à 256 px)
  src/Driftless/Assets/icon.png   (256 px)
  branding/icon-1024.png          (maître)
"""
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageChops

ROOT = Path(__file__).resolve().parent.parent
REF = 1254  # le visuel d'origine fait 1254 px : toutes les cotes ci-dessous en dépendent

BG = (5, 8, 18)
BAR = (47, 50, 58)
# couleurs relevées sur le visuel, le long de la courbe du D (0 = haut, 1 = bas)
GRADIENT = [(0.0, (0, 239, 254)), (0.18, (27, 136, 252)), (0.35, (104, 68, 248)), (0.5, (175, 49, 251)),
            (0.65, (218, 46, 252)), (0.82, (253, 58, 252)), (1.0, (253, 90, 252))]


def lerp(a, b, t):
    return tuple(round(a[i] + (b[i] - a[i]) * t) for i in range(3))


def gradient_color(t):
    for (t0, c0), (t1, c1) in zip(GRADIENT, GRADIENT[1:]):
        if t <= t1:
            return lerp(c0, c1, (t - t0) / (t1 - t0))
    return GRADIENT[-1][1]


def render(size, zoom=1.0):
    """Rend l'icône à `size` px (suréchantillonnée x4). `zoom` > 1 réduit la marge pour les petites tailles."""
    ss = size * 4
    k = ss / REF * zoom
    off = ss / 2 - REF / 2 * k  # recentre après zoom

    def P(x, y):
        return (off + x * k, off + y * k)

    def box(x0, y0, x1, y1):
        a, b = P(x0, y0), P(x1, y1)
        return [a[0], a[1], b[0], b[1]]

    img = Image.new("RGBA", (ss, ss), (0, 0, 0, 0))

    # fond : carré arrondi
    bg = Image.new("L", (ss, ss), 0)
    m = ss * 0.02
    ImageDraw.Draw(bg).rounded_rectangle([m, m, ss - m, ss - m], radius=ss * 0.22, fill=255)
    img.paste(Image.new("RGBA", (ss, ss), BG + (255,)), (0, 0), bg)

    # barre verticale (gris anthracite)
    d = ImageDraw.Draw(img)
    d.rectangle(box(293, 217, 457, 1008), fill=BAR + (255,))

    # forme du D lumineux = contour extérieur moins contour intérieur
    shape = Image.new("L", (ss, ss), 0)
    s = ImageDraw.Draw(shape)
    s.rectangle(box(457, 217, 622, 1008), fill=255)
    s.pieslice(box(622 - 400, 612 - 395.5, 622 + 400, 612 + 395.5), -90, 90, fill=255)
    s.rectangle(box(457, 367, 627, 855), fill=0)
    s.pieslice(box(627 - 225, 611 - 244, 627 + 225, 611 + 244), -90, 90, fill=0)

    # dégradé qui suit la courbe du D : cyan en haut -> violet -> magenta en bas
    cx, cy = P(622, 612)
    yy, xx = np.mgrid[0:ss, 0:ss].astype(np.float32)
    angle = np.degrees(np.arctan2(yy - cy, xx - cx))           # -90 en haut, +90 en bas
    t = np.clip((angle + 90) / 180, 0, 1)
    t = np.where(xx < cx, np.where(yy < cy, 0.0, 1.0), t)     # barres horizontales du D
    stops_t = np.array([g[0] for g in GRADIENT])
    rgb = np.stack([np.interp(t, stops_t, [g[1][i] for g in GRADIENT]) for i in range(3)], axis=-1)
    grad = Image.fromarray(np.dstack([rgb, np.full(t.shape, 255)]).astype(np.uint8), "RGBA")

    # lueur douce qui reste dans le fond (pas de halo hors de l'icône)
    glow = Image.new("RGBA", (ss, ss), (0, 0, 0, 0))
    glow.paste(grad, (0, 0), shape)
    glow = glow.filter(ImageFilter.GaussianBlur(ss * 0.012))
    glow.putalpha(ImageChops.multiply(glow.getchannel("A"), bg).point(lambda a: int(a * 0.45)))
    img = Image.alpha_composite(img, glow)

    # bande lumineuse, avec un cœur légèrement plus clair au centre de la bande
    band = Image.new("RGBA", (ss, ss), (0, 0, 0, 0))
    band.paste(grad, (0, 0), shape)
    img = Image.alpha_composite(img, band)
    core = shape.filter(ImageFilter.GaussianBlur(ss * 0.025))
    core = ImageChops.multiply(core, shape).point(lambda a: int(max(0, a - 170) * 0.15))
    highlight = Image.new("RGBA", (ss, ss), (255, 255, 255, 0))
    highlight.putalpha(core)
    img = Image.alpha_composite(img, highlight)

    return img.resize((size, size), Image.LANCZOS)


def main():
    assets = ROOT / "src" / "Driftless" / "Assets"
    branding = ROOT / "branding"
    assets.mkdir(parents=True, exist_ok=True)
    branding.mkdir(exist_ok=True)

    render(1024).save(branding / "icon-1024.png")
    render(256).save(assets / "icon.png")

    # petites tailles : un peu moins de marge pour rester lisible dans la barre des tâches
    sizes = [16, 20, 24, 32, 40, 48, 64, 96, 128, 256]
    frames = [render(n, zoom=1.12 if n <= 32 else 1.0) for n in sizes]
    frames[-1].save(assets / "icon.ico", sizes=[(n, n) for n in sizes], append_images=frames[:-1])
    print("icône générée :", assets / "icon.ico")


if __name__ == "__main__":
    main()
