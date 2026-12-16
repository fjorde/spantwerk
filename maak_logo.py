"""Logo, programmapictogram en installer-afbeeldingen voor Spantwerk (voorheen VakwerkFBD). Draai: python tools/maak_logo.py
Schrijft assets/logo.png (512), assets/logo_1024.png, assets/Spantwerk.ico (16-256), assets/banner.png en
assets/installer/wizard_groot_*.bmp en wizard_klein_*.bmp (Inno Setup, 100-200% schermschaal)."""
import math
import os

from PIL import Image, ImageDraw, ImageFilter, ImageFont

HIER = os.path.dirname(os.path.abspath(__file__))
UIT = os.path.join(HIER, "..", "assets")
os.makedirs(os.path.join(UIT, "installer"), exist_ok=True)

NAAM = "Spantwerk"                                             # naam van het programma (ook in AppInfo.cs en de installer)
ONDERTITEL = "Vakwerken ontwerpen, berekenen en bouwen"
NAVY, BLAUW, LICHT, ORANJE, WIT = (11, 37, 92), (31, 111, 235), (120, 176, 255), (255, 149, 42), (255, 255, 255)


def font(grootte, vet=True):
    for f in ("DejaVuSans-Bold.ttf" if vet else "DejaVuSans.ttf", "segoeuib.ttf" if vet else "segoeui.ttf", "arialbd.ttf"):
        for d in ("/usr/share/fonts/truetype/dejavu", "C:/Windows/Fonts", ""):
            try:
                return ImageFont.truetype(os.path.join(d, f) if d else f, grootte)
            except OSError:
                pass
    return ImageFont.load_default()


def verloop(w, h, boven, onder, hoek=False):
    """Verticaal (of diagonaal) kleurverloop."""
    im = Image.new("RGB", (w, h))
    px = im.load()
    for y in range(h):
        for x in range(w):
            f = ((x / w + y / h) / 2) if hoek else y / max(h - 1, 1)
            px[x, y] = tuple(int(boven[i] + (onder[i] - boven[i]) * f) for i in range(3))
    return im


def vakwerk(d, x0, y0, b, h, dikte, kleur, knoop_r, knoop_kleur, rand=None, velden=4):
    """Warren-ligger met verticalen: onderrand, bovenrand, diagonalen; knopen als bolletjes."""
    dx = b / velden
    onder = [(x0 + i * dx, y0 + h) for i in range(velden + 1)]
    boven = [(x0 + (i + 0.5) * dx, y0) for i in range(velden)]
    lijnen = [(onder[i], onder[i + 1]) for i in range(velden)] + [(boven[i], boven[i + 1]) for i in range(velden - 1)]
    for i in range(velden):
        lijnen += [(onder[i], boven[i]), (boven[i], onder[i + 1])]
    for a, c in lijnen:
        d.line([a, c], fill=kleur, width=dikte)
    for (x, y) in onder + boven:
        d.ellipse([x - dikte / 2, y - dikte / 2, x + dikte / 2, y + dikte / 2], fill=kleur)
    for (x, y) in onder + boven:
        d.ellipse([x - knoop_r, y - knoop_r, x + knoop_r, y + knoop_r], fill=knoop_kleur, outline=rand or kleur,
                  width=max(1, int(knoop_r * 0.45)))
    return onder, boven


def logo(n=1024, velden=4):
    S = 4                                                       # supersampling voor gladde randen
    N = n * S
    masker = Image.new("L", (N, N), 0)
    ImageDraw.Draw(masker).rounded_rectangle([0, 0, N - 1, N - 1], radius=int(N * 0.22), fill=255)
    achter = verloop(64, 64, (22, 84, 200), NAVY, hoek=True).resize((N, N), Image.BICUBIC)
    glans = Image.new("L", (N, N), 0)                            # zachte lichtvlek linksboven
    ImageDraw.Draw(glans).ellipse([-N * 0.35, -N * 0.55, N * 0.95, N * 0.45], fill=70)
    glans = glans.filter(ImageFilter.GaussianBlur(N * 0.08))
    achter = Image.composite(Image.new("RGB", (N, N), LICHT), achter, glans)
    im = Image.new("RGBA", (N, N), (0, 0, 0, 0))
    im.paste(achter, (0, 0), masker)
    d = ImageDraw.Draw(im)
    # grondlijn met opleggingen
    gy = N * 0.735
    dik = 0.042 if velden >= 4 else 0.075                        # klein pictogram: minder velden, dikkere lijnen
    vakwerk(d, N * 0.14, N * 0.40, N * 0.72, gy - N * 0.40, int(N * dik), WIT, N * (0.040 if velden >= 4 else 0.06), BLAUW, rand=WIT,
            velden=velden)
    for x in (N * 0.14, N * 0.86):
        d.polygon([(x, gy + N * 0.02), (x - N * 0.055, gy + N * 0.11), (x + N * 0.055, gy + N * 0.11)], fill=(255, 255, 255, 235))
    d.rounded_rectangle([N * 0.07, gy + N * 0.115, N * 0.93, gy + N * 0.135], radius=int(N * 0.01), fill=(255, 255, 255, 200))
    # lastpijl (oranje) op de middelste bovenknoop
    cx, top = N * 0.5, N * 0.40
    d.line([(cx, N * 0.11), (cx, top - N * 0.085)], fill=ORANJE, width=int(N * 0.045))
    d.polygon([(cx - N * 0.065, top - N * 0.10), (cx + N * 0.065, top - N * 0.10), (cx, top - N * 0.035)], fill=ORANJE)
    return im.resize((n, n), Image.LANCZOS)


def bmp(im, pad):
    im.convert("RGB").save(pad, "BMP")


def wizard_groot(schaal):
    w, h = round(164 * schaal), round(314 * schaal)
    im = verloop(w, h, (16, 52, 128), (8, 22, 58))
    d = ImageDraw.Draw(im, "RGBA")
    stap = max(8, round(14 * schaal))                            # fijn raster zoals in het programma
    for x in range(0, w, stap):
        d.line([(x, 0), (x, h)], fill=(255, 255, 255, 14))
    for y in range(0, h, stap):
        d.line([(0, y), (w, y)], fill=(255, 255, 255, 14))
    # groot vakwerk onderaan, half transparant
    vakwerk(d, -w * 0.15, h * 0.70, w * 1.3, h * 0.16, max(2, round(3 * schaal)), (140, 190, 255, 110), 2.6 * schaal, (16, 52, 128, 255),
            rand=(140, 190, 255, 160), velden=5)
    lg = logo(round(92 * schaal))
    im.paste(lg, ((w - lg.width) // 2, round(30 * schaal)), lg)
    f1, f2 = font(round(19 * schaal)), font(round(9.5 * schaal), vet=False)
    for tekst, f, y, kl in ((NAAM, f1, 136, WIT), ("Vakwerken ontwerpen,", f2, 166, (190, 215, 255)),
                            ("berekenen en bouwen", f2, 180, (190, 215, 255))):
        tw = d.textlength(tekst, font=f)
        d.text(((w - tw) / 2, round(y * schaal)), tekst, font=f, fill=kl)
    d.line([(w * 0.3, round(202 * schaal)), (w * 0.7, round(202 * schaal))], fill=ORANJE + (255,), width=max(1, round(2 * schaal)))
    return im


def wizard_klein(schaal):
    w, h = round(55 * schaal), round(58 * schaal)
    im = Image.new("RGB", (w, h), WIT)
    lg = logo(round(50 * schaal))
    im.paste(lg, ((w - lg.width) // 2, (h - lg.height) // 2), lg)
    return im


def banner():
    w, h = 1280, 320
    im = verloop(w, h, (16, 52, 128), (8, 22, 58))
    d = ImageDraw.Draw(im, "RGBA")
    for x in range(0, w, 24):
        d.line([(x, 0), (x, h)], fill=(255, 255, 255, 12))
    for y in range(0, h, 24):
        d.line([(0, y), (w, y)], fill=(255, 255, 255, 12))
    vakwerk(d, w * 0.55, h * 0.22, w * 0.5, h * 0.55, 6, (140, 190, 255, 90), 9, (16, 52, 128, 255), rand=(140, 190, 255, 140), velden=5)
    lg = logo(220)
    im.paste(lg, (60, (h - 220) // 2), lg)
    d.text((310, 92), NAAM, font=font(78), fill=WIT)
    d.text((314, 190), ONDERTITEL, font=font(30, vet=False), fill=(190, 215, 255))
    return im


if __name__ == "__main__":
    groot = logo(1024)
    groot.save(os.path.join(UIT, "logo_1024.png"))
    groot.resize((512, 512), Image.LANCZOS).save(os.path.join(UIT, "logo.png"))
    maten = [16, 20, 24, 32, 40, 48, 64, 128, 256]
    klein = logo(512, velden=2)
    beelden = [(klein if m <= 24 else groot).resize((m, m), Image.LANCZOS) for m in maten]
    beelden[-1].save(os.path.join(UIT, "Spantwerk.ico"), sizes=[(m, m) for m in maten], append_images=beelden[:-1])
    klein.resize((256, 256), Image.LANCZOS).save(os.path.join(UIT, "logo_klein.png"))
    banner().save(os.path.join(UIT, "banner.png"))
    for pct in (100, 125, 150, 175, 200):
        bmp(wizard_groot(pct / 100), os.path.join(UIT, "installer", f"wizard_groot_{pct}.bmp"))
        bmp(wizard_klein(pct / 100), os.path.join(UIT, "installer", f"wizard_klein_{pct}.bmp"))
    print("klaar:", sorted(os.listdir(UIT)), sorted(os.listdir(os.path.join(UIT, "installer"))))
