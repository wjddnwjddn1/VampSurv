"""Draws the UI icons for Crystal Survivor as 32x32 pixel art and saves them 4x upscaled (128x128).

Run from the repository root:  python3 Tools/make_icons.py
Output: Assets/Resources/UI/Icons/*.png  (made from scratch for this project, no outside art)
"""
import math
import os
from PIL import Image, ImageDraw, ImageFilter

OUT = os.path.join("Assets", "Resources", "UI", "Icons")
S = 32  # working grid

INK = (22, 26, 44, 255)
WHITE = (255, 255, 255, 255)
MINT = (100, 242, 196, 255)
MINT_D = (40, 170, 140, 255)
SKY = (115, 199, 255, 255)
SKY_D = (55, 120, 210, 255)
GOLD = (255, 196, 80, 255)
GOLD_D = (205, 130, 40, 255)
CORAL = (255, 115, 120, 255)
CORAL_D = (200, 60, 75, 255)
PURPLE = (200, 140, 255, 255)
PURPLE_D = (125, 80, 205, 255)
ORANGE = (255, 150, 60, 255)
ORANGE_D = (215, 80, 40, 255)
YELLOW = (255, 240, 110, 255)
GREEN = (120, 220, 110, 255)
GREEN_D = (55, 150, 70, 255)
STEEL = (165, 180, 205, 255)
STEEL_D = (95, 110, 140, 255)
BROWN = (170, 110, 70, 255)
BROWN_D = (110, 65, 45, 255)


def canvas():
    img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    return img, ImageDraw.Draw(img)


def finish(img, name, outline=INK, sparkle=False):
    """Adds a 1px dark outline, optional gold sparkles, and saves at 4x with nearest scaling."""
    alpha = img.split()[3].point(lambda a: 255 if a > 0 else 0)
    grown = alpha.filter(ImageFilter.MaxFilter(3))
    ring = Image.new("RGBA", (S, S), outline)
    base = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    base.paste(ring, (0, 0), grown)
    base.alpha_composite(img)
    if sparkle:
        d = ImageDraw.Draw(base)
        for (x, y) in ((5, 6), (26, 25)):
            d.point([(x, y - 1), (x - 1, y), (x, y), (x + 1, y), (x, y + 1)], fill=GOLD)
            d.point((x, y), fill=WHITE)
    base.resize((S * 4, S * 4), Image.NEAREST).save(os.path.join(OUT, name + ".png"))


def gem(d, cx, cy, w, h, light, dark, tilt=0.0):
    """A pointed crystal: two-tone so it reads as faceted."""
    def rot(px, py):
        a = math.radians(tilt)
        x, y = px - cx, py - cy
        return (cx + x * math.cos(a) - y * math.sin(a), cy + x * math.sin(a) + y * math.cos(a))
    top, bottom = rot(cx, cy - h / 2), rot(cx, cy + h / 2)
    left, right = rot(cx - w / 2, cy - h / 6), rot(cx + w / 2, cy - h / 6)
    mid = rot(cx, cy - h / 6)
    d.polygon([top, right, bottom, left], fill=light)
    d.polygon([mid, right, bottom], fill=dark)
    d.line([top, mid], fill=WHITE)


def ring(d, cx, cy, r, color, width=2):
    d.ellipse([cx - r, cy - r, cx + r, cy + r], outline=color, width=width)


def bolt(d, x, y, scale, color):
    pts = [(0, 0), (6, 0), (3, 6), (7, 6), (-1, 16), (2, 8), (-2, 8)]
    d.polygon([(x + px * scale, y + py * scale) for px, py in pts], fill=color)


def flame(d, cx, cy, r, outer, inner):
    d.polygon([(cx - r, cy), (cx - r * .4, cy - r * 1.3), (cx, cy - r * .7), (cx + r * .3, cy - r * 1.7),
               (cx + r, cy - r * .2), (cx + r, cy + r * .4), (cx, cy + r), (cx - r, cy + r * .5)], fill=outer)
    d.ellipse([cx - r * .55, cy - r * .3, cx + r * .55, cy + r * .75], fill=inner)


# ---------- weapons (evo = evolved version: gold accents and sparkles) ----------

def w_bolt(evo):
    img, d = canvas()
    light, dark = (GOLD, GOLD_D) if evo else (SKY, SKY_D)
    for i, off in enumerate((-7, 0, 7) if evo else (0,)):
        gem(d, 18 + off * .3, 15 + off, 8, 18, light, dark, tilt=45)
    for y in (9, 14, 19):
        d.line([(3, y + 4), (8, y)], fill=MINT if not evo else WHITE)
    return img


def w_fan(evo):
    img, d = canvas()
    light, dark = (GOLD, GOLD_D) if evo else (MINT, MINT_D)
    angles = (-60, -30, 0, 30, 60) if evo else (-35, 0, 35)
    for a in angles:
        r = math.radians(a - 90)
        gem(d, 16 + math.cos(r) * 9, 22 + math.sin(r) * 9, 6, 12, light, dark, tilt=a)
    d.ellipse([13, 22, 19, 28], fill=STEEL)
    return img


def w_pulse(evo):
    img, d = canvas()
    c = GOLD if evo else MINT
    ring(d, 16, 16, 13, c, 2)
    ring(d, 16, 16, 8, SKY if not evo else ORANGE, 2)
    d.ellipse([12, 12, 20, 20], fill=WHITE)
    if evo:
        for a in range(0, 360, 45):
            r = math.radians(a)
            d.point((16 + math.cos(r) * 15, 16 + math.sin(r) * 15), fill=GOLD)
    return img


def w_chain(evo):
    img, d = canvas()
    bolt(d, 13, 3, 1.6, GOLD if evo else YELLOW)
    if evo:
        bolt(d, 4, 10, .9, YELLOW)
        bolt(d, 22, 10, .9, YELLOW)
    for x, y in ((5, 26), (26, 6), (27, 25)):
        d.ellipse([x - 2, y - 2, x + 2, y + 2], fill=SKY)
    return img


def w_burst(evo):
    img, d = canvas()
    flame(d, 16, 18, 10 if evo else 8, ORANGE_D if not evo else ORANGE, YELLOW)
    if evo:
        ring(d, 16, 19, 13, GOLD, 1)
    for x, y in ((6, 8), (25, 9), (27, 20)):
        d.point((x, y), fill=ORANGE)
    return img


def w_pierce(evo):
    img, d = canvas()
    c = GOLD if evo else SKY
    d.line([(3, 28), (24, 7)], fill=c, width=4 if evo else 3)
    d.line([(3, 28), (24, 7)], fill=WHITE, width=1)
    d.polygon([(29, 2), (18, 7), (24, 13)], fill=c)
    if evo:
        d.line([(8, 30), (28, 10)], fill=SKY, width=1)
    return img


def w_mine(evo):
    img, d = canvas()
    for a in range(0, 360, 45):
        r = math.radians(a)
        d.line([(16, 17), (16 + math.cos(r) * 12, 17 + math.sin(r) * 12)], fill=STEEL_D, width=2)
    d.ellipse([7, 8, 25, 26], fill=STEEL_D if not evo else GOLD_D)
    d.ellipse([9, 10, 23, 24], fill=STEEL if not evo else GOLD)
    d.ellipse([13, 14, 19, 20], fill=CORAL)
    d.point((15, 15), fill=WHITE)
    return img


def w_resonance(evo):
    img, d = canvas()
    gem(d, 16, 17, 10, 18, PURPLE if not evo else GOLD, PURPLE_D if not evo else GOLD_D)
    for r in (11, 14) if not evo else (10, 13, 15):
        d.arc([16 - r, 17 - r, 16 + r, 17 + r], 200, 340, fill=PURPLE, width=1)
        d.arc([16 - r, 17 - r, 16 + r, 17 + r], 20, 160, fill=PURPLE, width=1)
    return img


def w_whip(evo):
    img, d = canvas()
    c = GOLD if evo else CORAL
    cd = GOLD_D if evo else CORAL_D
    # Handle at bottom-left, sweeping luminous crystal lash across the upper-right arc.
    d.line([(5, 27), (10, 22)], fill=BROWN, width=3)
    d.arc([4, 4, 28, 28], 200, 355, fill=cd, width=4)
    d.arc([5, 5, 27, 27], 205, 350, fill=c, width=2)
    d.arc([7, 7, 25, 25], 220, 340, fill=WHITE, width=1)
    d.polygon([(27, 13), (30, 17), (25, 19)], fill=WHITE if evo else c)
    if evo:
        d.arc([2, 2, 30, 30], 195, 360, fill=YELLOW, width=1)
    return img


def w_orbit(evo):
    img, d = canvas()
    c = GOLD if evo else MINT
    cd = GOLD_D if evo else MINT_D
    d.ellipse([4, 4, 28, 28], outline=SKY if not evo else GOLD, width=1)
    if evo:
        d.ellipse([8, 8, 24, 24], outline=PURPLE, width=1)
    for angle in (30, 150, 270) if evo else (45, 225):
        r = math.radians(angle)
        cx, cy = 16 + math.cos(r) * 11, 16 + math.sin(r) * 11
        gem(d, cx, cy, 7, 10, c, cd, tilt=angle + 90)
    d.ellipse([14, 14, 18, 18], fill=WHITE)
    return img


WEAPONS = {"bolt": w_bolt, "fan": w_fan, "pulse": w_pulse, "chain": w_chain,
           "burst": w_burst, "pierce": w_pierce, "mine": w_mine, "resonance": w_resonance,
           "whip": w_whip, "orbit": w_orbit}

# ---------- passives ----------

def p_might():
    img, d = canvas()
    gem(d, 16, 16, 16, 24, CORAL, CORAL_D)
    d.rectangle([24, 4, 26, 12], fill=GOLD); d.rectangle([21, 7, 29, 9], fill=GOLD)
    return img


def p_gears():
    img, d = canvas()
    for a in range(0, 360, 45):
        r = math.radians(a)
        x, y = 16 + math.cos(r) * 11, 16 + math.sin(r) * 11
        d.rectangle([x - 2, y - 2, x + 2, y + 2], fill=STEEL_D)
    d.ellipse([6, 6, 26, 26], fill=STEEL)
    d.ellipse([12, 12, 20, 20], fill=STEEL_D)
    d.ellipse([14, 14, 18, 18], fill=(0, 0, 0, 0))
    d.arc([8, 8, 24, 24], 200, 260, fill=WHITE)
    return img


def p_boots():
    img, d = canvas()
    d.polygon([(9, 4), (19, 4), (19, 19), (27, 21), (28, 27), (7, 27), (7, 20)], fill=BROWN)
    d.rectangle([7, 25, 28, 28], fill=BROWN_D)
    d.rectangle([9, 4, 19, 7], fill=GOLD)
    d.line([(3, 12), (6, 12)], fill=SKY); d.line([(2, 17), (6, 17)], fill=SKY)
    return img


def p_lantern():
    img, d = canvas()
    d.ellipse([3, 6, 29, 30], fill=(255, 210, 110, 70))
    d.rectangle([13, 3, 19, 6], fill=STEEL_D)
    d.rectangle([9, 7, 23, 26], fill=STEEL_D)
    d.rectangle([11, 9, 21, 24], fill=GOLD)
    d.ellipse([13, 12, 19, 21], fill=YELLOW)
    d.rectangle([8, 26, 24, 28], fill=STEEL)
    return img


def p_armor():
    img, d = canvas()
    d.polygon([(16, 3), (27, 7), (26, 18), (16, 29), (6, 18), (5, 7)], fill=SKY)
    d.polygon([(16, 3), (27, 7), (26, 18), (16, 29)], fill=SKY_D)
    d.line([(16, 6), (16, 26)], fill=WHITE)
    d.line([(9, 13), (23, 13)], fill=WHITE)
    return img


def p_moss():
    img, d = canvas()
    d.ellipse([5, 6, 25, 22], fill=GREEN)
    d.polygon([(5, 14), (25, 14), (15, 26)], fill=GREEN)
    d.line([(6, 27), (22, 10)], fill=GREEN_D, width=2)
    d.rectangle([23, 20, 25, 28], fill=CORAL); d.rectangle([20, 23, 28, 25], fill=CORAL)
    return img


def p_lens():
    img, d = canvas()
    d.line([(20, 20), (28, 28)], fill=BROWN, width=4)
    d.ellipse([3, 3, 22, 22], fill=STEEL_D)
    d.ellipse([6, 6, 19, 19], fill=(170, 230, 255, 255))
    d.arc([7, 7, 17, 17], 190, 260, fill=WHITE, width=2)
    return img


def p_luck():
    img, d = canvas()
    for x, y in ((10, 10), (22, 10), (10, 22), (22, 22)):
        d.ellipse([x - 6, y - 6, x + 6, y + 6], fill=GREEN)
    d.ellipse([12, 12, 20, 20], fill=GOLD)
    d.point((15, 14), fill=WHITE)
    return img


PASSIVES = {"might": p_might, "gears": p_gears, "boots": p_boots, "lantern": p_lantern,
            "armor": p_armor, "moss": p_moss, "lens": p_lens, "luck": p_luck}

# ---------- skills ----------

def s00():  # 수정 연사
    img, d = canvas()
    for i in range(3):
        gem(d, 9 + i * 7, 22 - i * 6, 6, 12, SKY if i < 2 else MINT, SKY_D, tilt=45)
    return img


def s01():  # 응급 수리
    img, d = canvas()
    d.ellipse([4, 4, 28, 28], fill=GREEN_D)
    d.rectangle([13, 8, 19, 24], fill=WHITE); d.rectangle([8, 13, 24, 19], fill=WHITE)
    return img


def s02():  # 채굴 충격파
    img, d = canvas()
    ring(d, 16, 22, 11, MINT, 1)
    d.line([(9, 25), (22, 8)], fill=BROWN, width=3)
    d.polygon([(14, 5), (28, 9), (26, 12), (16, 9)], fill=STEEL)
    return img


def s03():  # 전류 창
    img, d = canvas()
    d.line([(4, 28), (22, 10)], fill=STEEL_D, width=3)
    d.polygon([(28, 4), (19, 8), (24, 13)], fill=YELLOW)
    bolt(d, 5, 4, .8, YELLOW)
    return img


def s04():  # 한기 장막
    img, d = canvas()
    for a in (0, 60, 120):
        r = math.radians(a)
        dx, dy = math.cos(r) * 12, math.sin(r) * 12
        d.line([(16 - dx, 16 - dy), (16 + dx, 16 + dy)], fill=SKY, width=2)
    d.ellipse([12, 12, 20, 20], fill=WHITE)
    return img


def s05():  # 쌍성 탄환
    img, d = canvas()
    for x, y in ((10, 20), (22, 11)):
        d.ellipse([x - 6, y - 6, x + 6, y + 6], fill=ORANGE)
        d.ellipse([x - 3, y - 3, x + 2, y + 2], fill=YELLOW)
    d.line([(3, 28), (6, 25)], fill=ORANGE); d.line([(15, 19), (18, 16)], fill=ORANGE)
    return img


def s06():  # 비상 보호막
    img, d = canvas()
    d.ellipse([3, 3, 29, 29], fill=(100, 242, 196, 90))
    ring(d, 16, 16, 13, MINT, 2)
    d.arc([7, 7, 21, 21], 190, 250, fill=WHITE, width=2)
    return img


def s07():  # 수정 흡인
    img, d = canvas()
    d.arc([5, 5, 27, 27], 0, 180, fill=CORAL, width=6)
    d.rectangle([5, 6, 10, 16], fill=CORAL); d.rectangle([22, 6, 27, 16], fill=CORAL)
    d.rectangle([5, 3, 10, 6], fill=STEEL); d.rectangle([22, 3, 27, 6], fill=STEEL)
    gem(d, 16, 9, 5, 8, SKY, SKY_D)
    return img


def s08():  # 공방 지뢰
    img = w_mine(False)
    d = ImageDraw.Draw(img)
    # A small gold cog in the corner marks it as the workshop version.
    for k in range(0, 360, 60):
        r = math.radians(k)
        d.rectangle([25 + math.cos(r) * 4 - 1, 6 + math.sin(r) * 4 - 1, 25 + math.cos(r) * 4 + 1, 6 + math.sin(r) * 4 + 1], fill=GOLD_D)
    d.ellipse([21, 2, 29, 10], fill=GOLD)
    d.ellipse([24, 5, 26, 7], fill=INK)
    return img


def s09():  # 과열 가속
    img, d = canvas()
    flame(d, 13, 18, 8, ORANGE_D, YELLOW)
    d.polygon([(24, 4), (30, 12), (26, 12), (26, 22), (22, 22), (22, 12), (18, 12)], fill=MINT)
    return img


def s10():  # 균열 붕괴
    img, d = canvas()
    d.ellipse([4, 9, 28, 25], fill=PURPLE_D)
    d.line([(8, 17), (12, 13), (15, 19), (19, 12), (22, 18), (25, 15)], fill=WHITE, width=2)
    d.point([(6, 5), (26, 4), (28, 27)], fill=PURPLE)
    return img


def s11():  # 심층 역전
    img, d = canvas()
    d.arc([4, 4, 28, 28], 200, 340, fill=PURPLE, width=3)
    d.arc([4, 4, 28, 28], 20, 160, fill=GOLD, width=3)
    d.polygon([(25, 4), (29, 11), (22, 11)], fill=PURPLE)
    d.polygon([(7, 28), (3, 21), (10, 21)], fill=GOLD)
    d.ellipse([13, 13, 19, 19], fill=WHITE)
    return img


def s12():  # 회전 곡괭이
    img, d = canvas()
    d.arc([3, 3, 29, 29], 20, 150, fill=GOLD, width=2)
    d.arc([3, 3, 29, 29], 200, 330, fill=GOLD, width=2)
    d.line([(10, 24), (22, 10)], fill=BROWN, width=3)
    d.line([(13, 8), (25, 16)], fill=STEEL, width=3)
    d.point([(25, 16), (26, 17)], fill=SKY)
    return img


def s13():  # 수정 낙뢰
    img, d = canvas()
    d.polygon([(19, 3), (11, 15), (16, 15), (12, 27), (23, 13), (18, 13)], fill=SKY)
    d.line([(18, 5), (14, 14), (17, 14), (14, 23)], fill=WHITE, width=1)
    d.ellipse([7, 24, 25, 29], outline=SKY, width=1)
    return img


def s14():  # 용암 발자국
    img, d = canvas()
    d.ellipse([4, 17, 28, 28], fill=ORANGE_D)
    d.ellipse([7, 19, 25, 26], fill=ORANGE)
    d.ellipse([11, 21, 21, 25], fill=YELLOW)
    flame(d, 11, 16, 5, ORANGE_D, YELLOW)
    flame(d, 21, 15, 6, ORANGE_D, YELLOW)
    return img


def s15():  # 중력 수정
    img, d = canvas()
    d.ellipse([3, 3, 29, 29], outline=PURPLE, width=1)
    d.ellipse([7, 7, 25, 25], outline=PURPLE_D, width=2)
    gem(d, 16, 16, 10, 15, PURPLE, PURPLE_D)
    for (x, y) in ((6, 16), (26, 16), (16, 6), (16, 26)):
        d.point((x, y), fill=WHITE)
    return img


def s16():  # 산탄 난사 (ScatterVolley)
    img, d = canvas()
    for a, dist in ((-28, 10), (-10, 13), (10, 13), (28, 10), (0, 7)):
        r = math.radians(a - 45)
        cx, cy = 8 + math.cos(r) * dist, 24 + math.sin(r) * dist
        gem(d, cx, cy, 5, 9, GOLD, GOLD_D, tilt=a + 45)
    d.ellipse([4, 21, 11, 28], fill=ORANGE)
    return img


def s17():  # 비전 유성 (ArcaneMeteor)
    img, d = canvas()
    d.line([(26, 4), (15, 15)], fill=PURPLE, width=5)
    d.line([(28, 8), (19, 17)], fill=SKY, width=2)
    d.ellipse([5, 13, 19, 27], fill=PURPLE_D)
    d.ellipse([8, 16, 16, 24], fill=PURPLE)
    d.ellipse([10, 18, 14, 22], fill=WHITE)
    return img


def s18():  # 회전 분쇄날 (WhirlwindBlade)
    img, d = canvas()
    ring(d, 16, 16, 11, MINT, 2)
    for a in (0, 90, 180, 270):
        r = math.radians(a)
        x1, y1 = 16 + math.cos(r) * 6, 16 + math.sin(r) * 6
        x2, y2 = 16 + math.cos(r + .55) * 14, 16 + math.sin(r + .55) * 14
        x3, y3 = 16 + math.cos(r - .25) * 13, 16 + math.sin(r - .25) * 13
        d.polygon([(x1, y1), (x2, y2), (x3, y3)], fill=STEEL)
    d.ellipse([12, 12, 20, 20], fill=GOLD)
    return img


def s19():  # 뇌전 폭풍 (ThunderStorm)
    img, d = canvas()
    d.ellipse([4, 4, 20, 13], fill=STEEL_D)
    d.ellipse([11, 3, 28, 13], fill=STEEL)
    bolt(d, 7, 11, .95, YELLOW)
    bolt(d, 18, 11, 1.05, SKY)
    return img


def s20():  # 마그마 분출 (MagmaEruption)
    img, d = canvas()
    d.polygon([(4, 28), (11, 14), (21, 14), (28, 28)], fill=BROWN_D)
    d.polygon([(9, 28), (13, 15), (19, 15), (23, 28)], fill=ORANGE_D)
    flame(d, 16, 11, 7, ORANGE, YELLOW)
    for x, y in ((7, 8), (25, 7), (16, 3)):
        d.ellipse([x - 2, y - 2, x + 2, y + 2], fill=YELLOW)
    return img


def s21():  # 수정 화살비 (CrystalArrowRain)
    img, d = canvas()
    for x, y in ((8, 6), (16, 4), (24, 7)):
        d.line([(x, y), (x - 3, y + 16)], fill=SKY, width=2)
        d.polygon([(x - 3, y + 20), (x - 7, y + 14), (x + 1, y + 15)], fill=MINT)
    return img


def s22():  # 자동 포탑 (AutoTurret)
    img, d = canvas()
    d.rectangle([6, 22, 26, 27], fill=STEEL_D)
    d.rectangle([11, 14, 21, 22], fill=GOLD_D)
    d.rectangle([8, 8, 22, 15], fill=GOLD)
    d.rectangle([20, 10, 29, 13], fill=STEEL)
    d.ellipse([12, 10, 16, 14], fill=SKY)
    return img


def s23():  # 공허 눈보라 (VoidBlizzard)
    img, d = canvas()
    d.arc([3, 3, 29, 29], 0, 290, fill=SKY, width=2)
    d.arc([7, 7, 25, 25], 90, 360, fill=PURPLE, width=2)
    gem(d, 16, 16, 8, 12, SKY, PURPLE_D)
    return img


def s24():  # 맹독 구름 (VenomCloud)
    img, d = canvas()
    for x, y, r in ((11, 18, 7), (20, 17, 8), (15, 12, 7)):
        d.ellipse([x - r, y - r, x + r, y + r], fill=GREEN_D)
    for x, y, r in ((12, 17, 4), (20, 16, 5), (15, 11, 4)):
        d.ellipse([x - r, y - r, x + r, y + r], fill=GREEN)
    for x, y in ((8, 7), (25, 8), (16, 26)):
        d.ellipse([x - 2, y - 2, x + 2, y + 2], fill=MINT)
    return img


SKILLS = [s00, s01, s02, s03, s04, s05, s06, s07, s08, s09, s10, s11, s12, s13, s14, s15,
          s16, s17, s18, s19, s20, s21, s22, s23, s24]


# ---------- soulstone traits (17) ----------

def ss_multicast():
    img, d = canvas()
    for off, col in ((-5, SKY_D), (0, SKY), (5, MINT)):
        gem(d, 16 + off, 16 - abs(off) * .4, 7, 15, col, PURPLE_D)
    return img


def ss_proj():
    img, d = canvas()
    for a in (-30, 0, 30):
        gem(d, 16 + a * .26, 15, 6, 14, MINT, SKY_D, tilt=a)
    return img


def ss_area():
    img, d = canvas()
    ring(d, 16, 16, 12, MINT, 2)
    ring(d, 16, 16, 6, SKY, 2)
    for dx, dy in ((-12, 0), (12, 0), (0, -12), (0, 12)):
        d.ellipse([15 + dx, 15 + dy, 17 + dx, 17 + dy], fill=WHITE)
    return img


def ss_haste():
    img, d = canvas()
    for y in (10, 18):
        d.polygon([(7, y + 5), (16, y - 3), (25, y + 5), (21, y + 5), (16, y), (11, y + 5)], fill=GOLD)
    return img


def ss_crit():
    img, d = canvas()
    ring(d, 16, 16, 11, CORAL, 2)
    d.line([(16, 2), (16, 30)], fill=WHITE, width=2)
    d.line([(2, 16), (30, 16)], fill=WHITE, width=2)
    d.ellipse([13, 13, 19, 19], fill=GOLD)
    return img


def ss_duration():
    img, d = canvas()
    d.polygon([(8, 4), (24, 4), (18, 15), (24, 28), (8, 28), (14, 15)], fill=SKY_D)
    d.polygon([(11, 6), (21, 6), (16, 14)], fill=GOLD)
    d.polygon([(11, 26), (21, 26), (16, 19)], fill=MINT)
    return img


def ss_burn():
    img, d = canvas()
    flame(d, 16, 18, 10, ORANGE, YELLOW)
    return img


def ss_shock():
    img, d = canvas()
    bolt(d, 12, 3, 1.65, SKY)
    return img


def ss_bleed():
    img, d = canvas()
    d.polygon([(16, 4), (24, 18), (20, 27), (12, 27), (8, 18)], fill=CORAL_D)
    d.ellipse([10, 15, 22, 27], fill=CORAL)
    d.ellipse([12, 18, 16, 23], fill=WHITE)
    return img


def ss_fortress():
    img = p_armor()
    d = ImageDraw.Draw(img)
    gem(d, 16, 16, 6, 9, MINT, MINT_D)
    return img


def ss_syn_proj():
    img = s16()
    ring(ImageDraw.Draw(img), 16, 16, 13, SKY, 1)
    return img


def ss_syn_blast():
    img = s20()
    ring(ImageDraw.Draw(img), 16, 16, 13, ORANGE, 1)
    return img


def ss_syn_melee():
    img, d = canvas()
    d.line([(6, 26), (25, 7)], fill=STEEL, width=4)
    d.line([(6, 7), (25, 26)], fill=CORAL, width=4)
    d.ellipse([12, 12, 20, 20], fill=GOLD)
    return img


def ss_syn_elem():
    img, d = canvas()
    gem(d, 16, 8, 6, 9, ORANGE, ORANGE_D)
    gem(d, 9, 21, 6, 9, SKY, SKY_D)
    gem(d, 23, 21, 6, 9, PURPLE, PURPLE_D)
    d.ellipse([13, 13, 19, 19], fill=WHITE)
    return img


def ss_dash_volt():
    img, d = canvas()
    for y in (10, 16, 22):
        d.line([(4, y), (13, y)], fill=SKY, width=2)
    bolt(d, 16, 4, 1.5, YELLOW)
    return img


def ss_dash_reload():
    img, d = canvas()
    d.arc([5, 5, 27, 27], 30, 310, fill=MINT, width=3)
    d.polygon([(24, 4), (29, 12), (20, 11)], fill=GOLD)
    bolt(d, 13, 9, .95, WHITE)
    return img


def ss_dash_wave():
    img, d = canvas()
    d.arc([4, 4, 28, 28], -65, 65, fill=MINT, width=3)
    d.arc([8, 8, 24, 24], -65, 65, fill=SKY, width=2)
    d.polygon([(5, 16), (15, 10), (15, 22)], fill=GOLD)
    return img


SOULSTONES = [
    ss_multicast, ss_proj, ss_area, ss_haste, ss_crit, ss_duration,
    ss_burn, ss_shock, ss_bleed, ss_fortress,
    ss_syn_proj, ss_syn_blast, ss_syn_melee, ss_syn_elem,
    ss_dash_volt, ss_dash_reload, ss_dash_wave
]


# ---------- core relics (6) & gear (7) ----------

def core_ricochet():
    img, d = canvas()
    d.line([(4, 24), (15, 9), (27, 21)], fill=SKY, width=3)
    gem(d, 15, 9, 7, 10, MINT, SKY_D)
    d.ellipse([24, 18, 29, 23], fill=GOLD)
    return img


def core_siege():
    img, d = canvas()
    d.polygon([(16, 3), (28, 10), (28, 22), (16, 29), (4, 22), (4, 10)], fill=MINT_D)
    d.polygon([(16, 6), (25, 11), (25, 21), (16, 26), (7, 21), (7, 11)], fill=MINT)
    d.rectangle([13, 10, 19, 22], fill=INK)
    d.rectangle([10, 13, 22, 19], fill=GOLD)
    return img


def core_elemental():
    img, d = canvas()
    flame(d, 12, 17, 8, ORANGE, YELLOW)
    gem(d, 21, 15, 8, 14, SKY, PURPLE_D, tilt=18)
    return img


def core_bloodstone():
    img, d = canvas()
    gem(d, 16, 16, 14, 22, CORAL, CORAL_D)
    d.ellipse([13, 12, 19, 18], fill=GOLD)
    return img


def core_singularity():
    img, d = canvas()
    ring(d, 16, 16, 12, PURPLE, 2)
    d.ellipse([8, 8, 24, 24], fill=PURPLE_D)
    d.ellipse([11, 11, 21, 21], fill=INK)
    d.ellipse([14, 14, 18, 18], fill=WHITE)
    return img


def core_midas():
    img, d = canvas()
    gem(d, 16, 15, 14, 20, GOLD, GOLD_D)
    gem(d, 8, 21, 6, 10, YELLOW, GOLD_D, tilt=-25)
    gem(d, 24, 21, 6, 10, YELLOW, GOLD_D, tilt=25)
    return img


CORES = [core_ricochet, core_siege, core_elemental, core_bloodstone, core_singularity, core_midas]


def g_basic():
    img, d = canvas()
    d.line([(8, 24), (23, 9)], fill=BROWN, width=3)
    d.polygon([(16, 5), (27, 10), (24, 14), (15, 9)], fill=STEEL)
    return img


def g_medal():
    img, d = canvas()
    d.polygon([(11, 4), (16, 13), (21, 4)], fill=CORAL)
    d.ellipse([7, 11, 25, 29], fill=GOLD)
    d.ellipse([10, 14, 22, 26], fill=YELLOW)
    gem(d, 16, 20, 6, 8, MINT, MINT_D)
    return img


GEARS = [g_basic, p_armor, p_lantern, p_boots, p_gears, s15, g_medal]


def heal():
    img, d = canvas()
    d.rectangle([4, 10, 28, 27], fill=CORAL)
    d.rectangle([4, 10, 28, 14], fill=CORAL_D)
    d.rectangle([12, 6, 20, 10], fill=STEEL_D)
    d.rectangle([14, 16, 18, 25], fill=WHITE); d.rectangle([11, 19, 21, 22], fill=WHITE)
    return img


def main():
    os.makedirs(OUT, exist_ok=True)
    for key, draw in WEAPONS.items():
        finish(draw(False), f"weapon_{key}")
        finish(draw(True), f"evolved_{key}", outline=(70, 40, 10, 255), sparkle=True)
    for key, draw in PASSIVES.items():
        finish(draw(), f"passive_{key}")
    for i, draw in enumerate(SKILLS):
        finish(draw(), f"skill_{i:02d}", sparkle=i >= 16)
    for i, draw in enumerate(SOULSTONES):
        finish(draw(), f"soulstone_{i:02d}")
    for i, draw in enumerate(CORES):
        finish(draw(), f"core_{i}", outline=(55, 35, 75, 255), sparkle=True)
    for i, draw in enumerate(GEARS):
        finish(draw(), f"gear_{i}")
    finish(heal(), "heal")
    print("icons written to", OUT)


if __name__ == "__main__":
    main()
