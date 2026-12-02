"""
Small symbols for the interface (what an NPC offers, shown over its head and on the maps), modelled
low-poly like everything else and rendered from the front to transparent PNGs.

    blender -b --factory-startup -P art/blender/icons.py -- [icon ...]

Writes client/Assets/Madlands/Art/Icons/<Name>.png (ArtImporter sets them up as interface textures).
"""

import math
import os
import random
import sys

import bpy
import numpy as np
from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

import items  # noqa: E402
import lowpoly as lp  # noqa: E402

SIZE = 128
# A dark rim around every icon, so it reads over bright grass and sky when drawn small.
OUTLINE = (0.07, 0.05, 0.03)
OUTLINE_PX = 4
OUT_DIR = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..",
                                        "client", "Assets", "Madlands", "Art", "Icons"))


def goods():
    """General goods: a full sack tied at the neck."""
    mb = lp.MeshBuilder("IconGoods")
    canvas = lp.material("Canvas", "#d8c08a")
    rope = lp.material("Rope", "#7a5230")
    rng = random.Random(7)
    pts = []
    for _ in range(40):
        theta = rng.uniform(0, 2 * math.pi)
        z = rng.uniform(-1, 1)
        r = math.sqrt(1 - z * z)
        pts.append((0.42 * r * math.cos(theta), 0.42 * r * math.sin(theta), 0.4 + 0.36 * z))
    mb.hull(pts, canvas)
    mb.frustum((0, 0, 0.72), (0, 0, 0.84), 0.14, 0.1, canvas, sides=7)
    mb.frustum((0, 0, 0.8), (0, 0, 0.86), 0.12, 0.12, rope, sides=7)
    # The open top flares out.
    mb.frustum((0, 0, 0.86), (0, 0, 1.0), 0.1, 0.2, canvas, sides=7, cap_a=False)
    # A few coins in front: this is where you buy and sell.
    gold = lp.material("Gold", "#f0c040")
    for x, z in ((-0.3, 0.06), (-0.12, 0.05), (-0.22, 0.15)):
        mb.frustum((x, -0.4, z), (x, -0.43, z), 0.1, 0.1, gold, sides=10)
    return [mb.finish()]


def inn():
    """The inn: a wooden tankard, banded with iron, foaming over."""
    mb = lp.MeshBuilder("IconInn")
    wood = lp.material("Wood", "#9a6a3a")
    band = lp.material("Metal", "#6e737b")
    foam = lp.material("Foam", "#f6f0dc")
    mb.frustum((0, 0, 0), (0, 0, 0.8), 0.32, 0.3, wood, sides=10)
    for z in (0.12, 0.66):
        mb.frustum((0, 0, z), (0, 0, z + 0.07), 0.335, 0.33, band, sides=10)
    # Handle on the right: three bars bent around.
    mb.box((0.38, 0, 0.62), (0.16, 0.08, 0.08), wood)
    mb.box((0.46, 0, 0.4), (0.08, 0.08, 0.5), wood)
    mb.box((0.38, 0, 0.18), (0.16, 0.08, 0.08), wood)
    rng = random.Random(3)
    for x, z, r in ((-0.14, 0.86, 0.17), (0.12, 0.88, 0.16), (0.0, 0.94, 0.18), (0.22, 0.8, 0.12), (-0.26, 0.8, 0.11)):
        mb.sphere((x, rng.uniform(-0.05, 0.05), z), r, foam, segments=7, rings=5)
    return [mb.finish()]


def weapons():
    """The weaponsmith: two broad swords crossed over a round shield."""
    shield = items.buckler()
    shield.rotation_euler = (0, 0, math.radians(-90))  # its face (+X) toward the camera (-Y)
    shield.scale = (1.5, 1.5, 1.5)
    shield.location = (0, 0.25, -0.15)
    objects = [shield]
    for angle in (-42, 42):
        sword = items.shortsword()
        sword.scale = (2.0, 2.0, 1.0)
        rotation = Matrix.Rotation(math.radians(angle), 4, "Y")
        sword.rotation_euler = rotation.to_euler()
        # Cross the blades at their middle, not at the grips.
        sword.location = -(rotation @ Vector((0, 0, 0.36)))
        objects.append(sword)
    return objects


# (builder, camera yaw, camera pitch): yaw 0 looks at the front (-Y side).
ICONS = {
    "IconGoods": (goods, 20.0, 12.0),
    "IconInn": (inn, 18.0, 14.0),
    "IconWeapons": (weapons, 0.0, 0.0),
}


def home_stone():
    """A smooth slate stone with a bright little house rune."""
    mb = lp.MeshBuilder("HomeStone")
    stone = lp.material("HomeStoneSlate", "#697d87")
    rune = lp.material("HomeStoneRune", "#8de3d2")
    mb.sphere((0, 0, 0.48), (0.34, 0.16, 0.43), stone, segments=12, rings=9)
    # Face the rune towards the camera; its roof and doorway remain readable in a small slot.
    mb.box((-0.11, -0.165, 0.59), (0.24, 0.025, 0.045), rune, rotation=(0, -0.72, 0))
    mb.box((0.11, -0.165, 0.59), (0.24, 0.025, 0.045), rune, rotation=(0, 0.72, 0))
    mb.box((-0.14, -0.165, 0.42), (0.045, 0.025, 0.25), rune)
    mb.box((0.14, -0.165, 0.42), (0.045, 0.025, 0.25), rune)
    mb.box((0, -0.165, 0.30), (0.32, 0.025, 0.045), rune)
    mb.box((0, -0.17, 0.39), (0.055, 0.025, 0.16), rune)
    return [mb.finish()]


ICONS["ItemIcon6001"] = (home_stone, 0.0, 0.0)


def held_item(builder, shield=False):
    """Render the same model the character holds, tilted to fill a square inventory slot."""
    obj = builder()
    if shield:
        obj.rotation_euler = (0, 0, math.radians(-90))
    else:
        obj.rotation_euler = (0, math.radians(-35), 0)
    return [obj]


for name, builder, shield in (
    ("Shortsword", items.shortsword, False), ("Staff", items.staff, False),
    ("Cudgel", items.cudgel, False), ("Hatchet", items.hatchet, False),
    ("Cutlass", items.cutlass, False), ("Buckler", items.buckler, True),
    ("CrystalRod", items.crystal_rod, False), ("OrnateMace", items.ornate_mace, False),
    ("GreatAxe", items.great_axe, False), ("Cleaver", items.cleaver, False),
    ("KnightShield", items.knight_shield, True), ("WardenShield", items.warden_shield, True),
):
    ICONS["Item" + name] = (lambda builder=builder, shield=shield: held_item(builder, shield), 0.0, 0.0)


def potion(color, shape):
    """Opaque, faceted glass keeps the liquid readable even in a small inventory slot."""
    mb = lp.MeshBuilder("Potion")
    liquid = lp.material("PotionGlass", color)
    highlight = lp.material("BottleHighlight", "#c4e5df")
    cork = lp.material("Cork", "#ad8050")
    band = lp.material("BottleBand", "#55412d")
    if shape == "round":
        mb.sphere((0, 0, 0.40), (0.29, 0.20, 0.32), liquid, segments=10, rings=7)
        mb.frustum((0, 0, 0.63), (0, 0, 0.78), 0.12, 0.10, liquid, sides=8)
    elif shape == "square":
        mb.box((0, 0, 0.38), (0.48, 0.28, 0.52), liquid, top=(0.82, 0.82))
        mb.frustum((0, 0, 0.62), (0, 0, 0.78), 0.12, 0.10, liquid, sides=8)
    else:
        mb.frustum((0, 0, 0.09), (0, 0, 0.16), 0.17, 0.24, liquid, sides=8, squash=(1, 0.72))
        mb.frustum((0, 0, 0.16), (0, 0, 0.60), 0.24, 0.17, liquid, sides=8, squash=(1, 0.72))
        mb.frustum((0, 0, 0.60), (0, 0, 0.78), 0.10, 0.09, liquid, sides=8)
    mb.frustum((0, 0, 0.76), (0, 0, 0.80), 0.13, 0.13, band, sides=8)
    mb.frustum((0, 0, 0.80), (0, 0, 0.91), 0.085, 0.095, cork, sides=8)
    # A glint reads as glass at small sizes.
    mb.box((-0.12, -0.205, 0.45), (0.04, 0.02, 0.22), highlight, rotation=(0, -0.12, 0))
    return [mb.finish()]


def bread():
    mb = lp.MeshBuilder("Bread")
    crust = lp.material("Crust", "#bd7736")
    cut = lp.material("BreadCuts", "#f2cc82")
    mb.sphere((0, 0, 0.34), (0.38, 0.23, 0.24), crust, segments=10, rings=7)
    for x in (-0.18, 0, 0.18):
        mb.box((x, -0.205, 0.45), (0.055, 0.025, 0.15), cut, rotation=(0, 0.35, 0))
    return [mb.finish()]


def bowl():
    mb = lp.MeshBuilder("Stew")
    wood = lp.material("Bowl", "#855332")
    rim = lp.material("BowlRim", "#bc8a52")
    stew = lp.material("Stew", "#c98236")
    herb = lp.material("Herb", "#82a24a")
    mb.frustum((0, 0, 0.10), (0, 0, 0.52), 0.18, 0.38, wood, sides=10)
    mb.frustum((0, 0, 0.50), (0, 0, 0.55), 0.39, 0.39, rim, sides=10)
    mb.frustum((0, 0, 0.55), (0, 0, 0.56), 0.34, 0.34, stew, sides=10)
    for x, y in ((-0.14, -0.05), (0.08, -0.12), (0.03, 0.12)):
        mb.sphere((x, y, 0.57), 0.055, herb, segments=5, rings=3)
    return [mb.finish()]


def mushroom():
    mb = lp.MeshBuilder("Glowcap")
    stem = lp.material("MushroomStem", "#ded8bd")
    cap = lp.material("MushroomCap", "#85b8ae")
    spots = lp.material("MushroomSpots", "#d7f3ca")
    mb.frustum((0, 0, 0.05), (0, 0, 0.50), 0.13, 0.10, stem, sides=8)
    mb.sphere((0, 0, 0.53), (0.38, 0.27, 0.20), cap, segments=10, rings=6)
    for x, z in ((-0.18, 0.57), (0.08, 0.62), (0.23, 0.53)):
        mb.sphere((x, -0.22, z), (0.07, 0.03, 0.05), spots, segments=6, rings=4)
    return [mb.finish()]


def moonshard():
    mb = lp.MeshBuilder("Moonshard")
    dark = lp.material("ShardDark", "#426a96")
    light = lp.material("ShardLight", "#a6e7f0")
    mb.hull([(-0.26, 0, 0.27), (0.20, 0, 0.23), (0.13, 0, 0.74), (-0.02, 0, 0.98),
             (0, -0.18, 0.45), (0, 0.18, 0.45)], dark)
    mb.hull([(-0.26, -0.01, 0.27), (0, -0.18, 0.45), (-0.02, -0.01, 0.98)], light)
    return [mb.finish()]


def fang(charm=False, broken=False):
    """A curved ivory tooth; a cord and smaller beads make the quest charm distinct."""
    mb = lp.MeshBuilder("Fang")
    ivory = lp.material("Ivory", "#ead9aa")
    shade = lp.material("ToothBase", "#a8946b")
    cord = lp.material("Cord", "#705038")
    path = [((-0.17, 0, 0.16), 0.14), ((-0.19, 0, 0.34), 0.13), ((-0.12, 0, 0.54), 0.10)]
    if broken:
        path.append(((0.01, 0, 0.68), 0.055))
    else:
        path.extend([((0.03, 0, 0.72), 0.06), ((0.20, 0, 0.83), 0.008)])
    mb.tube(path, ivory, sides=8)
    mb.frustum((-0.17, 0, 0.16), (-0.19, 0, 0.25), 0.14, 0.14, shade, sides=8)
    if charm:
        mb.tube([((-0.25, 0.02, 0.22), 0.025), ((-0.36, 0.02, 0.42), 0.025),
                 ((-0.30, 0.02, 0.69), 0.025), ((0, 0.02, 0.88), 0.025),
                 ((0.28, 0.02, 0.69), 0.025)], cord, sides=6)
        for x, z in ((-0.33, 0.52), (-0.22, 0.75), (0.15, 0.78)):
            mb.sphere((x, -0.02, z), 0.055, ivory, segments=6, rings=4)
    return [mb.finish()]


def coin():
    mb = lp.MeshBuilder("Coin")
    edge = lp.material("CoinEdge", "#987032")
    gold = lp.material("CoinFace", "#e2b657")
    shine = lp.material("CoinMark", "#f4db91")
    mb.frustum((0, 0.04, 0.48), (0, -0.04, 0.48), 0.37, 0.37, edge, sides=12)
    mb.frustum((0, -0.045, 0.48), (0, -0.055, 0.48), 0.31, 0.31, gold, sides=12)
    mb.box((0, -0.065, 0.48), (0.07, 0.02, 0.37), shine)
    mb.box((0, -0.07, 0.48), (0.32, 0.02, 0.06), shine)
    return [mb.finish()]


def fishing_net():
    mb = lp.MeshBuilder("FishingNet")
    rope = lp.material("NetRope", "#c5ad75")
    dark = lp.material("NetEdge", "#796744")
    # A torn diamond mesh, with a heavier rope along the top.
    mb.tube([((-0.38, 0, 0.78), 0.035), ((0.0, 0, 0.88), 0.035), ((0.38, 0, 0.78), 0.035)], dark, sides=5)
    for x in (-0.30, -0.15, 0, 0.15, 0.30):
        end = max(0.16, 0.32 - abs(x) * 0.45)
        mb.tube([((x, 0, 0.80), 0.018), ((x + 0.07, 0, 0.48), 0.018), ((x, 0, end), 0.018)], rope, sides=5)
    for z in (0.64, 0.49, 0.34):
        width = 0.35 * (z - 0.1) / 0.7
        mb.tube([((-width, -0.01, z), 0.018), ((0, -0.01, z - 0.05), 0.018), ((width, -0.01, z), 0.018)], rope, sides=5)
    for x in (-0.3, 0.0, 0.3):
        mb.sphere((x, 0, 0.82), 0.055, lp.material("NetFloat", "#d8b98a"), segments=6, rings=4)
    return [mb.finish()]


def pearl():
    mb = lp.MeshBuilder("SingingPearl")
    shell = lp.material("Shell", "#768fa8")
    pearl_mat = lp.material("Pearl", "#f4e8db")
    glint = lp.material("PearlGlint", "#ffffff")
    mb.sphere((0, 0.06, 0.30), (0.36, 0.15, 0.19), shell, segments=10, rings=6)
    mb.sphere((0, -0.05, 0.47), 0.23, pearl_mat, segments=10, rings=7)
    mb.sphere((-0.08, -0.25, 0.57), 0.045, glint, segments=6, rings=4)
    return [mb.finish()]


def venom_sac():
    mb = lp.MeshBuilder("VenomSac")
    sac = lp.material("Venom", "#a4bd59")
    dark = lp.material("VenomDark", "#5a773c")
    shine = lp.material("VenomGlint", "#e5e9a1")
    mb.sphere((0, 0, 0.42), (0.29, 0.20, 0.36), sac, segments=9, rings=7)
    mb.frustum((0, 0, 0.70), (0, 0, 0.85), 0.10, 0.045, dark, sides=7)
    mb.sphere((-0.12, -0.18, 0.50), (0.055, 0.03, 0.11), shine, segments=6, rings=4)
    return [mb.finish()]


def pickaxe():
    mb = lp.MeshBuilder("Pickaxe")
    wood = lp.material("PickWood", "#98683c")
    steel = lp.material("PickSteel", "#aab3bc")
    dark = lp.material("PickBinding", "#594637")
    mb.tube([((-0.23, 0, 0.10), 0.045), ((0.12, 0, 0.74), 0.045)], wood, sides=7)
    mb.tube([((0.08, 0, 0.68), 0.065), ((0.15, 0, 0.80), 0.065)], dark, sides=7)
    mb.hull([(-0.30, 0, 0.69), (-0.12, 0, 0.84), (0.12, -0.06, 0.82),
             (0.12, 0.06, 0.82), (0.42, 0, 0.72), (0.29, 0, 0.87), (0.10, 0, 0.91)], steel)
    return [mb.finish()]


def shard_core():
    mb = lp.MeshBuilder("ShardCore")
    dark = lp.material("CoreOuter", "#55638f")
    light = lp.material("CoreLight", "#ade8e7")
    gold = lp.material("CoreBands", "#c9a352")
    mb.sphere((0, 0, 0.46), (0.30, 0.20, 0.32), dark, segments=8, rings=5)
    mb.sphere((0, -0.17, 0.46), (0.19, 0.07, 0.21), light, segments=8, rings=5)
    for z in (0.21, 0.72):
        mb.frustum((0, 0, z - 0.035), (0, 0, z + 0.035), 0.23, 0.23, gold, sides=8)
    return [mb.finish()]


def smoked_eel():
    mb = lp.MeshBuilder("SmokedEel")
    fish = lp.material("SmokedFish", "#b77843")
    dark = lp.material("FishFins", "#6f4935")
    eye = lp.material("FishEye", "#efdc9b")
    mb.tube([((-0.30, 0, 0.22), 0.09), ((-0.12, 0, 0.28), 0.15),
             ((0.12, 0, 0.46), 0.14), ((0.20, 0, 0.67), 0.10), ((0.14, 0, 0.78), 0.06)], fish, sides=8)
    mb.hull([(-0.31, 0, 0.22), (-0.46, 0, 0.34), (-0.43, 0, 0.12), (-0.27, 0.04, 0.22)], dark)
    mb.sphere((0.17, -0.09, 0.68), 0.035, eye, segments=6, rings=4)
    return [mb.finish()]


for icon, color, shape in (
    (4002, "#70b8cf", "tall"), (4003, "#dc4d46", "round"),
    (4004, "#498cdb", "round"), (4008, "#df9c3d", "square"),
    (4009, "#a66cdc", "square"), (4010, "#7aa857", "tall"),
    (4011, "#62bac6", "square"),
):
    ICONS["ItemIcon" + str(icon)] = (lambda color=color, shape=shape: potion(color, shape), 0.0, 0.0)

ICONS.update({
    "ItemIcon4001": (bread, 0.0, 0.0),
    "ItemIcon4005": (bowl, 0.0, 25.0),
    "ItemIcon4006": (inn, 18.0, 14.0),
    "ItemIcon3002": (moonshard, 0.0, 0.0),
    "ItemIcon3009": (mushroom, 0.0, 0.0),
    "ItemIcon2002": (lambda: fang(broken=True), 0.0, 0.0),
    "ItemIcon2004": (coin, 0.0, 0.0),
    "ItemIcon3001": (lambda: fang(charm=True), 0.0, 0.0),
    "ItemIcon3003": (fang, 0.0, 0.0),
    "ItemIcon3004": (fishing_net, 0.0, 0.0),
    "ItemIcon3005": (pearl, 0.0, 0.0),
    "ItemIcon3006": (venom_sac, 0.0, 0.0),
    "ItemIcon3007": (pickaxe, 0.0, 0.0),
    "ItemIcon3008": (shard_core, 0.0, 0.0),
    "ItemIcon4007": (smoked_eel, 0.0, 0.0),
})


class Sketch:
    """Flat shapes facing the camera (x right, z up), stacked in layers: the ability icons are drawn with these."""

    def __init__(self, mb):
        self.mb = mb

    def poly(self, points, mat, layer=0):
        self.mb.add([(x, -0.02 * layer, z) for x, z in points], [tuple(range(len(points)))], mat, double_sided=True)

    def line(self, a, b, width, mat, layer=1):
        dx, dz = b[0] - a[0], b[1] - a[1]
        length = math.hypot(dx, dz)
        sx, sz = -dz / length * width / 2, dx / length * width / 2
        self.poly([(a[0] + sx, a[1] + sz), (a[0] - sx, a[1] - sz),
                   (b[0] - sx, b[1] - sz), (b[0] + sx, b[1] + sz)], mat, layer)

    def radial(self, cx, cz, outer, inner, points, mat, layer=0):
        self.poly([(cx + math.sin(math.pi * i / points) * (outer if i % 2 == 0 else inner),
                    cz + math.cos(math.pi * i / points) * (outer if i % 2 == 0 else inner))
                   for i in range(points * 2)], mat, layer)

    def ring(self, cx, cz, radius, mat, width=0.045, count=20, layer=0):
        for i in range(count):
            a, b = i * 2 * math.pi / count, (i + 1) * 2 * math.pi / count
            self.line((cx + math.sin(a) * radius, cz + math.cos(a) * radius),
                      (cx + math.sin(b) * radius, cz + math.cos(b) * radius), width, mat, layer)

    def ellipse(self, cx, cz, rx, rz, mat, layer=0, steps=24):
        self.poly([(cx + math.cos(2 * math.pi * i / steps) * rx, cz + math.sin(2 * math.pi * i / steps) * rz)
                   for i in range(steps)], mat, layer)

    def circle(self, cx, cz, r, mat, layer=0, steps=24):
        self.ellipse(cx, cz, r, r, mat, layer, steps)

    def arc(self, cx, cz, outer, inner, a0, a1, mat, layer=0, steps=14):
        """A curved band between two radii, from angle a0 to a1 (degrees, counterclockwise from +x)."""
        angles = [math.radians(a0 + (a1 - a0) * i / steps) for i in range(steps + 1)]
        self.poly([(cx + math.cos(a) * outer, cz + math.sin(a) * outer) for a in angles]
                  + [(cx + math.cos(a) * inner, cz + math.sin(a) * inner) for a in reversed(angles)], mat, layer)

    def drop(self, cx, cz, r, mat, layer=0):
        """A drop with its point up, its round end of radius r centered at (cx, cz)."""
        points = [(cx, cz + r * 2.0)]
        for i in range(17):
            a = math.radians(40 - 260 * i / 16)
            points.append((cx + math.cos(a) * r, cz + math.sin(a) * r))
        self.poly(points, mat, layer)

    def rotated(self, cx, cz, w, h, angle, mat, layer=0):
        """A w x h rectangle centered at (cx, cz), turned by angle degrees."""
        a = math.radians(angle)
        ca, sa = math.cos(a), math.sin(a)
        corners = [(-w / 2, -h / 2), (w / 2, -h / 2), (w / 2, h / 2), (-w / 2, h / 2)]
        self.poly([(cx + x * ca - z * sa, cz + x * sa + z * ca) for x, z in corners], mat, layer)


def spell_icon(icon):
    """Small, deliberately distinct silhouettes for the player abilities, facing the camera."""
    mb = lp.MeshBuilder("SpellIcon")
    steel = lp.material("IconSteel", "#dce8ec")
    steel_dark = lp.material("IconSteelDark", "#8eabc4")
    gold = lp.material("IconGold", "#f4c95b")
    red = lp.material("IconRed", "#e75c4f")
    blue = lp.material("IconBlue", "#87d7f4")
    violet = lp.material("IconViolet", "#c6a3f5")
    green = lp.material("IconGreen", "#92d36e")
    brown = lp.material("IconBrown", "#99643c")

    sk = Sketch(mb)
    poly, line, radial, ring = sk.poly, sk.line, sk.radial, sk.ring

    def sword():
        poly([(-0.23, 0.23), (0.17, 0.76), (0.32, 0.89), (0.29, 0.68), (-0.12, 0.14)], steel)
        line((-0.20, 0.21), (0.28, 0.82), 0.025, steel_dark, 1)
        line((-0.28, 0.12), (-0.06, 0.27), 0.065, gold, 2)
        line((-0.33, -0.04), (-0.19, 0.17), 0.075, brown, 2)

    def crystal(mat, x=0, z=0.42, scale=1, layer=0):
        poly([(x, z + 0.42 * scale), (x + 0.22 * scale, z + 0.09 * scale),
              (x + 0.13 * scale, z - 0.29 * scale), (x - 0.13 * scale, z - 0.29 * scale),
              (x - 0.22 * scale, z + 0.09 * scale)], mat, layer)
        poly([(x, z + 0.42 * scale), (x, z - 0.29 * scale), (x - 0.22 * scale, z + 0.09 * scale)], steel, layer + 1)

    def leaf():
        poly([(0, 0.02), (-0.29, 0.26), (-0.31, 0.52), (0, 0.89), (0.31, 0.52), (0.29, 0.26)], green)
        line((0, 0.05), (0, 0.79), 0.04, gold)
        for z in (0.30, 0.49):
            line((0, z), (-0.20, z + 0.14), 0.025, gold)
            line((0, z), (0.20, z + 0.14), 0.025, gold)

    def shield():
        poly([(-0.34, 0.82), (0.34, 0.82), (0.31, 0.35), (0, 0.04), (-0.31, 0.35)], gold)
        poly([(-0.25, 0.73), (0.25, 0.73), (0.22, 0.39), (0, 0.16), (-0.22, 0.39)], blue, 1)

    def bolt(mat, layer=0):
        poly([(0.04, 0.89), (-0.27, 0.43), (-0.07, 0.43), (-0.15, 0.06),
              (0.29, 0.57), (0.08, 0.57), (0.20, 0.89)], mat, layer)

    if icon in (1, 100):
        sword()
        if icon == 100: radial(0.22, 0.72, 0.24, 0.07, 6, gold, 2)
    elif icon in (101, 102):
        for k in range(3):
            x = -0.24 + k * 0.22
            poly([(x - 0.08, 0.78), (x + 0.05, 0.85), (x + 0.12, 0.30), (x + 0.04, 0.08)], red if icon == 101 else steel)
        if icon == 102: line((-0.30, 0.22), (0.32, 0.22), 0.065, gold, 2)
    elif icon == 103:
        poly([(-0.35, 0.22), (-0.26, 0.65), (0.18, 0.70), (0.37, 0.85), (0.29, 0.35), (-0.15, 0.35)], gold)
        line((-0.21, 0.34), (-0.25, 0.13), 0.08, brown, 2)
        for x in (0.40, 0.49): line((x, 0.40), (x + 0.04, 0.65), 0.025, steel)
    elif icon == 104:
        bolt(gold)
        for x in (-0.32, 0.32): line((x, 0.18), (x * 1.35, 0.06), 0.05, steel)
    elif icon in (200, 201, 202, 204):
        if icon == 202:
            radial(0, 0.43, 0.46, 0.13, 8, blue)
            crystal(steel, scale=0.50, layer=1)
        elif icon == 204:
            poly([(-0.32, 0.12), (-0.40, 0.38), (-0.24, 0.71), (-0.12, 0.48),
                  (0.05, 0.93), (0.28, 0.59), (0.35, 0.27), (0.19, 0.10)], red)
            crystal(gold, z=0.36, scale=0.65, layer=1)
        else:
            crystal(violet if icon == 200 else blue)
            if icon == 200:
                line((-0.42, 0.19), (-0.23, 0.34), 0.04, violet)
                line((-0.40, 0.36), (-0.27, 0.46), 0.03, steel)
            else:
                for a in range(0, 360, 60):
                    t = math.radians(a)
                    line((0, 0.43), (math.cos(t) * 0.44, 0.43 + math.sin(t) * 0.44), 0.03, steel, 2)
    elif icon == 203:
        radial(0, 0.44, 0.45, 0.19, 8, violet)
        bolt(gold, layer=1)
    elif icon == 205:
        ring(0, 0.44, 0.31, violet, 0.05)
        poly([(-0.34, 0.44), (-0.20, 0.60), (0, 0.67), (0.20, 0.60), (0.34, 0.44),
              (0.20, 0.30), (0, 0.23), (-0.20, 0.30)], steel, 1)
        radial(0, 0.44, 0.13, 0.08, 8, violet, 2)
    elif icon in (300, 301, 303, 304):
        if icon == 303: shield()
        elif icon == 304:
            ring(0, 0.46, 0.37, gold, 0.06)
            radial(0, 0.46, 0.30, 0.11, 8, steel, 1)
        elif icon == 301:
            radial(0, 0.45, 0.42, 0.14, 6, gold)
            bolt(steel, layer=1)
        else:
            radial(0, 0.45, 0.43, 0.17, 8, gold)
            line((-0.18, 0.45), (0.18, 0.45), 0.12, steel, 2)
            line((0, 0.27), (0, 0.63), 0.12, steel, 2)
    elif icon in (302, 305):
        leaf()
        if icon == 302:
            line((-0.34, 0.19), (-0.14, 0.19), 0.06, steel, 2)
            line((-0.24, 0.09), (-0.24, 0.29), 0.06, steel, 2)
        else:
            radial(0.16, 0.25, 0.16, 0.13, 8, red, 2)
    return [mb.finish()]


for spell_id in (1, 100, 101, 102, 103, 104, 200, 201, 202, 203, 204, 205, 300, 301, 302, 303, 304, 305):
    ICONS["SpellIcon" + str(spell_id)] = (lambda spell_id=spell_id: spell_icon(spell_id), 0.0, 0.0)


def ability_icon(icon):
    """The abilities of levels 8 to 20 and the Warlock's: the same flat, outlined style as spell_icon."""
    mb = lp.MeshBuilder("AbilityIcon")
    sk = Sketch(mb)
    steel = lp.material("IconSteel", "#dce8ec")
    steel_dark = lp.material("IconSteelDark", "#8eabc4")
    gold = lp.material("IconGold", "#f4c95b")
    red = lp.material("IconRed", "#e75c4f")
    blue = lp.material("IconBlue", "#87d7f4")
    violet = lp.material("IconViolet", "#c6a3f5")
    green = lp.material("IconGreen", "#92d36e")
    brown = lp.material("IconBrown", "#99643c")
    teal = lp.material("IconTeal", "#5fd8c4")
    ash = lp.material("IconAsh", "#6f6878")
    night = lp.material("IconNight", "#3b2d52")

    def crystal(mat, x=0.0, z=0.42, scale=1.0, layer=0, tilt=0.0):
        t = math.radians(tilt)
        pts = [(0, 0.42), (0.22, 0.09), (0.13, -0.29), (-0.13, -0.29), (-0.22, 0.09)]
        turn = lambda px, pz: (x + (px * math.cos(t) - pz * math.sin(t)) * scale, z + (px * math.sin(t) + pz * math.cos(t)) * scale)
        sk.poly([turn(*p) for p in pts], mat, layer)
        sk.poly([turn(0, 0.42), turn(0, -0.29), turn(-0.22, 0.09)], steel, layer + 1)

    def sword(x0, z0, x1, z1, layer=0, width=0.09):
        sk.line((x0, z0), (x1, z1), width, steel, layer)
        dx, dz = x1 - x0, z1 - z0
        n = math.hypot(dx, dz)
        ux, uz = dx / n, dz / n
        gx, gz = x0 + ux * 0.13, z0 + uz * 0.13
        sk.line((gx - uz * 0.11, gz + ux * 0.11), (gx + uz * 0.11, gz - ux * 0.11), 0.05, gold, layer + 1)
        sk.line((x0, z0), (gx, gz), 0.06, brown, layer + 1)

    def flame(cx, cz, scale, mat, layer=0):
        pts = [(-0.32, 0.12), (-0.40, 0.38), (-0.24, 0.71), (-0.12, 0.48), (0.05, 0.93), (0.28, 0.59), (0.35, 0.27), (0.19, 0.10)]
        sk.poly([(cx + x * scale, cz + (z - 0.45) * scale) for x, z in pts], mat, layer)

    def face(cx, cz, mat, eyes, layer=0, mouth=None):
        sk.ellipse(cx, cz, 0.27, 0.33, mat, layer)
        for ex in (-0.1, 0.1):
            sk.ellipse(cx + ex, cz + 0.07, 0.065, 0.085, eyes, layer + 1)
        if mouth: sk.ellipse(cx, cz - 0.15, 0.07, 0.1, mouth, layer + 1)

    def plus(cx, cz, size, mat, layer=2, width=0.07):
        sk.line((cx - size, cz), (cx + size, cz), width, mat, layer)
        sk.line((cx, cz - size), (cx, cz + size), width, mat, layer)

    # ------------------------------------------------------------------ Warrior
    if icon == 110:    # Cleave: a broad sweep with an axe through it
        sk.arc(0, 0.12, 0.62, 0.47, 28, 152, steel)
        sk.arc(0, 0.12, 0.47, 0.42, 36, 144, steel_dark, 1)
        sk.line((-0.06, 0.02), (0.14, 0.78), 0.08, brown, 2)
        sk.poly([(0.10, 0.62), (0.36, 0.78), (0.40, 0.55), (0.32, 0.40), (0.06, 0.48)], steel, 3)
    elif icon == 111:  # Pummel: a mailed fist cracking a spell
        sk.radial(0.18, 0.62, 0.30, 0.12, 6, violet)
        sk.line((0.02, 0.86), (0.30, 0.40), 0.05, steel, 1)
        sk.poly([(-0.40, 0.10), (0.04, 0.10), (0.08, 0.30), (0.04, 0.46), (-0.38, 0.46), (-0.44, 0.28)], steel, 2)
        for k in range(4):
            sk.circle(-0.33 + k * 0.11, 0.46, 0.065, steel, 2, steps=12)
            sk.line((-0.33 + k * 0.11, 0.42), (-0.33 + k * 0.11, 0.26), 0.025, steel_dark, 3)
        sk.poly([(-0.44, 0.30), (-0.18, 0.22), (-0.10, 0.28), (-0.40, 0.40)], steel_dark, 3)
        sk.rotated(-0.18, 0.02, 0.34, 0.16, 0, brown, 2)
    elif icon == 112:  # Second Wind: wind round a red cross
        sk.arc(0, 0.45, 0.44, 0.36, 70, 330, blue)
        sk.arc(0, 0.45, 0.30, 0.23, -60, 200, steel, 1)
        plus(0, 0.45, 0.14, red, 2, 0.1)
    elif icon == 113:  # Crushing Blow: a heavy maul coming down
        sk.line((-0.36, 0.04), (0.10, 0.60), 0.09, brown)
        sk.rotated(0.14, 0.64, 0.56, 0.30, -40, steel, 1)
        sk.rotated(0.14, 0.64, 0.56, 0.07, -40, steel_dark, 2)
        for a in (-10, 20, 50):
            r = math.radians(a)
            sk.line((0.14 + math.cos(r) * 0.40, 0.64 + math.sin(r) * 0.40 - 0.30), (0.14 + math.cos(r) * 0.52, 0.64 + math.sin(r) * 0.52 - 0.30), 0.05, gold)
    elif icon == 114:  # Intimidating Roar: a fanged mouth and waves of sound
        sk.ellipse(-0.18, 0.45, 0.22, 0.30, red)
        for x0 in (-0.30, -0.18, -0.06):
            sk.poly([(x0 - 0.05, 0.70), (x0 + 0.05, 0.70), (x0, 0.56)], steel, 1)
            sk.poly([(x0 - 0.05, 0.20), (x0 + 0.05, 0.20), (x0, 0.34)], steel, 1)
        for r in (0.38, 0.52, 0.66):
            sk.arc(-0.18, 0.45, r, r - 0.06, -40, 40, gold, 1)
    elif icon == 115:  # Berserker Fury: crossed blades over a red burst
        sk.radial(0, 0.45, 0.48, 0.24, 9, red)
        sword(-0.30, 0.10, 0.30, 0.82, 1)
        sword(0.30, 0.10, -0.30, 0.82, 3)
    # ------------------------------------------------------------------ Shardmage
    elif icon == 210:  # Prism Barrier: a hexagon of crystal light round a shard
        hexagon = [(math.cos(math.radians(30 + 60 * i)) * 0.46, 0.45 + math.sin(math.radians(30 + 60 * i)) * 0.46) for i in range(6)]
        sk.poly(hexagon, blue)
        sk.poly([(x * 0.78, 0.45 + (z - 0.45) * 0.78) for x, z in hexagon], violet, 1)
        crystal(steel, z=0.40, scale=0.55, layer=2)
    elif icon == 211:  # Shatterspell: a spell crystal breaking apart
        sk.poly([(-0.04, 0.88), (-0.26, 0.55), (-0.16, 0.16), (-0.06, 0.48)], violet)
        sk.poly([(0.06, 0.86), (0.08, 0.50), (0.18, 0.14), (0.28, 0.52)], violet)
        sk.poly([(-0.04, 0.88), (-0.06, 0.48), (-0.26, 0.55)], steel, 1)
        for a in (20, 160, -30, 210):
            r = math.radians(a)
            sk.line((math.cos(r) * 0.34, 0.5 + math.sin(r) * 0.34), (math.cos(r) * 0.46, 0.5 + math.sin(r) * 0.46), 0.05, gold, 2)
    elif icon == 212:  # Crystal Prison: a figure held inside a block of crystal
        sk.poly([(-0.30, 0.04), (0.30, 0.04), (0.40, 0.30), (0.40, 0.66), (0.24, 0.92), (-0.24, 0.92), (-0.40, 0.66), (-0.40, 0.30)], blue)
        sk.circle(0, 0.66, 0.09, night, 1)
        sk.poly([(-0.13, 0.20), (0.13, 0.20), (0.10, 0.52), (-0.10, 0.52)], night, 1)
        sk.line((-0.40, 0.30), (0.40, 0.66), 0.03, steel, 2)
        sk.line((-0.24, 0.92), (-0.30, 0.04), 0.03, steel, 2)
        sk.line((0.24, 0.92), (0.30, 0.04), 0.03, steel, 2)
    elif icon == 213:  # Shardfall: shards raining down at a slant
        for x, z, sc in ((-0.22, 0.56, 0.55), (0.24, 0.72, 0.45), (0.12, 0.16, 0.50)):
            sk.line((x + 0.08, z + 0.08), (x + 0.26, z + 0.26), 0.05, steel_dark)
            crystal(blue, x=x, z=z, scale=sc, layer=1, tilt=145)
    elif icon == 214:  # Moonwell Trance: a crescent moon over a still pool
        sk.arc(0.02, 0.62, 0.30, 0.20, 100, 330, gold)
        sk.ellipse(0, 0.12, 0.44, 0.12, blue, 0)
        sk.ellipse(0, 0.12, 0.28, 0.06, violet, 1)
        sk.radial(-0.26, 0.82, 0.07, 0.03, 4, steel, 1)
    elif icon == 215:  # Glacial Lance: a long spear of ice
        sk.poly([(-0.40, 0.02), (-0.30, 0.12), (0.40, 0.90), (-0.20, 0.0)], blue)
        sk.poly([(-0.40, 0.02), (0.40, 0.90), (-0.36, 0.08)], steel, 1)
        for x, z in ((-0.28, 0.50), (0.18, 0.22), (-0.10, 0.72)):
            sk.radial(x, z, 0.08, 0.03, 6, steel, 1)
    # ------------------------------------------------------------------ Warden
    elif icon == 306:  # Cleanse: a clear drop with a sparkle
        sk.drop(-0.04, 0.32, 0.27, blue)
        sk.ellipse(-0.12, 0.38, 0.06, 0.11, steel, 1)
        sk.radial(0.24, 0.72, 0.17, 0.05, 4, gold, 1)
    elif icon == 307:  # Radiant Pulse: rings of light round a star
        sk.ring(0, 0.45, 0.43, gold, 0.06, 24)
        sk.ring(0, 0.45, 0.30, gold, 0.045, 20, layer=1)
        sk.radial(0, 0.45, 0.20, 0.07, 8, steel, 2)
    elif icon == 308:  # Verdant Surge: a leaf with a burst of light
        sk.poly([(0, 0.02), (-0.29, 0.26), (-0.31, 0.52), (0, 0.89), (0.31, 0.52), (0.29, 0.26)], green)
        sk.line((0, 0.05), (0, 0.79), 0.04, gold)
        sk.radial(0.26, 0.74, 0.20, 0.06, 4, gold, 2)
        sk.radial(-0.30, 0.20, 0.11, 0.04, 4, gold, 2)
    elif icon == 309:  # Circle of Light: a ring with healing crosses on it
        sk.ring(0, 0.45, 0.36, gold, 0.07, 24)
        for a in (90, 210, 330):
            r = math.radians(a)
            plus(math.cos(r) * 0.36, 0.45 + math.sin(r) * 0.36, 0.11, steel, 2, 0.08)
        sk.radial(0, 0.45, 0.12, 0.05, 6, gold, 1)
    elif icon == 310:  # Grasping Roots: roots clawing up out of the ground
        sk.poly([(-0.46, 0.0), (0.46, 0.0), (0.40, 0.10), (-0.40, 0.10)], brown)
        sk.arc(0.30, 0.08, 0.68, 0.57, 130, 180, brown, 1)
        sk.arc(-0.30, 0.08, 0.68, 0.57, 0, 50, brown, 1)
        sk.poly([(-0.05, 0.08), (0.05, 0.08), (0.04, 0.60), (0.10, 0.74), (0.0, 0.84), (-0.04, 0.62)], brown, 1)
        sk.poly([(0.04, 0.50), (0.22, 0.58), (0.10, 0.66)], green, 2)
        sk.poly([(-0.28, 0.30), (-0.44, 0.40), (-0.30, 0.46)], green, 2)
        sk.poly([(0.30, 0.34), (0.44, 0.48), (0.28, 0.46)], green, 2)
    elif icon == 311:  # Last Light: the sun setting over the hills
        sk.arc(0, 0.28, 0.32, 0.0, 0, 180, gold, steps=16)
        for a in (20, 55, 90, 125, 160):
            r = math.radians(a)
            sk.line((math.cos(r) * 0.38, 0.28 + math.sin(r) * 0.38), (math.cos(r) * 0.52, 0.28 + math.sin(r) * 0.52), 0.05, gold)
        sk.poly([(-0.46, 0.28), (0.46, 0.28), (0.46, 0.20), (-0.46, 0.20)], red, 1)
        plus(0, 0.44, 0.10, steel, 2, 0.07)
    elif icon == 312:  # Dawnward: a shield with the morning sun on it
        sk.poly([(-0.34, 0.82), (0.34, 0.82), (0.31, 0.35), (0, 0.04), (-0.31, 0.35)], gold)
        sk.poly([(-0.25, 0.73), (0.25, 0.73), (0.22, 0.39), (0, 0.16), (-0.22, 0.39)], red, 1)
        sk.arc(0, 0.40, 0.17, 0.0, 0, 180, gold, 2, steps=12)
        for a in (30, 90, 150):
            r = math.radians(a)
            sk.line((math.cos(r) * 0.21, 0.40 + math.sin(r) * 0.21), (math.cos(r) * 0.29, 0.40 + math.sin(r) * 0.29), 0.04, gold, 2)
    # ------------------------------------------------------------------ Warlock
    elif icon == 400:  # Shadow Bolt: a void orb with a trail
        sk.poly([(-0.05, 0.785), (-0.42, 0.06), (0.33, 0.375)], teal)
        sk.poly([(0.0, 0.70), (-0.34, 0.14), (0.25, 0.42)], violet, 1)
        sk.circle(0.14, 0.58, 0.28, night, 2)
        sk.arc(0.14, 0.58, 0.28, 0.20, 20, 200, teal, 3)
        sk.circle(0.20, 0.64, 0.08, violet, 3)
    elif icon == 401:  # Summon Ember Imp: a grinning imp's head with horns
        sk.poly([(-0.26, 0.62), (-0.40, 0.92), (-0.12, 0.70)], brown)
        sk.poly([(0.26, 0.62), (0.40, 0.92), (0.12, 0.70)], brown)
        sk.ellipse(0, 0.45, 0.30, 0.34, red, 1)
        for ex in (-0.12, 0.12):
            sk.poly([(ex - 0.08, 0.56), (ex + 0.08, 0.56), (ex, 0.48)], gold, 2)
        sk.arc(0, 0.38, 0.17, 0.11, 200, 340, night, 2)
    elif icon == 402:  # Soul Rot: a rotting skull dripping green
        face(0, 0.52, steel, night, mouth=None)
        sk.poly([(-0.12, 0.26), (0.12, 0.26), (0.10, 0.14), (-0.10, 0.14)], steel, 0)
        sk.poly([(0, 0.40), (-0.04, 0.32), (0.04, 0.32)], night, 1)
        for x, z in ((-0.22, 0.20), (0.20, 0.12), (0.30, 0.40)):
            sk.drop(x, z, 0.06, green, 2)
    elif icon == 403:  # Life Tap: blood turned into mana
        sk.drop(-0.20, 0.30, 0.17, red)
        sk.drop(0.22, 0.30, 0.17, blue)
        sk.poly([(-0.06, 0.78), (0.10, 0.78), (0.10, 0.86), (0.22, 0.72), (0.10, 0.58), (0.10, 0.66), (-0.06, 0.66)], gold, 1)
    elif icon == 404:  # Drain Life: a heart's blood pulled away by shadow
        sk.drop(0.0, 0.60, 0.20, red)
        for x in (-0.20, 0.0, 0.20):
            sk.line((x, 0.38), (x * 1.3 - 0.06, 0.22), 0.045, violet, 1)
            sk.line((x * 1.3 - 0.06, 0.22), (x * 1.6 + 0.04, 0.04), 0.045, violet, 1)
    elif icon == 405:  # Curse of Weakness: a broken blade under a curse
        sk.ring(0, 0.48, 0.42, violet, 0.05, 22)
        sk.line((-0.20, 0.20), (0.02, 0.52), 0.09, steel, 1)
        sk.line((0.08, 0.60), (0.24, 0.80), 0.09, steel, 1)
        sk.line((-0.30, 0.28), (-0.12, 0.14), 0.05, gold, 2)
        sk.poly([(-0.08, 0.10), (0.08, 0.10), (0, -0.02)], violet, 2)
    elif icon == 406:  # Fear: a face frozen in a scream
        face(0, 0.46, steel, night, mouth=night)
        sk.line((-0.20, 0.66), (-0.04, 0.60), 0.035, night, 2)
        sk.line((0.20, 0.66), (0.04, 0.60), 0.035, night, 2)
    elif icon == 407:  # Health Funnel: blood poured through a funnel
        sk.poly([(-0.34, 0.62), (0.34, 0.62), (0.07, 0.30), (0.07, 0.06), (-0.07, 0.06), (-0.07, 0.30)], gold)
        sk.drop(0, 0.78, 0.09, red, 1)
        sk.drop(0.18, 0.88, 0.06, red, 1)
        plus(0.30, 0.20, 0.09, green, 2, 0.06)
    elif icon == 408:  # Ember Brand: a flame with a burning brand mark
        flame(0, 0.45, 1.0, red)
        sk.line((-0.12, 0.30), (0.14, 0.58), 0.07, gold, 1)
        sk.line((0.14, 0.30), (-0.12, 0.58), 0.07, gold, 1)
    elif icon == 409:  # Wailing Coil: a coil of shadow round a wailing mouth
        for k in range(18):
            a0, a1 = math.radians(k * 40), math.radians((k + 1) * 40)
            r0, r1 = 0.44 - k * 0.022, 0.44 - (k + 1) * 0.022
            sk.line((math.cos(a0) * r0, 0.46 + math.sin(a0) * r0), (math.cos(a1) * r1, 0.46 + math.sin(a1) * r1), 0.05, teal if k % 2 else violet)
        sk.ellipse(0, 0.46, 0.07, 0.10, night, 1)
    elif icon == 410:  # Shrieking Terror: a shrieking ghost
        sk.poly([(-0.26, 0.10), (-0.26, 0.55), (-0.18, 0.78), (0, 0.86), (0.18, 0.78), (0.26, 0.55), (0.26, 0.10),
                 (0.14, 0.20), (0.04, 0.08), (-0.06, 0.20), (-0.16, 0.08)], steel)
        for ex in (-0.09, 0.09):
            sk.ellipse(ex, 0.60, 0.05, 0.07, night, 1)
        sk.ellipse(0, 0.40, 0.06, 0.10, night, 1)
        for r in (0.38, 0.48):
            sk.arc(0, 0.50, r, r - 0.04, -35, 35, violet, 1)
            sk.arc(0, 0.50, r, r - 0.04, 145, 215, violet, 1)
    elif icon == 411:  # Ashfall: a dark cloud raining burning ash
        for cx, cz, r in ((-0.20, 0.66, 0.18), (0.04, 0.74, 0.22), (0.26, 0.64, 0.17)):
            sk.circle(cx, cz, r, ash)
        sk.poly([(-0.38, 0.62), (0.43, 0.62), (0.43, 0.52), (-0.38, 0.52)], ash)
        for x, z in ((-0.26, 0.30), (0.0, 0.18), (0.24, 0.34), (-0.10, 0.02)):
            sk.drop(x, z, 0.06, red, 1)
    elif icon == 412:  # Infernal Bond: a flame held in two linked rings
        flame(0, 0.56, 0.62, red)
        sk.ring(-0.16, 0.30, 0.17, gold, 0.06, 16, layer=1)
        sk.ring(0.16, 0.30, 0.17, gold, 0.06, 16, layer=2)
    elif icon == 413:  # Soulflame: green-white fire with a soul at its heart
        flame(0, 0.45, 1.0, teal)
        sk.drop(0.0, 0.30, 0.12, steel, 1)
    # ------------------------------------------------------------------ levels 22-30
    elif icon == 116:  # Iron Bulwark: a tower shield, riveted
        sk.poly([(-0.32, 0.92), (0.32, 0.92), (0.34, 0.30), (0, 0.0), (-0.34, 0.30)], steel)
        sk.poly([(-0.24, 0.84), (0.24, 0.84), (0.25, 0.34), (0, 0.10), (-0.25, 0.34)], steel_dark, 1)
        sk.line((0, 0.84), (0, 0.12), 0.06, gold, 2)
        sk.line((-0.24, 0.55), (0.24, 0.55), 0.06, gold, 2)
        for x, z in ((-0.26, 0.86), (0.26, 0.86), (-0.28, 0.36), (0.28, 0.36)):
            sk.circle(x, z, 0.035, gold, 3, steps=8)
    elif icon == 117:  # Whirlwind: blades sweeping round a center
        for k in range(3):
            a0 = 120 * k
            sk.arc(0, 0.46, 0.44, 0.34, a0, a0 + 80, steel)
            r = math.radians(a0 + 80)
            sk.poly([(math.cos(r) * 0.46, 0.46 + math.sin(r) * 0.46), (math.cos(r) * 0.32, 0.46 + math.sin(r) * 0.32),
                     (math.cos(r + 0.45) * 0.39, 0.46 + math.sin(r + 0.45) * 0.39)], steel, 1)
        sk.circle(0, 0.46, 0.12, gold, 1)
    elif icon == 118:  # Rallying Cry: a banner held high, the cry ringing out
        sk.line((-0.22, 0.0), (-0.22, 0.92), 0.06, brown)
        sk.poly([(-0.19, 0.90), (0.26, 0.84), (0.14, 0.70), (0.26, 0.56), (-0.19, 0.52)], red, 1)
        sk.radial(0.02, 0.71, 0.09, 0.04, 5, gold, 2)
        for r in (0.30, 0.42):
            sk.arc(0.0, 0.36, r, r - 0.04, -55, 10, gold, 1)
    elif icon == 119:  # Concussion Blow: a fist and stars round a struck head
        sk.circle(0.06, 0.40, 0.24, steel_dark)
        sk.rotated(-0.24, 0.62, 0.30, 0.20, -30, steel, 1)
        for a in (40, 100, 160):
            r = math.radians(a)
            sk.radial(0.06 + math.cos(r) * 0.34, 0.40 + math.sin(r) * 0.34, 0.09, 0.035, 5, gold, 2)
    elif icon == 120:  # Bladestorm: swords pointing out all round a red heart
        sk.circle(0, 0.46, 0.13, red)
        for k in range(6):
            r = math.radians(60 * k + 15)
            sk.line((math.cos(r) * 0.14, 0.46 + math.sin(r) * 0.14), (math.cos(r) * 0.46, 0.46 + math.sin(r) * 0.46), 0.07, steel, 1)
            sk.line((math.cos(r) * 0.13, 0.46 + math.sin(r) * 0.13), (math.cos(r) * 0.2, 0.46 + math.sin(r) * 0.2), 0.12, gold, 2)
    elif icon == 216:  # Shard Burst: a crystal shattering
        sk.radial(0, 0.45, 0.46, 0.16, 8, violet)
        crystal(steel, z=0.38, scale=0.55, layer=1)
    elif icon == 217:  # Deep Freeze: a block of ice with a snowflake in it
        hexagon = [(math.cos(math.radians(30 + 60 * i)) * 0.44, 0.45 + math.sin(math.radians(30 + 60 * i)) * 0.44) for i in range(6)]
        sk.poly(hexagon, blue)
        for k in range(3):
            r = math.radians(60 * k + 90)
            sk.line((math.cos(r) * 0.3, 0.45 + math.sin(r) * 0.3), (-math.cos(r) * 0.3, 0.45 - math.sin(r) * 0.3), 0.05, steel, 1)
        sk.circle(0, 0.45, 0.07, steel, 2)
    elif icon == 218:  # Shard Brilliance: three crystals over a ring of light
        sk.ring(0, 0.30, 0.36, gold, 0.05, 22)
        for x, z, sc in ((-0.24, 0.44, 0.42), (0.24, 0.44, 0.42), (0.0, 0.52, 0.55)):
            crystal(violet, x=x, z=z, scale=sc, layer=1)
    elif icon == 219:  # Glacier Ward: a shield of faceted ice
        sk.poly([(-0.36, 0.86), (0.36, 0.86), (0.33, 0.36), (0, 0.02), (-0.33, 0.36)], blue)
        sk.poly([(-0.36, 0.86), (0, 0.60), (0, 0.02), (-0.33, 0.36)], steel, 1)
        sk.line((0.36, 0.86), (0, 0.60), 0.03, steel_dark, 2)
    elif icon == 220:  # Moonfall: the moon falling in streaks onto a burst
        sk.arc(0.12, 0.66, 0.26, 0.17, 100, 330, gold)
        for x in (-0.30, -0.16, -0.02):
            sk.line((x + 0.12, 0.92), (x - 0.14, 0.36), 0.035, steel, 1)
        sk.radial(-0.18, 0.18, 0.24, 0.08, 7, violet, 1)
    elif icon == 313:  # Sunlance: a spear of light with the sun at its point
        sk.line((-0.38, 0.04), (0.20, 0.66), 0.07, gold)
        sk.poly([(0.16, 0.58), (0.40, 0.90), (0.28, 0.62)], steel, 1)
        sk.radial(0.28, 0.76, 0.22, 0.09, 8, gold, 2)
    elif icon == 314:  # Wild Growth: leaves spreading out from the middle
        for k in range(3):
            r = math.radians(90 + 120 * k)
            cx, cz = math.cos(r) * 0.22, 0.45 + math.sin(r) * 0.22
            sk.poly([(cx + math.cos(r) * 0.22, cz + math.sin(r) * 0.22), (cx + math.cos(r + 1.6) * 0.12, cz + math.sin(r + 1.6) * 0.12),
                     (cx - math.cos(r) * 0.18, cz - math.sin(r) * 0.18), (cx + math.cos(r - 1.6) * 0.12, cz + math.sin(r - 1.6) * 0.12)], green)
            sk.line((0, 0.45), (cx + math.cos(r) * 0.18, cz + math.sin(r) * 0.18), 0.025, gold, 1)
        plus(0, 0.45, 0.08, steel, 2, 0.06)
    elif icon == 315:  # Grovekeeper's Blessing: a tree under a star
        sk.line((0, 0.04), (0, 0.42), 0.09, brown)
        sk.circle(0, 0.56, 0.30, green, 1)
        sk.circle(-0.18, 0.44, 0.17, green, 1)
        sk.circle(0.18, 0.44, 0.17, green, 1)
        sk.radial(0.26, 0.82, 0.13, 0.05, 4, gold, 2)
    elif icon == 316:  # Guardian Spirit: wings round a shield
        for side in (-1, 1):
            for k in range(4):
                z = 0.72 - k * 0.12
                sk.poly([(side * 0.16, z), (side * (0.46 - k * 0.05), z + 0.06), (side * (0.40 - k * 0.05), z - 0.06)], steel)
        sk.poly([(-0.16, 0.70), (0.16, 0.70), (0.15, 0.36), (0, 0.18), (-0.15, 0.36)], gold, 1)
    elif icon == 317:  # Dawnbreaker: a sun breaking over the horizon in a ring of light
        sk.ring(0, 0.40, 0.44, gold, 0.05, 24)
        sk.arc(0, 0.30, 0.26, 0.0, 0, 180, gold, 1, steps=14)
        for a in (30, 70, 110, 150):
            r = math.radians(a)
            sk.line((math.cos(r) * 0.3, 0.30 + math.sin(r) * 0.3), (math.cos(r) * 0.38, 0.30 + math.sin(r) * 0.38), 0.04, gold, 1)
        sk.poly([(-0.44, 0.30), (0.44, 0.30), (0.44, 0.22), (-0.44, 0.22)], red, 2)
    elif icon == 414:  # Creeping Blight: tendrils of rot creeping up
        for x, bend in ((-0.22, 0.12), (0.0, -0.1), (0.22, 0.12)):
            sk.line((x, 0.02), (x + bend, 0.42), 0.06, violet)
            sk.line((x + bend, 0.42), (x - bend * 0.5, 0.80), 0.045, violet)
        for x, z in ((-0.12, 0.62), (0.16, 0.54), (0.04, 0.86)):
            sk.drop(x, z, 0.06, green, 1)
    elif icon == 415:  # Shadow Ward: a dark shield with a teal rim
        sk.poly([(-0.36, 0.86), (0.36, 0.86), (0.33, 0.36), (0, 0.02), (-0.33, 0.36)], teal)
        sk.poly([(-0.28, 0.78), (0.28, 0.78), (0.25, 0.39), (0, 0.13), (-0.25, 0.39)], night, 1)
        sk.circle(0, 0.50, 0.09, violet, 2)
    elif icon == 416:  # Hellfire Nova: a ring of flame round a dark heart
        for k in range(8):
            r = math.radians(45 * k)
            flame(math.cos(r) * 0.30, 0.46 + math.sin(r) * 0.30, 0.32, red)
        sk.circle(0, 0.46, 0.14, night, 1)
    elif icon == 417:  # Shadowfury: a burst of shadow with stunned stars
        sk.radial(0, 0.42, 0.44, 0.17, 7, violet)
        sk.circle(0, 0.42, 0.12, night, 1)
        for x in (-0.24, 0.24):
            sk.radial(x, 0.86, 0.08, 0.03, 5, gold, 2)
    elif icon == 418:  # Void Rend: a tear in the world, violet at its edges
        pts = [(-0.10, 0.94), (0.04, 0.70), (-0.08, 0.52), (0.08, 0.30), (-0.02, 0.02), (0.20, 0.30), (0.10, 0.52), (0.24, 0.72)]
        sk.poly([(x * 1.8, z) for x, z in pts], violet)
        sk.poly([(x * 1.0, z) for x, z in pts], night, 1)
        sk.line((0.0, 0.70), (0.06, 0.40), 0.03, teal, 2)
    return [mb.finish()]


ABILITY_ICONS = (110, 111, 112, 113, 114, 115, 116, 117, 118, 119, 120, 210, 211, 212, 213, 214, 215, 216, 217, 218, 219, 220,
                 306, 307, 308, 309, 310, 311, 312, 313, 314, 315, 316, 317,
                 400, 401, 402, 403, 404, 405, 406, 407, 408, 409, 410, 411, 412, 413, 414, 415, 416, 417, 418)
for spell_id in ABILITY_ICONS:
    ICONS["SpellIcon" + str(spell_id)] = (lambda spell_id=spell_id: ability_icon(spell_id), 0.0, 0.0)


def clothing_icon(icon):
    """Starter clothes and bags as clear, front-facing silhouettes."""
    mb = lp.MeshBuilder("ClothingIcon")
    cloth_colors = {1101: "#816c4a", 1102: "#6585a0", 1103: "#ded5ae", 1301: "#806951",
                    1302: "#785339", 1303: "#d3c399", 5001: "#c7ad7b", 5002: "#8e7154",
                    5003: "#566f55", 5004: "#b29760"}
    cloth = lp.material("IconCloth", cloth_colors[icon])
    dark = lp.material("IconTrim", "#594535")
    light = lp.material("IconStitch", "#eed39a")
    metal = lp.material("IconBuckle", "#e1b855")

    def poly(points, mat, layer=0):
        mb.add([(x, -0.025 * layer, z) for x, z in points], [tuple(range(len(points)))], mat, double_sided=True)

    def rect(x, z, w, h, mat, layer=1):
        poly([(x - w/2, z - h/2), (x + w/2, z - h/2), (x + w/2, z + h/2), (x - w/2, z + h/2)], mat, layer)

    if icon in (1101, 1102, 1103):
        hem = 0.48 if icon == 1101 else 0.67
        poly([(-0.15, 0.90), (-0.33, 0.86), (-0.48, 0.65), (-0.34, 0.53),
              (-0.25, 0.62), (-hem/2, 0.08), (hem/2, 0.08), (0.25, 0.62),
              (0.34, 0.53), (0.48, 0.65), (0.33, 0.86), (0.15, 0.90), (0, 0.78)], cloth)
        poly([(-0.15, 0.90), (0, 0.76), (0.15, 0.90), (0.10, 0.90), (0, 0.83), (-0.10, 0.90)], light, 1)
        rect(0, 0.46, 0.48, 0.06, dark)
        rect(0, 0.46, 0.09, 0.09, metal, 2)
        if icon != 1101:
            rect(0, 0.23, 0.06, 0.31, light)
    elif icon == 1301:
        poly([(-0.29, 0.86), (0.29, 0.86), (0.27, 0.50), (0.34, 0.08), (0.08, 0.08),
              (0, 0.47), (-0.08, 0.08), (-0.34, 0.08), (-0.27, 0.50)], cloth)
        rect(0, 0.80, 0.57, 0.08, dark)
        rect(0, 0.80, 0.08, 0.08, metal, 2)
    elif icon == 1302:
        poly([(-0.20, 0.90), (0.17, 0.90), (0.17, 0.45), (0.36, 0.34), (0.42, 0.12),
              (-0.27, 0.12), (-0.26, 0.24), (-0.20, 0.39)], cloth)
        rect(-0.015, 0.79, 0.38, 0.10, dark)
        rect(0.07, 0.13, 0.69, 0.08, dark)
        for z in (0.62, 0.52, 0.42): rect(-0.02, z, 0.20, 0.025, light)
    elif icon == 1303:
        poly([(-0.24, 0.10), (0.19, 0.10), (0.22, 0.37), (0.36, 0.48), (0.34, 0.59),
              (0.22, 0.57), (0.19, 0.82), (0.10, 0.88), (0.04, 0.68), (-0.02, 0.92),
              (-0.12, 0.88), (-0.14, 0.67), (-0.22, 0.82), (-0.30, 0.76), (-0.28, 0.48)], cloth)
        rect(-0.03, 0.18, 0.47, 0.10, dark)
        rect(-0.03, 0.18, 0.10, 0.10, metal, 2)
    else:
        if icon == 5001:
            poly([(-0.25, 0.12), (-0.34, 0.36), (-0.25, 0.66), (-0.15, 0.75),
                  (-0.22, 0.90), (0.22, 0.90), (0.15, 0.75), (0.25, 0.66), (0.34, 0.36), (0.25, 0.12)], cloth)
            rect(0, 0.73, 0.37, 0.06, dark)
            rect(0.12, 0.64, 0.05, 0.18, light)
        else:
            poly([(-0.32, 0.12), (-0.36, 0.28), (-0.32, 0.70), (-0.22, 0.83),
                  (0.22, 0.83), (0.32, 0.70), (0.36, 0.28), (0.32, 0.12)], cloth)
            poly([(-0.30, 0.75), (0.30, 0.75), (0.27, 0.52), (0, 0.45), (-0.27, 0.52)], dark, 1)
            rect(0, 0.48, 0.08, 0.18, light, 2)
            rect(0, 0.45, 0.12, 0.10, metal, 3)
            if icon == 5003:
                rect(0, 0.27, 0.34, 0.16, dark, 1)
                rect(0, 0.27, 0.22, 0.08, cloth, 2)
            if icon == 5004:
                for x in (-0.20, 0.0, 0.20): rect(x, 0.29, 0.025, 0.27, light)
                for z in (0.20, 0.30, 0.40): rect(0, z, 0.58, 0.025, light)
    return [mb.finish()]


for item_icon in (1101, 1102, 1103, 1301, 1302, 1303, 5001, 5002, 5003, 5004):
    ICONS["ItemIcon" + str(item_icon)] = (lambda item_icon=item_icon: clothing_icon(item_icon), 0.0, 0.0)


GEAR_KINDS = ("Tunic", "Jerkin", "Harness", "Tabard", "Robe", "Coat", "Breastplate", "Trousers", "Greaves", "Boots", "Gloves",
              "Gauntlets", "Belt", "Sash", "Bracers", "Hood", "Helm", "Hat", "Pads", "Mantle", "Pauldrons", "SpikedPauldrons", "Cloak")


def gear_icon(kind):
    """
    Worn armor in grey: the client tints these with the color the piece is worn in (GearVisuals), so a new piece
    of gear needs no picture of its own. White cloth takes the color as it is, the darker greys make its seams,
    straps and plates.
    """
    mb = lp.MeshBuilder("GearIcon")
    sk = Sketch(mb)
    cloth = lp.material("GearCloth", "#f4f4f4")
    shade = lp.material("GearShade", "#b4b4b4")
    trim = lp.material("GearTrim", "#5c5c5c")
    light = lp.material("GearLight", "#ffffff")
    metal = lp.material("GearMetal", "#d0d0d0")

    def rect(x, z, w, h, mat, layer=1):
        sk.poly([(x - w / 2, z - h / 2), (x + w / 2, z - h / 2), (x + w / 2, z + h / 2), (x - w / 2, z + h / 2)], mat, layer)

    def tunic(hem=0.56, mat=cloth, layer=0):
        sk.poly([(-0.15, 0.90), (-0.33, 0.86), (-0.48, 0.65), (-0.34, 0.53), (-0.25, 0.62), (-hem / 2, 0.08),
                 (hem / 2, 0.08), (0.25, 0.62), (0.34, 0.53), (0.48, 0.65), (0.33, 0.86), (0.15, 0.90), (0, 0.78)], mat, layer)

    def pad(cx, flip, mat, layer=0, spikes=False, lames=0):
        """A shoulder piece seen from the front: a dome over the arm, flaring out."""
        f = -1 if flip else 1
        pts = [(cx - 0.20 * f, 0.36), (cx - 0.22 * f, 0.56), (cx - 0.10 * f, 0.72), (cx + 0.06 * f, 0.74),
               (cx + 0.20 * f, 0.62), (cx + 0.26 * f, 0.40), (cx + 0.14 * f, 0.30)]
        sk.poly(pts, mat, layer)
        for k in range(lames):
            z = 0.42 + k * 0.09
            sk.line((cx - 0.19 * f, z), (cx + 0.22 * f, z - 0.05), 0.03, trim, layer + 1)
        if spikes:
            for x, z in ((cx - 0.02 * f, 0.72), (cx + 0.14 * f, 0.66)):
                sk.poly([(x - 0.05, z - 0.02), (x + 0.05, z - 0.02), (x + 0.04 * f, z + 0.22)], metal, layer + 2)

    if kind == "Tunic":
        tunic()
        sk.poly([(-0.15, 0.90), (0, 0.76), (0.15, 0.90), (0.10, 0.90), (0, 0.83), (-0.10, 0.90)], shade, 1)
        rect(0, 0.46, 0.48, 0.06, trim)
        rect(0, 0.46, 0.09, 0.09, metal, 2)
    elif kind == "Jerkin":
        sk.poly([(-0.18, 0.90), (-0.36, 0.82), (-0.34, 0.40), (-0.30, 0.10), (0.30, 0.10), (0.34, 0.40),
                 (0.36, 0.82), (0.18, 0.90), (0, 0.72)], cloth)
        sk.poly([(-0.20, 0.92), (-0.38, 0.84), (-0.30, 0.74), (-0.10, 0.80), (0, 0.70), (0.10, 0.80), (0.30, 0.74),
                 (0.38, 0.84), (0.20, 0.92), (0, 0.80)], light, 1)
        for z in (0.62, 0.52, 0.42):
            sk.line((-0.06, z), (0.06, z - 0.06), 0.025, trim, 2)
            sk.line((0.06, z), (-0.06, z - 0.06), 0.025, trim, 2)
        rect(0, 0.28, 0.64, 0.06, trim)
        for x in (-0.22, 0.0, 0.22):
            sk.poly([(x - 0.08, 0.25), (x + 0.08, 0.25), (x + 0.06, 0.02), (x - 0.06, 0.02)], shade, 2)
    elif kind == "Harness":
        tunic(0.50)
        sk.line((-0.22, 0.84), (0.20, 0.20), 0.07, trim, 1)
        sk.line((0.22, 0.84), (-0.20, 0.20), 0.07, trim, 1)
        sk.circle(0, 0.52, 0.06, metal, 2)
        rect(0, 0.24, 0.50, 0.06, trim)
    elif kind == "Tabard":
        tunic(0.56, shade)
        sk.poly([(-0.16, 0.86), (0.16, 0.86), (0.17, 0.02), (0, -0.06), (-0.17, 0.02)], cloth, 1)
        sk.radial(0, 0.56, 0.11, 0.05, 4, light, 2)
        rect(0, 0.36, 0.50, 0.05, trim, 2)
    elif kind == "Robe":
        # Long to the feet, flaring, with wide bell sleeves and a sash.
        sk.poly([(-0.12, 0.98), (-0.26, 0.94), (-0.34, 0.76), (-0.48, 0.40), (-0.34, 0.36), (-0.22, 0.60), (-0.38, -0.14),
                 (0.38, -0.14), (0.22, 0.60), (0.34, 0.36), (0.48, 0.40), (0.34, 0.76), (0.26, 0.94), (0.12, 0.98),
                 (0, 0.86)], cloth)
        sk.poly([(-0.48, 0.40), (-0.34, 0.36), (-0.30, 0.44), (-0.44, 0.50)], shade, 1)
        sk.poly([(0.48, 0.40), (0.34, 0.36), (0.30, 0.44), (0.44, 0.50)], shade, 1)
        sk.poly([(-0.38, -0.14), (0.38, -0.14), (0.36, -0.06), (-0.36, -0.06)], trim, 1)
        rect(0, 0.56, 0.44, 0.07, trim)
        sk.poly([(-0.02, 0.54), (0.06, 0.54), (0.10, 0.26), (0.02, 0.28)], trim, 1)
        sk.line((0, 0.84), (0, -0.08), 0.03, shade, 1)
    elif kind == "Coat":
        # A long coat open at the front, with a high collar and tails split at the back.
        sk.poly([(-0.14, 0.96), (-0.32, 0.90), (-0.46, 0.64), (-0.34, 0.54), (-0.26, 0.62), (-0.36, -0.10),
                 (-0.03, -0.04), (0, 0.10), (0.03, -0.04), (0.36, -0.10), (0.26, 0.62), (0.34, 0.54), (0.46, 0.64),
                 (0.32, 0.90), (0.14, 0.96), (0, 0.82)], cloth)
        sk.poly([(-0.18, 1.02), (-0.22, 0.84), (-0.06, 0.70), (0, 0.82), (0.06, 0.70), (0.22, 0.84), (0.18, 1.02)], shade, 1)
        sk.line((-0.05, 0.70), (-0.08, 0.02), 0.035, shade, 1)
        sk.line((0.05, 0.70), (0.08, 0.02), 0.035, shade, 1)
        for z in (0.62, 0.50, 0.38):
            sk.circle(-0.12, z, 0.025, metal, 2, steps=8)
            sk.circle(0.12, z, 0.025, metal, 2, steps=8)
        rect(0, 0.44, 0.58, 0.06, trim)
    elif kind == "Breastplate":
        sk.poly([(-0.16, 0.90), (-0.40, 0.84), (-0.42, 0.60), (-0.30, 0.42), (-0.30, 0.22), (0.30, 0.22),
                 (0.30, 0.42), (0.42, 0.60), (0.40, 0.84), (0.16, 0.90), (0, 0.82)], cloth)
        sk.line((0, 0.80), (0, 0.26), 0.035, shade, 1)
        sk.arc(0, 0.92, 0.20, 0.14, 200, 340, trim, 1)
        rect(0, 0.22, 0.62, 0.06, trim)
        for k, x in enumerate((-0.20, 0.0, 0.20)):
            sk.poly([(x - 0.10, 0.19), (x + 0.10, 0.19), (x + 0.09, 0.04), (x - 0.09, 0.04)], shade if k % 2 else cloth, 1)
        for x in (-0.32, 0.32):
            sk.circle(x, 0.66, 0.025, metal, 2, steps=8)
    elif kind in ("Trousers", "Greaves"):
        sk.poly([(-0.29, 0.86), (0.29, 0.86), (0.27, 0.50), (0.34, 0.08), (0.08, 0.08), (0, 0.47), (-0.08, 0.08),
                 (-0.34, 0.08), (-0.27, 0.50)], cloth if kind == "Trousers" else shade)
        rect(0, 0.80, 0.57, 0.08, trim)
        rect(0, 0.80, 0.08, 0.08, metal, 2)
        if kind == "Greaves":
            for x in (-0.20, 0.20):
                sk.poly([(x - 0.12, 0.44), (x + 0.12, 0.44), (x + 0.13, 0.08), (x - 0.13, 0.08)], cloth, 1)
                sk.ellipse(x, 0.45, 0.10, 0.07, cloth, 2)
                sk.line((x, 0.38), (x, 0.12), 0.025, shade, 2)
    elif kind == "Boots":
        sk.poly([(-0.20, 0.90), (0.17, 0.90), (0.17, 0.45), (0.36, 0.34), (0.42, 0.12), (-0.27, 0.12), (-0.26, 0.24),
                 (-0.20, 0.39)], cloth)
        rect(-0.015, 0.79, 0.38, 0.10, shade)
        rect(0.07, 0.13, 0.69, 0.08, trim)
        for z in (0.62, 0.52, 0.42): rect(-0.02, z, 0.20, 0.025, trim)
    elif kind in ("Gloves", "Gauntlets"):
        sk.poly([(-0.24, 0.10), (0.19, 0.10), (0.22, 0.37), (0.36, 0.48), (0.34, 0.59), (0.22, 0.57), (0.19, 0.82),
                 (0.10, 0.88), (0.04, 0.68), (-0.02, 0.92), (-0.12, 0.88), (-0.14, 0.67), (-0.22, 0.82), (-0.30, 0.76),
                 (-0.28, 0.48)], cloth)
        if kind == "Gloves":
            rect(-0.03, 0.18, 0.47, 0.10, trim)
            rect(-0.03, 0.18, 0.10, 0.10, metal, 2)
        else:
            sk.poly([(-0.34, 0.0), (0.26, 0.0), (0.22, 0.30), (-0.30, 0.30)], shade, 1)
            for z in (0.40, 0.50):
                sk.line((-0.26, z), (0.20, z + 0.02), 0.03, trim, 1)
            for x in (-0.20, -0.06, 0.08):
                sk.line((x, 0.64), (x, 0.78), 0.03, trim, 1)
    elif kind == "Belt":
        sk.poly([(-0.48, 0.52), (0.48, 0.52), (0.46, 0.36), (-0.46, 0.36)], cloth)
        sk.poly([(-0.12, 0.58), (0.12, 0.58), (0.12, 0.30), (-0.12, 0.30)], metal, 1)
        sk.poly([(-0.07, 0.53), (0.07, 0.53), (0.07, 0.35), (-0.07, 0.35)], trim, 2)
        for x in (0.22, 0.32, 0.42):
            sk.circle(x, 0.44, 0.022, trim, 1, steps=8)
        sk.poly([(0.30, 0.38), (0.40, 0.38), (0.42, 0.14), (0.32, 0.14)], cloth, 1)
    elif kind == "Sash":
        sk.poly([(-0.48, 0.62), (0.48, 0.62), (0.46, 0.44), (-0.46, 0.44)], cloth)
        sk.circle(0.10, 0.53, 0.10, shade, 1)
        sk.poly([(0.06, 0.46), (0.16, 0.46), (0.30, 0.04), (0.18, 0.06)], cloth, 2)
        sk.poly([(0.10, 0.46), (0.18, 0.46), (0.06, 0.02), (-0.04, 0.06)], cloth, 2)
        sk.line((-0.40, 0.53), (0.0, 0.53), 0.02, shade, 1)
    elif kind == "Bracers":
        for x in (-0.20, 0.20):
            sk.poly([(x - 0.16, 0.80), (x + 0.16, 0.80), (x + 0.13, 0.14), (x - 0.13, 0.14)], cloth)
            for z in (0.66, 0.46, 0.28):
                sk.line((x - 0.14, z), (x + 0.14, z), 0.03, shade, 1)
            sk.line((x - 0.14, 0.78), (x + 0.14, 0.78), 0.04, trim, 1)
    elif kind == "Hood":
        sk.poly([(0, 0.96), (0.26, 0.80), (0.38, 0.50), (0.44, 0.10), (-0.44, 0.10), (-0.38, 0.50), (-0.26, 0.80)], cloth)
        sk.ellipse(0, 0.46, 0.20, 0.26, trim, 1)
        sk.poly([(-0.44, 0.10), (0.44, 0.10), (0.30, 0.24), (-0.30, 0.24)], shade, 1)
    elif kind == "Helm":
        sk.arc(0, 0.40, 0.42, 0.0, 0, 180, cloth, steps=16)
        sk.poly([(-0.42, 0.40), (0.42, 0.40), (0.38, 0.10), (0.12, 0.08), (0.06, 0.30), (-0.06, 0.30), (-0.12, 0.08),
                 (-0.38, 0.10)], cloth)
        rect(0, 0.36, 0.64, 0.07, trim)
        sk.poly([(-0.04, 0.82), (0.04, 0.82), (0.04, 0.10), (-0.04, 0.10)], shade, 1)
        sk.line((-0.36, 0.42), (0.36, 0.42), 0.03, shade, 2)
    elif kind == "Hat":
        sk.ellipse(0, 0.34, 0.50, 0.12, shade)
        sk.poly([(-0.26, 0.38), (-0.22, 0.66), (-0.10, 0.76), (0.10, 0.76), (0.22, 0.66), (0.26, 0.38)], cloth, 1)
        rect(0, 0.44, 0.52, 0.07, trim, 2)
    elif kind in ("Pads", "Pauldrons", "SpikedPauldrons"):
        lames = 0 if kind == "Pads" else 2
        pad(-0.24, False, cloth, 0, kind == "SpikedPauldrons", lames)
        pad(0.24, True, cloth, 0, kind == "SpikedPauldrons", lames)
        if kind == "Pads":
            for x in (-0.24, 0.24):
                sk.line((x - 0.14, 0.50), (x + 0.14, 0.50), 0.03, trim, 1)
    elif kind == "Mantle":
        pts = []
        for i in range(15):
            a = math.radians(180 - 180 * i / 14)
            r = 0.48 if i % 2 == 0 else 0.40
            pts.append((math.cos(a) * r, 0.30 + math.sin(a) * r * 0.9))
        sk.poly(pts, cloth)
        sk.ellipse(0, 0.62, 0.16, 0.10, trim, 1)
        for x in (-0.30, -0.12, 0.12, 0.30):
            sk.line((x, 0.40), (x * 1.1, 0.60), 0.025, shade, 1)
    elif kind == "Cloak":
        sk.poly([(-0.14, 0.92), (0.14, 0.92), (0.28, 0.62), (0.42, 0.06), (0.14, 0.12), (0, 0.04), (-0.14, 0.12),
                 (-0.42, 0.06), (-0.28, 0.62)], cloth)
        for x in (-0.20, 0.0, 0.20):
            sk.line((x * 0.5, 0.80), (x, 0.10), 0.03, shade, 1)
        sk.circle(0, 0.86, 0.07, metal, 2)
        sk.poly([(-0.16, 0.94), (0.16, 0.94), (0.12, 0.84), (-0.12, 0.84)], trim, 1)
    return [mb.finish()]


for gear_kind in GEAR_KINDS:
    ICONS["Gear" + gear_kind] = (lambda gear_kind=gear_kind: gear_icon(gear_kind), 0.0, 0.0)


# Rings, necklaces and trinkets (no worn model to color them by): one picture each, by item id.
JEWELS = {
    1222: ("signet", "#a8936a", "#5a4a32"),      # Tarnished Signet
    1264: ("signet", "#e2b657", "#7a5a2a"),      # Signet of the Quarry
    1315: ("signet", "#c8d0d8", "#4a6a3a"),      # Mirecross Signet
    1339: ("band", "#f0c860", "#fff0b0"),        # Mender's Band
    1228: ("thorn", "#6b5236", None),            # Hollow Thorn Band
    1254: ("thorn", "#7a5a3a", "#6a9a4a"),       # Thornwood Band
    1324: ("gem", "#8a8f96", "#7ac850"),         # Bloatback's Gullet Ring
    1362: ("gem", "#c8d0d8", "#a070e0"),         # Coven-Hunter's Ring
    1223: ("pendant", "#c8d0d8", "#7fd0f0"),     # Shard-Etched Pendant
    1352: ("pendant", "#8a8f96", "#6ad24a"),     # Rotshard Pendant
    1243: ("pearls", "#c8d0d8", "#f4e8db"),      # Pearl-Strung Pendant
    1273: ("amulet", "#e2b657", "#ff9a3a"),      # Shardcore Amulet
    1334: ("teeth", "#705038", "#ead9aa"),       # Ironjaw Tooth Necklace
    1226: ("moonshard", "#e2b657", "#a6e7f0"),   # Glinting Moonshard
    1240: ("lure", "#d84a3a", "#f4f0e0"),        # Pell's Lucky Lure
    1283: ("heart", "#e2b657", "#5aa8e8"),       # Heart of the Mere
    1365: ("heart", "#8a8f96", "#2f7a52"),       # Heart of Blackwater
    1323: ("eye", "#d8c8a0", "#9a5ae0"),         # Eye of the Sunken Coven
    1348: ("bone", "#e8dcc0", "#a070e0"),        # Hexbone Talisman
    1203: ("bracers", "#b8a06a", "#6a8a4a"),     # Reedwoven Bracers
    1393: ("signet", "#e2b657", "#a03a2a"),      # Signet of Amberwatch
    1395: ("pendant", "#c8d0d8", "#d07a3a"),     # Slate-Core Pendant
    1406: ("heart", "#b87333", "#e0782a"),       # Heart of the Mountain
    1407: ("band", "#8a8f96", "#d08a4a"),        # Band of the Old Seal
}


def jewel_icon(item_id):
    kind, metal_hex, accent_hex = JEWELS[item_id]
    mb = lp.MeshBuilder("Jewel")
    metal = lp.material("JewelMetal%d" % item_id, metal_hex)
    accent = lp.material("JewelAccent%d" % item_id, accent_hex or metal_hex)
    shine = lp.material("JewelShine", "#ffffff")
    dark = lp.material("JewelDark", "#2a2230")

    def loop(cx, cz, radius, thickness, mat, steps=18, depth=0.0):
        path = [((cx + math.sin(2 * math.pi * i / steps) * radius, depth, cz + math.cos(2 * math.pi * i / steps) * radius),
                 thickness) for i in range(steps + 1)]
        mb.tube(path, mat, sides=8, cap_a=False, cap_b=False)

    def gem(cx, cz, r, mat):
        mb.hull([(cx, -r * 0.9, cz), (cx - r, 0, cz), (cx + r, 0, cz), (cx, 0, cz + r * 1.2), (cx, 0, cz - r),
                 (cx, r * 0.5, cz)], mat)
        mb.sphere((cx - r * 0.3, -r * 0.8, cz + r * 0.35), r * 0.22, shine, segments=6, rings=4)

    def chain(bottom, top=0.96, width=0.34):
        mb.tube([((-width, 0.02, top), 0.018), ((-width * 0.55, 0.02, (top + bottom) / 2 + 0.06), 0.018),
                 ((0, 0.02, bottom), 0.018), ((width * 0.55, 0.02, (top + bottom) / 2 + 0.06), 0.018),
                 ((width, 0.02, top), 0.018)], metal, sides=5)

    if kind in ("signet", "band", "thorn", "gem"):
        loop(0, 0.38, 0.30, 0.07 if kind != "band" else 0.09, metal)
        if kind == "band":
            loop(0, 0.38, 0.30, 0.03, accent, depth=-0.075)
        elif kind == "signet":
            mb.frustum((0, 0.06, 0.74), (0, -0.07, 0.74), 0.16, 0.16, metal, sides=10)
            mb.frustum((0, -0.07, 0.74), (0, -0.085, 0.74), 0.11, 0.11, accent, sides=10)
        elif kind == "gem":
            for x in (-0.07, 0.07):
                mb.frustum((x, 0, 0.66), (x * 1.4, -0.04, 0.80), 0.025, 0.015, metal, sides=5)
            gem(0, 0.80, 0.13, accent)
        else:
            for i in range(9):
                a = 2 * math.pi * i / 9 + 0.2
                base = (math.sin(a) * 0.34, 0, 0.38 + math.cos(a) * 0.34)
                tip = (math.sin(a) * 0.48, -0.02, 0.38 + math.cos(a) * 0.48)
                mb.frustum(base, tip, 0.04, 0.0, metal, sides=5)
            if accent_hex:
                for a in (0.9, 3.6):
                    mb.sphere((math.sin(a) * 0.34, -0.06, 0.38 + math.cos(a) * 0.34), (0.09, 0.03, 0.05), accent, segments=6, rings=4)
    elif kind == "pendant":
        chain(0.48)
        mb.sphere((0, 0.0, 0.46), 0.04, metal, segments=6, rings=4)
        mb.hull([(0, -0.08, 0.40), (-0.13, 0, 0.30), (0.13, 0, 0.30), (0.08, 0, 0.08), (-0.08, 0, 0.08), (0, -0.05, 0.02),
                 (0, 0.06, 0.25)], accent)
        mb.hull([(0, -0.09, 0.40), (-0.13, -0.01, 0.30), (0, -0.06, 0.04)], shine)
    elif kind == "pearls":
        for i in range(13):
            t = i / 12
            x = -0.34 + 0.68 * t
            z = 0.96 - 0.52 * math.sin(math.pi * t)
            mb.sphere((x, 0, z), 0.045, accent, segments=6, rings=4)
        mb.sphere((0, -0.02, 0.30), 0.13, accent, segments=10, rings=7)
        mb.frustum((0, 0, 0.44), (0, 0, 0.40), 0.05, 0.05, metal, sides=6)
        mb.sphere((-0.04, -0.13, 0.35), 0.03, shine, segments=6, rings=4)
    elif kind == "amulet":
        chain(0.56)
        mb.frustum((0, 0.04, 0.32), (0, -0.05, 0.32), 0.24, 0.24, metal, sides=12)
        mb.frustum((0, -0.05, 0.32), (0, -0.06, 0.32), 0.18, 0.18, dark, sides=12)
        mb.sphere((0, -0.07, 0.32), 0.11, accent, segments=8, rings=6)
        mb.sphere((-0.04, -0.17, 0.36), 0.03, shine, segments=6, rings=4)
    elif kind == "teeth":
        mb.tube([((-0.40, 0, 0.94), 0.022), ((-0.26, 0, 0.62), 0.022), ((0, 0, 0.52), 0.022), ((0.26, 0, 0.62), 0.022),
                 ((0.40, 0, 0.94), 0.022)], metal, sides=5)
        for x, z, l in ((-0.24, 0.60, 0.20), (-0.12, 0.54, 0.26), (0, 0.52, 0.34), (0.12, 0.54, 0.26), (0.24, 0.60, 0.20)):
            mb.tube([((x, -0.01, z), 0.05), ((x * 1.05, -0.01, z - l * 0.6), 0.035), ((x * 1.15 + 0.02, -0.01, z - l), 0.004)],
                    accent, sides=6)
    elif kind == "moonshard":
        lo = lp.material("ShardDark", "#426a96")
        mb.hull([(-0.22, 0, 0.12), (0.18, 0, 0.08), (0.13, 0, 0.62), (-0.02, 0, 0.84), (0, -0.16, 0.40), (0, 0.16, 0.40)], lo)
        mb.hull([(-0.22, -0.01, 0.12), (0, -0.16, 0.40), (-0.02, -0.01, 0.84)], accent)
        for k in range(4):
            z = 0.20 + k * 0.14
            mb.tube([((-0.24, -0.02, z), 0.018), ((0, -0.18, z + 0.04), 0.018), ((0.22, -0.02, z + 0.08), 0.018)], metal, sides=5)
        loop(0, 0.92, 0.06, 0.02, metal, steps=10)
    elif kind == "lure":
        mb.sphere((-0.04, 0, 0.52), (0.34, 0.10, 0.15), accent, segments=10, rings=6)
        mb.sphere((-0.10, -0.02, 0.58), (0.26, 0.09, 0.08), metal, segments=10, rings=5)
        mb.sphere((-0.26, -0.10, 0.56), 0.035, dark, segments=6, rings=4)
        mb.hull([(0.28, 0, 0.52), (0.46, 0, 0.66), (0.46, 0, 0.38), (0.30, -0.03, 0.52)], metal)
        mb.tube([((0.0, 0, 0.38), 0.018), ((0.02, 0, 0.18), 0.018), ((0.14, 0, 0.12), 0.018), ((0.18, 0, 0.24), 0.012)],
                lp.material("LureHook", "#9aa4ae"), sides=5)
        loop(-0.40, 0.56, 0.05, 0.016, lp.material("LureHook", "#9aa4ae"), steps=8)
    elif kind == "heart":
        mb.sphere((-0.13, 0, 0.56), 0.18, accent, segments=10, rings=7)
        mb.sphere((0.13, 0, 0.56), 0.18, accent, segments=10, rings=7)
        mb.hull([(-0.30, 0, 0.54), (0.30, 0, 0.54), (0, 0, 0.12), (0, -0.14, 0.44), (0, 0.12, 0.44)], accent)
        mb.sphere((-0.16, -0.15, 0.62), 0.045, shine, segments=6, rings=4)
        mb.tube([((-0.10, 0.06, 0.70), 0.02), ((0, 0.06, 0.86), 0.02), ((0.10, 0.06, 0.70), 0.02)], metal, sides=5)
        loop(0, 0.90, 0.05, 0.018, metal, steps=10)
    elif kind == "eye":
        loop(0, 0.46, 0.30, 0.06, metal)
        mb.sphere((0, 0, 0.46), 0.25, lp.material("EyeWhite", "#efe8d8"), segments=12, rings=8)
        mb.sphere((0, -0.21, 0.46), (0.13, 0.04, 0.13), accent, segments=10, rings=6)
        mb.sphere((0, -0.25, 0.46), (0.05, 0.02, 0.09), dark, segments=8, rings=5)
        mb.sphere((0, -0.06, 0.62), (0.27, 0.22, 0.10), metal, segments=10, rings=5)
    elif kind == "bone":
        mb.tube([((-0.30, 0, 0.14), 0.06), ((0.30, 0, 0.76), 0.06)], metal, sides=8)
        for x, z in ((-0.30, 0.14), (0.30, 0.76)):
            mb.sphere((x - 0.05, 0, z + 0.05), 0.08, metal, segments=8, rings=5)
            mb.sphere((x + 0.05, 0, z - 0.05), 0.08, metal, segments=8, rings=5)
        mb.frustum((-0.06, 0, 0.39), (0.06, 0, 0.51), 0.085, 0.085, accent, sides=8)
        mb.tube([((0.0, -0.02, 0.45), 0.015), ((-0.18, -0.02, 0.70), 0.015), ((-0.10, -0.02, 0.92), 0.015)],
                lp.material("Cord", "#705038"), sides=5)
    elif kind == "bracers":
        for x in (-0.20, 0.20):
            mb.frustum((x, 0, 0.10), (x, 0, 0.84), 0.15, 0.17, metal, sides=10)
            for z in (0.24, 0.44, 0.64):
                mb.frustum((x, 0, z - 0.03), (x, 0, z + 0.03), 0.165, 0.165, accent, sides=10)
    return [mb.finish()]


for jewel_id in JEWELS:
    ICONS["ItemIcon" + str(jewel_id)] = (lambda jewel_id=jewel_id: jewel_icon(jewel_id), 25.0, 12.0)
ICONS["ItemIcon1227"] = (lambda: fang(charm=True), 0.0, 0.0)  # Wolf-Tooth Charm: the charm the quest's fangs make
ICONS["ItemIcon1380"] = (lambda: fang(charm=True), 0.0, 0.0)  # Rustbristle's Tusk Charm


def highland_item(item_id):
    """Amberfall's quest items: hide, copper ore, crated copper, a war-totem, written orders, a slate core, a piece of the seal."""
    mb = lp.MeshBuilder("HighlandItem")
    slate = lp.material("ItemSlate", "#5e6168")
    slate_light = lp.material("ItemSlateLight", "#878b94")
    copper = lp.material("ItemCopper", "#c8743a", metallic=0.6, roughness=0.45)
    copper_bright = lp.material("ItemCopperBright", "#f0a25a", metallic=0.7, roughness=0.35)
    wood = lp.material("ItemWood", "#8a6238")
    wood_dark = lp.material("ItemWoodDark", "#5e4128")
    bone = lp.material("ItemBone", "#e8dcc0")
    glow = lp.material("ItemCopperGlow", "#ff9a3a", emission=2.0)
    rng = random.Random(item_id)
    if item_id == 3019:  # a hide, pegged out flat: amber with darker stripes, the legs' flaps out at the corners
        sk = Sketch(mb)
        hide = lp.material("ItemHide", "#b0702e")
        dark = lp.material("ItemHideDark", "#6e4220")
        sk.poly([(0, 0.98), (0.12, 0.84), (0.22, 0.80), (0.44, 0.92), (0.34, 0.68), (0.30, 0.40), (0.44, 0.16), (0.24, 0.20),
                 (0.10, 0.04), (-0.10, 0.04), (-0.24, 0.20), (-0.44, 0.16), (-0.30, 0.40), (-0.34, 0.68), (-0.44, 0.92), (-0.22, 0.80),
                 (-0.12, 0.84)], hide)
        for z, w in ((0.66, 0.40), (0.50, 0.44), (0.34, 0.40)):
            sk.poly([(-w / 2, z - 0.03), (w / 2, z - 0.03), (w / 2 - 0.05, z + 0.03), (-w / 2 + 0.05, z + 0.03)], dark, 1)
    elif item_id == 3020:  # copper ore: a lump of slate with copper breaking out of it
        mb.hull([(rng.uniform(-0.34, 0.34), rng.uniform(-0.24, 0.24), rng.uniform(0.08, 0.62)) for _ in range(18)], slate)
        for _ in range(5):
            cx, cz = rng.uniform(-0.25, 0.25), rng.uniform(0.2, 0.6)
            mb.hull([(cx + rng.uniform(-0.09, 0.09), -0.22 + rng.uniform(-0.05, 0.03), cz + rng.uniform(-0.09, 0.09)) for _ in range(6)],
                    copper_bright if rng.random() < 0.4 else copper)
    elif item_id == 3021:  # a crate of copper ore, its lid off
        mb.box((0, 0, 0.32), (0.74, 0.6, 0.56), wood, top=(1.04, 1.04))
        for z in (0.14, 0.50):
            mb.box((0, -0.31, z), (0.78, 0.04, 0.07), wood_dark)
        mb.hull([(rng.uniform(-0.32, 0.32), rng.uniform(-0.26, 0.26), 0.6 + rng.uniform(0.0, 0.2)) for _ in range(14)]
                + [(-0.34, -0.28, 0.58), (0.34, -0.28, 0.58), (-0.34, 0.28, 0.58), (0.34, 0.28, 0.58)], copper)
    elif item_id == 3022:  # an orc war-totem: a stick with a skull, feathers and a slate charm
        mb.tube([((0.05, 0, 0.0), 0.04), ((0.0, 0, 0.62), 0.035)], wood_dark, sides=6)
        mb.sphere((0, -0.02, 0.74), (0.14, 0.12, 0.13), bone, segments=8, rings=6)
        for x in (-0.05, 0.05):
            mb.sphere((x, -0.12, 0.76), 0.03, lp.material("ItemDark", "#2a2230"), segments=6, rings=4)
        for x, tilt in ((-0.14, -0.4), (0.14, 0.4)):
            mb.hull([(x, 0, 0.60), (x + tilt * 0.4, 0, 0.30), (x + tilt * 0.25, -0.02, 0.32), (x + tilt * 0.1, 0, 0.58)], lp.material("ItemFeather", "#a03a2a"))
        mb.box((0, -0.03, 0.40), (0.14, 0.04, 0.16), slate_light)
    elif item_id == 3023:  # written orders: a scroll tied with a red seal
        paper = lp.material("ItemPaper", "#e8dcb8")
        mb.box((0, 0, 0.42), (0.56, 0.03, 0.52), paper)
        for z in (0.16, 0.68):
            mb.frustum((-0.32, 0, z), (0.32, 0, z), 0.07, 0.07, paper, sides=10)
        for z in (0.30, 0.40, 0.50):
            mb.box((-0.04, -0.02, z), (0.38, 0.01, 0.025), lp.material("ItemInk", "#3a2a1a"))
        mb.frustum((0.16, -0.03, 0.24), (0.16, -0.06, 0.24), 0.07, 0.07, lp.material("ItemSealWax", "#b02a22"), sides=10)
    elif item_id == 3024:  # a slate core: slate with copper glowing in its cracks
        mb.hull([(rng.uniform(-0.32, 0.32), rng.uniform(-0.28, 0.28), rng.uniform(0.1, 0.7)) for _ in range(20)], slate)
        mb.sphere((0, -0.2, 0.42), 0.12, glow, segments=8, rings=6)
        for a in (0.3, 2.2, 4.1):
            mb.tube([((0, -0.24, 0.42), 0.02), ((math.cos(a) * 0.26, -0.26, 0.42 + math.sin(a) * 0.24), 0.012)], copper_bright, sides=4)
    elif item_id == 3025:  # a piece of the seal: carved slate with a glowing rune
        mb.hull([(-0.36, -0.06, 0.06), (0.30, -0.06, 0.10), (0.40, -0.06, 0.62), (0.10, -0.06, 0.86), (-0.30, -0.06, 0.70),
                 (-0.36, 0.08, 0.06), (0.30, 0.08, 0.10), (0.40, 0.08, 0.62), (0.10, 0.08, 0.86), (-0.30, 0.08, 0.70)], slate_light)
        for z in (0.24, 0.62):
            mb.box((0.0, -0.08, z), (0.5, 0.02, 0.03), slate)
        mb.box((0.0, -0.08, 0.44), (0.05, 0.02, 0.26), glow)
        mb.box((0.0, -0.08, 0.44), (0.20, 0.02, 0.05), glow)
    elif item_id == 3026:  # a sack of oats, tied at the neck, a few grains spilt in front
        burlap = lp.material("ItemBurlap", "#b39a68")
        burlap_dark = lp.material("ItemBurlapDark", "#8a7448")
        oats = lp.material("ItemOats", "#e6c766")
        mb.sphere((0, 0, 0.34), (0.32, 0.26, 0.32), burlap, segments=10, rings=7)
        mb.frustum((0, 0, 0.58), (0, 0, 0.74), 0.13, 0.09, burlap, sides=10)
        mb.frustum((0, 0, 0.62), (0, 0, 0.66), 0.145, 0.145, burlap_dark, sides=10)
        mb.sphere((0, 0, 0.8), (0.12, 0.1, 0.07), oats, segments=8, rings=4)
        for _ in range(9):
            mb.sphere((rng.uniform(-0.3, 0.3), rng.uniform(-0.34, -0.22), rng.uniform(0.02, 0.08)), (0.035, 0.02, 0.018), oats, segments=5, rings=3)
    return [mb.finish()]


for highland_id in (3019, 3020, 3021, 3022, 3023, 3024, 3025, 3026):
    ICONS["ItemIcon" + str(highland_id)] = (lambda highland_id=highland_id: highland_item(highland_id), 20.0, 14.0)


def pony_head():
    """The Coppergate pit pony (its whistle and the summoning): a chestnut head in profile, dark mane, the copper-red bridle."""
    mb = lp.MeshBuilder("PonyHead")
    sk = Sketch(mb)
    coat = lp.material("PonyCoat", "#9a5a30")
    coat_light = lp.material("PonyCoatLight", "#c98a52")
    mane = lp.material("PonyMane", "#2e2018")
    bridle = lp.material("PonyBridle", "#a8361e")
    brass = lp.material("PonyBrass", "#e0b44a")
    dark = lp.material("PonyEye", "#160e0a")
    sk.poly([(0.42, 0.06), (0.46, 0.42), (0.36, 0.72), (0.26, 0.86), (0.12, 0.88), (0.30, 0.74), (0.38, 0.42), (0.32, 0.06)], mane, 0)
    sk.poly([(0.30, 0.04), (0.38, 0.40), (0.30, 0.70), (0.22, 0.84), (0.25, 0.99), (0.12, 0.85), (0.02, 0.80), (-0.18, 0.64),
             (-0.36, 0.42), (-0.44, 0.31), (-0.41, 0.22), (-0.28, 0.21), (-0.12, 0.30), (0.02, 0.30), (0.0, 0.04)], coat, 1)
    sk.poly([(-0.36, 0.42), (-0.44, 0.31), (-0.41, 0.22), (-0.28, 0.21), (-0.24, 0.30), (-0.30, 0.40)], coat_light, 2)
    sk.poly([(0.10, 0.84), (0.16, 0.80), (0.04, 0.70), (-0.02, 0.74)], mane, 2)
    sk.circle(-0.04, 0.62, 0.035, dark, 3)
    sk.circle(-0.38, 0.30, 0.018, dark, 3)
    sk.line((-0.06, 0.74), (-0.16, 0.30), 0.035, bridle, 3)
    sk.line((-0.34, 0.44), (-0.12, 0.52), 0.035, bridle, 3)
    sk.line((-0.06, 0.60), (0.12, 0.66), 0.035, bridle, 3)
    sk.circle(-0.12, 0.40, 0.03, brass, 4)
    return [mb.finish()]


def copper_material(item_id):
    """Crafting materials: copper ore (slate with copper breaking out of it) and a smelted copper bar."""
    mb = lp.MeshBuilder("CopperMaterial")
    rng = random.Random(item_id)
    copper = lp.material("CraftCopper", "#c8743a", metallic=0.6, roughness=0.45)
    copper_bright = lp.material("CraftCopperBright", "#f0a25a", metallic=0.7, roughness=0.35)
    if item_id == 7001:
        slate = lp.material("CraftSlate", "#5e6168")
        mb.hull([(rng.uniform(-0.3, 0.3), rng.uniform(-0.22, 0.22), rng.uniform(0.1, 0.55)) for _ in range(16)], slate)
        for _ in range(7):
            cx, cz = rng.uniform(-0.24, 0.24), rng.uniform(0.18, 0.52)
            mb.hull([(cx + rng.uniform(-0.1, 0.1), -0.2 + rng.uniform(-0.06, 0.03), cz + rng.uniform(-0.1, 0.1)) for _ in range(6)],
                    copper_bright if rng.random() < 0.5 else copper)
    else:
        # A trapezoid ingot, its top a little brighter, a stamp in it.
        mb.hull([(x * w, y * d, z) for z, w, d in ((0.18, 0.42, 0.2), (0.5, 0.34, 0.13)) for x in (-1, 1) for y in (-1, 1)], copper)
        mb.box((0, -0.06, 0.5), (0.5, 0.18, 0.02), copper_bright)
        mb.box((0, -0.1, 0.52), (0.12, 0.04, 0.02), lp.material("CraftStamp", "#8a4a22"))
    return [mb.finish()]


def forge_work():
    """Making something at a forge (the recipes' cast): a hammer over an anvil, sparks flying."""
    mb = lp.MeshBuilder("ForgeWork")
    sk = Sketch(mb)
    iron = lp.material("ForgeIron", "#5a5e66")
    iron_light = lp.material("ForgeIronLight", "#8a909a")
    wood = lp.material("ForgeWood", "#8a6238")
    spark = lp.material("ForgeSpark", "#ffb64a", emission=2.0)
    sk.poly([(-0.42, 0.42), (0.30, 0.42), (0.42, 0.50), (0.18, 0.50), (0.10, 0.34), (-0.18, 0.34), (-0.30, 0.50), (-0.42, 0.50)], iron, 0)
    sk.poly([(-0.16, 0.34), (0.08, 0.34), (0.14, 0.12), (0.24, 0.06), (-0.32, 0.06), (-0.22, 0.12)], iron, 0)
    sk.poly([(-0.42, 0.48), (0.30, 0.48), (0.40, 0.52), (-0.42, 0.52)], iron_light, 1)
    sk.line((0.38, 0.96), (0.02, 0.66), 0.06, wood, 2)
    sk.poly([(-0.12, 0.62), (0.08, 0.80), (0.16, 0.72), (-0.04, 0.54)], iron_light, 3)
    for x, z, r in ((-0.30, 0.66, 0.035), (-0.18, 0.74, 0.03), (0.22, 0.62, 0.03), (-0.36, 0.58, 0.025), (0.30, 0.70, 0.025)):
        sk.circle(x, z, r, spark, 4)
    return [mb.finish()]


ICONS["ItemIcon7001"] = (lambda: copper_material(7001), 20.0, 14.0)
ICONS["ItemIcon7002"] = (lambda: copper_material(7002), 20.0, 18.0)
ICONS["SpellIcon520"] = (forge_work, 0.0, 0.0)
ICONS["ItemIcon6002"] = (pony_head, 0.0, 0.0)
ICONS["SpellIcon514"] = (pony_head, 0.0, 0.0)


def render(name):
    builder, yaw, pitch = ICONS[name]
    lp.reset_scene()
    scene = bpy.context.scene
    objects = builder()
    bpy.context.view_layer.update()

    scene.render.engine = "BLENDER_WORKBENCH"
    scene.display.shading.light = "STUDIO"
    scene.display.shading.color_type = "MATERIAL"
    scene.display.shading.show_object_outline = True
    scene.display.shading.object_outline_color = (0.05, 0.035, 0.02)
    scene.display.render_aa = "16"
    scene.view_settings.view_transform = "Standard"
    scene.view_settings.exposure = 0.45
    scene.render.film_transparent = True
    scene.render.resolution_x = SIZE
    scene.render.resolution_y = SIZE
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"

    lo = Vector((1e9, 1e9, 1e9))
    hi = Vector((-1e9, -1e9, -1e9))
    for obj in objects:
        for corner in obj.bound_box:
            p = obj.matrix_world @ Vector(corner)
            lo = Vector(map(min, lo, p))
            hi = Vector(map(max, hi, p))
    center = (lo + hi) / 2
    size = max(hi.x - lo.x, hi.z - lo.z, 0.1)
    cam_data = bpy.data.cameras.new("IconCam")
    cam_data.type = "ORTHO"
    cam_data.ortho_scale = size * 1.3  # room for the outline
    cam = bpy.data.objects.new("IconCam", cam_data)
    scene.collection.objects.link(cam)
    y, p = math.radians(yaw), math.radians(pitch)
    direction = Vector((math.sin(y) * math.cos(p), -math.cos(y) * math.cos(p), math.sin(p)))
    cam.location = center + direction * 10
    cam.rotation_euler = (-direction).to_track_quat("-Z", "Y").to_euler()
    scene.camera = cam

    os.makedirs(OUT_DIR, exist_ok=True)
    path = os.path.join(OUT_DIR, name + ".png")
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
    add_outline(path)
    print("[icons] " + path)


def add_outline(path):
    """Puts a dark rim of OUTLINE_PX pixels around the icon's shape."""
    img = bpy.data.images.load(path)
    w, h = img.size
    px = np.array(img.pixels[:], dtype=np.float32).reshape(h, w, 4)
    alpha = px[:, :, 3]
    grown = alpha.copy()
    for dy in range(-OUTLINE_PX, OUTLINE_PX + 1):
        for dx in range(-OUTLINE_PX, OUTLINE_PX + 1):
            if dx * dx + dy * dy <= OUTLINE_PX * OUTLINE_PX:
                grown = np.maximum(grown, np.roll(np.roll(alpha, dy, 0), dx, 1))
    a = alpha[:, :, None]
    out_a = a + grown[:, :, None] * (1 - a)
    rgb = (px[:, :, :3] * a + np.array(OUTLINE, dtype=np.float32) * grown[:, :, None] * (1 - a)) / np.maximum(out_a, 1e-4)
    img.pixels = np.concatenate([rgb, out_a], axis=2).ravel()
    img.filepath_raw = path
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    names = argv or list(ICONS)
    unknown = [n for n in names if n not in ICONS]
    if unknown:
        print("Unknown icons: " + ", ".join(unknown) + ". Known: " + ", ".join(ICONS))
        sys.exit(1)
    for name in names:
        render(name)


main()
