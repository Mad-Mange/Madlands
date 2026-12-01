"""
Static props for building zones: village buildings, camp clutter, ruins, slag and crystals (nature is in
nature.py). Origin at the base center, meters, +Z up, the front faces -Y. Colliders are chosen by the map
builder (ZoneProps.cs).
"""

import math
import random

from mathutils import Vector

import lowpoly as lp
import sculpt as sc

PALETTE = {
    "Bark": "#6b4a2f", "BarkGray": "#7d7468", "Leaves": "#46752f", "LeavesDark": "#335a26", "LeavesLight": "#6a9a3c",
    "Pine": "#2f5a36", "PineDark": "#244a2c", "PineLight": "#3d6e3e", "Blossom": "#e8e0c0", "Stone": "#8d8a83", "StoneDark": "#6c6a64", "Moss": "#5b7a3c",
    "Wood": "#8a6238", "WoodDark": "#5e4128", "Plank": "#a57d4c", "Thatch": "#b99a54", "Plaster": "#ddd2b6",
    "Canvas": "#cbb68b", "CanvasRed": "#9a3b2e", "Banner": "#2f4f9a", "Metal": "#8f959d", "Reed": "#8a9a4a",
    "ReedTop": "#6b5232", "MushroomCap": "#b5442e", "MushroomStem": "#e6dcc0", "Water": "#3d6a7a",
}


def mats():
    """Every palette material plus the glowing ones, created on first use."""
    m = {name: lp.material(name, color) for name, color in PALETTE.items()}
    m["FireGlow"] = lp.material("FireGlow", "#ffa03a", emission=3.0)
    m["LanternGlow"] = lp.material("LanternGlow", "#ffd27a", emission=2.5)
    m["CrystalGlow"] = lp.material("CrystalGlow", "#30c8ec", emission=2.0)
    return m


def blob(mb, center, radius, mat, rng, points=14, squash=1.0):
    """A lumpy convex blob (tree crowns, bushes, rocks)."""
    pts = []
    for _ in range(points):
        theta = rng.uniform(0, 2 * math.pi)
        z = rng.uniform(-1, 1)
        r = math.sqrt(1 - z * z)
        k = rng.uniform(0.8, 1.1)
        pts.append((center[0] + radius * r * math.cos(theta) * k, center[1] + radius * r * math.sin(theta) * k, center[2] + radius * z * k * squash))
    mb.hull(pts, mat)


def _above(shape, z):
    """The part of a shape above height z: what is buried is never drawn."""
    return sc.intersect(shape, sc.box((0, 0, z + 50), (50, 50, 50)))


def _slag_mats():
    return {
        "Crust": lp.material("SlagCrust", "#2e2a2b"),
        "CrustLight": lp.material("SlagCrustLight", "#4a4240"),
        "Glow": lp.material("LavaGlow", "#b8300a", emission=3.0),
        "Hot": lp.material("LavaGlowHot", "#ff8a2a", emission=3.5),
    }


def slag_pool():
    """
    A pool of molten slag: a lumpy rim of black crust with glowing cracks around a sunken middle that
    glows hotter toward its heart, crust plates and bubbles floating on it (only a look: no collider).
    """
    rng = random.Random(31)
    m = _slag_mats()
    mb = lp.MeshBuilder("SlagPool")
    segments, around = lp.res(36, 12), [rng.uniform(0, 2 * math.pi) for _ in range(3)]

    def edge(a):
        """Where the molten middle ends at angle a."""
        return 1.75 + 0.22 * math.sin(2 * a + around[0]) + 0.12 * math.sin(3 * a + around[1])

    # Rings out from the middle: the melt, the inner slope of the rim, its crest, its outer foot and a skirt
    # reaching into the ground, so the rim sits down on a slope too.
    profile = [(0.0, 0.13), (0.45, 0.135), (0.8, 0.14), (0.98, 0.15), (1.08, 0.27), (1.2, 0.37), (1.34, 0.26), (1.55, -0.06), (1.62, -0.4)]
    rows = [[(0.0, 0.0, 0.13)]]
    for f, z in profile[1:]:
        row = []
        for i in range(segments):
            a = 2 * math.pi * i / segments
            r = edge(a) * f
            lift = rng.uniform(-0.04, 0.06) if 1.0 < f < 1.5 else 0.0
            row.append((math.cos(a) * r, math.sin(a) * r, z + lift))
        rows.append(row)
    cracks = [rng.uniform(0, 2 * math.pi) for _ in range(5)]

    def material_at(c):
        a = math.atan2(c.y, c.x)
        f = math.hypot(c.x, c.y) / edge(a)
        if f < 0.55:
            return m["Hot"]
        if f < 0.99:
            return m["Glow"]
        # Cracks run out across the rim from the melt.
        if f < 1.3 and any(abs(math.remainder(a - k, 2 * math.pi)) < 0.07 for k in cracks):
            return m["Glow"]
        return m["CrustLight"] if c.z > 0.31 else m["Crust"]
    sc.grid_mesh(mb, rows, m["Crust"], None, closed=True, smooth=False, material_at=material_at,
                 inside=lambda p: (p[0] * 0.5, p[1] * 0.5, -1.0))
    # Crust plates drifting on the melt, and a few bubbles.
    for _ in range(5):
        a, r = rng.uniform(0, 2 * math.pi), rng.uniform(0.3, 1.2)
        cx, cy, size = math.cos(a) * r, math.sin(a) * r, rng.uniform(0.18, 0.34)
        rim = [(cx + math.cos(b) * size * rng.uniform(0.6, 1.0), cy + math.sin(b) * size * rng.uniform(0.6, 1.0))
               for b in [2 * math.pi * k / 6 + rng.uniform(-0.3, 0.3) for k in range(6)]]
        mb.hull([(x, y, 0.125) for x, y in rim] + [(x * 0.9 + cx * 0.1, y * 0.9 + cy * 0.1, rng.uniform(0.16, 0.2)) for x, y in rim],
                m["Crust"])
    for _ in range(4):
        a, r = rng.uniform(0, 2 * math.pi), rng.uniform(0.2, 1.3)
        mb.sphere((math.cos(a) * r, math.sin(a) * r, 0.13), (0.09, 0.09, 0.06), m["Hot"], segments=6, rings=3)
    return mb.finish()


def slag_rock():
    """A heap of black slag in broad facets, its top faces dusted grey, veins of glowing melt running down it."""
    rng = random.Random(37)
    m = _slag_mats()
    mb = lp.MeshBuilder("SlagRock")
    heap = sc.union(sc.ellipsoid((0.0, 0.0, 0.35), (1.1, 1.0, 1.25)), sc.ellipsoid((0.85, 0.35, 0.1), (0.75, 0.7, 0.75)),
                    sc.ellipsoid((-0.75, -0.35, 0.05), (0.65, 0.6, 0.6)), sc.ellipsoid((0.15, -0.1, 1.15), (0.55, 0.5, 0.55)), k=0.35)
    rock = _above(sc.lumpy(heap, 0.13, 0.8, 37), -0.3)
    star = sc.Star(rock, (0.0, 0.0, 0.4), limit=3.0)
    sc.star_mesh(mb, star, m["Crust"], None, lp.res(15, 7), lp.res(24, 9), smooth=False,
                 material_at=lambda c: m["CrustLight"] if star.normal(c).z > 0.88 else None)
    # Veins: paths over the surface from near the top down to the ground, wandering and forking, half sunk in it.
    for k in range(6):
        t = 2 * math.pi * k / 6 + rng.uniform(-0.4, 0.4)
        theta = rng.uniform(0.25, 0.6)
        dirs = []
        while theta < 1.75:
            dirs.append(sc.direction(theta, t))
            theta += 0.16
            t += rng.uniform(-0.22, 0.22)
        pts = star.points(dirs, -0.012)
        widths = [0.075 * (1.0 - 0.45 * i / len(pts)) for i in range(len(pts))]
        mb.tube(list(zip(pts, widths)), m["Glow"], sides=lp.res(4, 3))
        fork = len(pts) // 2
        branch = star.points([sc.direction(1.0 + 0.16 * i, t + 0.35 + 0.1 * i) for i in range(4)], -0.012)
        mb.tube(list(zip([pts[fork]] + branch, [0.055, 0.045, 0.04, 0.03, 0.02])), m["Glow"], sides=lp.res(4, 3))
    return mb.finish()


def beast_skull():
    """
    The bleached skull of something enormous, half sunk in the ground (the map buries it 0.6 m deep):
    a domed brain case with a crest, heavy brows over deep eye sockets, cheekbones, a long snout with
    nostrils, fangs along the jaw, one great horn sweeping back and the other broken off.
    """
    bone = lp.material("Bone", "#ddd7c3")
    shadow = lp.material("BoneShadow", "#aaa290")
    dark = lp.material("SocketDark", "#2c2829")
    horn = lp.material("Horn", "#c4b89a")
    mb = lp.MeshBuilder("BeastSkull")
    g = 0.6  # the ground once buried
    eyes = [((x, -0.62, g + 1.0), 0.32) for x in (-0.6, 0.6)]
    nostrils = [((x, -2.42, g + 0.66), 0.14) for x in (-0.16, 0.16)]
    temples = [((x, 0.3, g + 0.95), 0.27) for x in (-1.05, 1.05)]
    skull = sc.union(
        sc.ellipsoid((0, 0.45, g + 0.75), (1.05, 1.05, 0.85)),
        sc.cone((0, -0.2, g + 1.45), (0, 1.25, g + 1.3), 0.16, 0.1),
        sc.cone((-0.8, -0.45, g + 1.15), (0.8, -0.45, g + 1.15), 0.2),
        sc.cone((-0.28, -0.5, g + 0.75), (-0.2, -2.3, g + 0.55), 0.55, 0.3),
        sc.cone((0.28, -0.5, g + 0.75), (0.2, -2.3, g + 0.55), 0.55, 0.3),
        sc.cone((-0.95, 0.05, g + 0.55), (-0.62, -1.1, g + 0.45), 0.17),
        sc.cone((0.95, 0.05, g + 0.55), (0.62, -1.1, g + 0.45), 0.17), k=0.25)
    solid = skull
    skull = sc.carve(skull, *[sc.sphere(c, r) for c, r in eyes + temples], k=0.06)
    skull = sc.carve(skull, *[sc.ellipsoid(c, (r * 0.9, r, r * 0.85)) for c, r in nostrils], k=0.03)
    skull = _above(sc.lumpy(skull, 0.02, 0.5, 5), g - 0.25)

    sc.star_mesh(mb, sc.Star(skull, (0, -0.25, g + 0.7), limit=4.0), bone, None, lp.res(26, 10), lp.res(40, 14), smooth=False,
                 material_at=lambda c: shadow if c.z < g + 0.15 else None)
    # Darkness at the bottom of the sockets and nostrils, showing only through the holes.
    for c, r in eyes + nostrils + temples:
        sc.lining(mb, solid, c, r * 0.9, dark, None, (0, 0.3, g + 0.8), lp.res(5, 3), lp.res(8, 5))
    # Fangs hang from the jaw line down into the ground: long ones at the front corners.
    for sx in (-1, 1):
        for i in range(6):
            y = -2.2 + i * 0.27
            x = sx * (0.36 + i * 0.05)
            top = g + 0.42 + i * 0.03
            length = 0.5 if i == 1 else 0.3 - i * 0.02
            mb.frustum((x, y, top), (x * 0.97, y - 0.04, top - length), 0.075 if i == 1 else 0.055, 0.008, bone, sides=lp.res(5, 4))
    # One horn sweeps back and up in a curl, ridged all along; the other is a broken stump.
    curl = [Vector(p) for p in ((0.75, 0.15, g + 1.25), (1.35, 0.45, g + 1.65), (1.75, 1.05, g + 2.1), (1.7, 1.75, g + 2.65),
                                (1.35, 2.15, g + 3.0))]
    for sx, reach in ((1, 1.0), (-1, 0.32)):
        count = max(3, int(round(lp.res(14, 6) * reach)))
        path, radii = [], []
        for i in range(count + 1):
            u = reach * i / count
            k = min(int(u * (len(curl) - 1)), len(curl) - 2)
            f = u * (len(curl) - 1) - k
            p = curl[k].lerp(curl[k + 1], f)
            path.append((p.x * sx, p.y, p.z))
            ridge = 1.0 + (0.1 if i % 2 else 0.0)
            radii.append((0.3 - 0.27 * u) * ridge)
        sc.sweep_mesh(mb, sc.chain(path, radii), path, lp.res(8, 5), horn, None, smooth=False,
                      material_at=lambda c: shadow if c.z < g + 1.45 else None)
    return mb.finish()


def crystal_cluster(name="CrystalCluster", glow=None, tip=("CrystalGlowTip", "#9af0ff"), seed=11):
    """
    Shard crystals breaking out of a dark rock: six-sided crystals fanning out from its middle, the
    tall ones in the center, little ones around its foot; their points glow brighter than their sides.
    `glow` and `tip` are (material name, color) of the crystals' sides and points (the shard's cyan by default).
    """
    rng = random.Random(seed)
    m = mats()
    mb = lp.MeshBuilder(name)
    side_mat = lp.material(glow[0], glow[1], emission=2.0) if glow else m["CrystalGlow"]
    tip_mat = lp.material(tip[0], tip[1], emission=2.5)
    base = _above(sc.lumpy(sc.ellipsoid((0, 0, -0.05), (1.0, 0.9, 0.5)), 0.06, 0.6, 11), -0.35)
    sc.star_mesh(mb, sc.Star(base, (0, 0, 0.0), limit=2.0), m["StoneDark"], None, lp.res(8, 4), lp.res(16, 8), smooth=False,
                 material_at=lambda c: m["Stone"] if c.z > 0.22 else None)

    def crystal(x, y, height, radius, tilt):
        """A six-sided crystal from (x, y) in the rock, leaning by `tilt` (dx, dy per meter up)."""
        sides = 6
        twist = rng.uniform(0, math.pi)
        body = height * rng.uniform(0.68, 0.8)
        verts = []
        for z, r in ((-0.15, radius), (body, radius * 0.92)):
            for i in range(sides):
                a = twist + 2 * math.pi * i / sides
                verts.append((x + tilt[0] * z + math.cos(a) * r, y + tilt[1] * z + math.sin(a) * r * 0.9, z))
        verts.append((x + tilt[0] * height, y + tilt[1] * height, height))
        side_faces = [(i, (i + 1) % sides, sides + (i + 1) % sides, sides + i) for i in range(sides)]
        tip_faces = [(sides + i, sides + (i + 1) % sides, 2 * sides) for i in range(sides)]
        mb.add_faces(verts, {side_mat: side_faces, tip_mat: tip_faces}, closed=True)

    for k in range(8):
        a = 2 * math.pi * k / 8 + rng.uniform(-0.3, 0.3)
        d = 0.15 + 0.4 * (k % 3) / 2
        x, y = math.cos(a) * d, math.sin(a) * d
        lean = 0.25 + d * 0.6
        crystal(x, y, rng.uniform(1.4, 2.1) * (1.0 - d * 0.6), rng.uniform(0.13, 0.2), (math.cos(a) * lean, math.sin(a) * lean))
    for _ in range(6):
        a = rng.uniform(0, 2 * math.pi)
        d = rng.uniform(0.55, 0.85)
        crystal(math.cos(a) * d, math.sin(a) * d, rng.uniform(0.35, 0.6), rng.uniform(0.05, 0.08), (math.cos(a) * 0.7, math.sin(a) * 0.7))
    return mb.finish()


def rotshard_cluster():
    """
    The rot-shard of Blackwater (docs/zones/rotwood.md): the same crystal grown sickly green out of the marsh, where the
    piece of the fallen shard poisons the water. Big as a landmark, small as the growths gathered round the Gorging Pit.
    """
    return crystal_cluster("RotshardCluster", glow=("RotshardGlow", "#4fd23a"), tip=("RotshardGlowTip", "#d2ff7a"), seed=23)


# ---------------------------------------------------------------- village

def palisade():
    """
    A stretch of palisade: stakes of barked logs of uneven height with pale sharpened tips, lashed with rope
    to two rails behind them, braced by props leaning against the inside.
    """
    m = mats()
    mb = lp.MeshBuilder("Palisade")
    rng = random.Random(2)
    rope = lp.material("Rope", "#a88a5a")
    n = 9
    for i in range(n):
        x = -2.0 + i * 4.0 / (n - 1) + rng.uniform(-0.03, 0.03)
        h = 3.2 + rng.uniform(-0.3, 0.3)
        r = 0.23 + rng.uniform(-0.02, 0.02)
        lean = rng.uniform(-0.04, 0.04)
        mb.tube([((x, 0, -0.5), r), ((x + lean * 0.5, 0, h * 0.5), r * 0.98), ((x + lean, 0, h), r * 0.95)], m["Wood"] if i % 3 else m["WoodDark"], sides=7)
        mb.frustum((x + lean, 0, h), (x + lean * 1.1, 0, h + 0.55), r * 0.95, 0.01, m["Plank"], sides=7)
        for z in (0.8, 2.2):
            mb.frustum((x, 0, z - 0.06), (x, 0, z + 0.06), r + 0.015, r + 0.015, rope, sides=7)
    for z in (0.8, 2.2):
        mb.tube([((-2.2, 0.3, z), 0.1), ((2.2, 0.3, z), 0.1)], m["WoodDark"], sides=6)
    for x in (-1.0, 1.0):
        mb.tube([((x, 1.4, -0.1), 0.08), ((x, 0.36, 2.2), 0.07)], m["WoodDark"], sides=5)
    return mb.finish()


def gate():
    """
    Mirewatch's gate: two towers of three bound logs, a double lintel under a little shingled roof whose
    bargeboards curl into horns like the grove houses', the banner of the village, and two lanterns.
    """
    m = mats()
    mb = lp.MeshBuilder("Gate")
    rope = lp.material("Rope", "#a88a5a")
    slate = lp.material("Slate", "#4f6a65")
    slate_light = lp.material("SlateLight", "#5d7a74")
    iron = lp.material("Iron", "#2d2a28")
    for x in (-2.2, 2.2):
        for dx, dy, h in ((0.0, 0.0, 4.45), (0.3 if x > 0 else -0.3, -0.18, 4.0), (0.3 if x > 0 else -0.3, 0.18, 4.15)):
            r = 0.3 if dx == 0 else 0.2
            mb.tube([((x + dx, dy, -0.5), r), ((x + dx, dy, h), r * 0.93)], m["Wood"] if dx == 0 else m["WoodDark"], sides=7)
            mb.frustum((x + dx, dy, h), (x + dx, dy, h + 0.5), r * 0.93, 0.01, m["Plank"], sides=7)
        for z in (0.6, 2.4, 3.6):
            mb.tube([((x + (0.15 if x > 0 else -0.15), 0, z), (0.36, 0.38)), ((x + (0.15 if x > 0 else -0.15), 0, z + 0.12), (0.36, 0.38))], rope, sides=8)
    for z, r in ((3.85, 0.2), (4.3, 0.18)):
        mb.tube([((-2.75, 0, z), r), ((2.75, 0, z), r)], m["WoodDark"], sides=7)
    for side in (-1, 1):
        mb.tube([((side * 2.0, -0.05, 3.0), 0.09), ((side * 1.2, -0.05, 3.8), 0.08)], m["WoodDark"], sides=5)
    # The roof over the lintel, its bargeboards curling up at both ends.
    for side in (-1, 1):
        for k in range(3):
            t0, t1 = k / 3, min(1.0, (k + 1) / 3 + 0.08)
            z0, z1 = 5.15 - 0.6 * t0, 5.15 - 0.6 * t1
            y0, y1 = side * 0.75 * t0, side * 0.75 * t1
            mb.box((0, (y0 + y1) / 2, (z0 + z1) / 2 + 0.02), (6.0 - 0.15 * k, abs(y1 - y0) + 0.04, 0.09), slate if k % 2 == 0 else slate_light,
                   rotation=(side * -math.degrees(math.atan2(0.6, 0.75)), 0, 0))
    mb.tube([((-3.05, 0, 5.2), 0.1), ((3.05, 0, 5.2), 0.1)], m["WoodDark"], sides=6)
    for x in (-3.05, 3.05):
        f = 1 if x > 0 else -1
        for side in (-1, 1):
            mb.tube([((x, side * 0.8, 4.5), 0.1), ((x, 0, 5.25), 0.09), ((x + f * 0.25, -side * 0.3, 5.8), 0.06), ((x + f * 0.45, -side * 0.35, 6.1), 0.02)],
                    m["WoodDark"], sides=5)
    # The banner hanging from the lintel (above the path: the navmesh needs 2 m of headroom under it, scaled and
    # sunk as HollowmereBuilder places the gate), and the lanterns.
    mb.add([(-0.8, -0.24, 4.1), (0.8, -0.24, 4.1), (0.8, -0.24, 3.35), (0.0, -0.24, 3.1), (-0.8, -0.24, 3.35)], [(0, 1, 2, 3, 4)], m["Banner"], double_sided=True)
    mb.tube([((-0.85, -0.25, 4.12), 0.035), ((0.85, -0.25, 4.12), 0.035)], m["WoodDark"], sides=5)
    mb.hull([(x, -0.26, z) for x, z in ((0, 3.9), (0.2, 3.7), (0, 3.45), (-0.2, 3.7))] + [(0, -0.29, 3.7)], m["Thatch"])
    for x in (-2.2, 2.2):
        top = (x, -0.45, 3.2)
        mb.tube([((x, -0.25, 3.3), 0.025), (top, 0.025)], iron, sides=4)
        mb.frustum(top, (top[0], top[1], top[2] - 0.1), 0.04, 0.12, iron, sides=6)
        mb.box((top[0], top[1], top[2] - 0.26), (0.17, 0.17, 0.24), m["LanternGlow"])
        mb.frustum((top[0], top[1], top[2] - 0.38), (top[0], top[1], top[2] - 0.44), 0.11, 0.04, iron, sides=6)
    return mb.finish()


def tent():
    """
    A canvas ridge tent: the cloth sags between the poles and flares at the hem, the front flaps are tied
    back from a dark opening, a seam runs down each slope, guy ropes run out to stakes.
    """
    m = mats()
    mb = lp.MeshBuilder("Tent")
    w, d, h = 3.6, 2.8, 2.4
    hw, hd = w / 2, d / 2
    inside = lambda p: (p[0] * 0.5, 0.0, 0.4)
    seam = lp.material("CanvasSeam", "#a8936a")
    shade = lp.material("CanvasShade", "#7f6e4f")
    # Each slope: rows along X (front end to back end), from the ridge down to the hem; the ridge sags a little.
    for side in (-1, 1):
        rows = []
        for k, t in enumerate((0.0, 0.35, 0.7, 1.0)):
            row = []
            for i in range(7):
                u = -hw + w * i / 6
                sag = 0.12 * (1 - (2 * i / 6 - 1) ** 2)
                z = (h - sag) * (1 - t) + 0.02 * t
                y = side * (hd * t + 0.08 * t * t)
                bulge = 0.06 * math.sin(math.pi * t) * (1 - (2 * i / 6 - 1) ** 2)
                row.append((u, y + side * bulge, z - bulge * 0.5))
            rows.append(row)
        mb.grid(rows, m["Canvas"], None, inside)
        mb.grid(rows, shade, None, inside, facing_in=True)
        for i in (2, 4):
            mb.tube([((rows[k][i][0], rows[k][i][1] * 1.01, rows[k][i][2] + 0.01), 0.018) for k in range(4)], seam, None, sides=4)
    # The back end closed, the front open with its flaps tied back.
    mb.add([(hw, -hd, 0.02), (hw, hd, 0.02), (hw, 0, h - 0.02)], [(0, 1, 2)], m["Canvas"], double_sided=True)
    mb.add([(-hw + 0.3, -hd * 0.6, 0.02), (-hw + 0.3, hd * 0.6, 0.02), (-hw + 0.3, 0, h * 0.8)], [(0, 1, 2)], m["WoodDark"], double_sided=True)
    for side in (-1, 1):
        mb.add([(-hw, side * hd, 0.02), (-hw, side * hd * 0.25, h * 0.35), (-hw, 0, h - 0.05), (-hw - 0.05, side * hd * 0.55, h * 0.45)],
               [(0, 3, 2, 1)], m["Canvas"], double_sided=True)
        mb.tube([((-hw - 0.06, side * hd * 0.5, h * 0.42), 0.02), ((-hw - 0.06, side * hd * 0.42, h * 0.48), 0.02)], m["Wood"], None, sides=4)
    # Poles, the ridge pole, guy ropes and stakes.
    for x in (-hw, hw):
        mb.frustum((x, 0, 0), (x, 0, h + 0.35), 0.06, 0.05, m["Wood"], sides=6)
        for side in (-1, 1):
            stake = (x + (-0.9 if x < 0 else 0.9), side * 0.5, 0.0)
            mb.tube([((x, 0, h + 0.25), 0.012), ((stake[0], stake[1], 0.12), 0.012)], m["Plank"], None, sides=4)
            mb.frustum((stake[0], stake[1], -0.1), (stake[0], stake[1], 0.18), 0.03, 0.04, m["WoodDark"], sides=4)
    mb.frustum((-hw - 0.12, 0, h + 0.1), (hw + 0.12, 0, h + 0.1), 0.05, 0.05, m["Wood"], sides=6)
    for side in (-1, 1):
        for i in range(5):
            u = -hw + w * (i + 0.5) / 5
            mb.frustum((u, side * (hd + 0.45), -0.1), (u, side * (hd + 0.45), 0.15), 0.025, 0.035, m["WoodDark"], sides=4)
            mb.tube([((u, side * (hd + 0.05), 0.05), 0.01), ((u, side * (hd + 0.45), 0.12), 0.01)], m["Plank"], None, sides=4)
    return mb.finish()

def waystone():
    """A small roadside landmark, with a pale inset and a shard-shaped waymark on both faces."""
    m = mats()
    mb = lp.MeshBuilder("Waystone")
    marking = lp.material("WaystoneMark", "#8dcfca")
    pale = lp.material("WaystoneInset", "#b6b0a1")
    mb.hull([(x, y, z) for x, y, z in ((-0.34, -0.20, -0.10), (0.33, -0.20, -0.10),
             (-0.29, 0.20, -0.10), (0.30, 0.20, -0.10), (-0.25, -0.16, 1.35),
             (0.21, -0.16, 1.45), (-0.20, 0.16, 1.38), (0.25, 0.16, 1.40),
             (-0.04, -0.12, 1.66), (0.02, 0.12, 1.64))], m["StoneDark"])
    for side in (-1, 1):
        y = side * 0.205
        mb.add([(-0.18, y, 0.38), (0.18, y, 0.38), (0.16, y, 1.28),
                (0, y, 1.48), (-0.16, y, 1.28)], [(0, 1, 2, 3, 4)], pale, double_sided=True)
        y += side * 0.008
        mb.add([(0, y, 1.30), (0.10, y, 0.95), (0, y, 0.58), (-0.10, y, 0.95)],
               [(0, 1, 2, 3)], marking, double_sided=True)
    for x in (-0.30, 0.28):
        mb.sphere((x, 0, 0.03), (0.18, 0.22, 0.11), m["Moss"], segments=6, rings=4)
    return mb.finish()


def signpost():
    """A signpost: a post under a little peaked cap, three pointed boards nailed on at different heights."""
    m = mats()
    mb = lp.MeshBuilder("Signpost")
    mb.tube([((0, 0, -0.3), 0.09), ((0, 0, 2.6), 0.075)], m["WoodDark"], sides=6)
    mb.hull([(x, y, 2.62) for x in (-0.14, 0.14) for y in (-0.14, 0.14)] + [(0, 0, 2.85)], m["Thatch"])
    for z, length, yaw in ((2.3, 1.1, 0), (1.92, 1.0, 180), (1.58, 0.85, 35)):
        a = math.radians(yaw)
        d = (math.cos(a), math.sin(a))
        def at(u, v, w, d=d):
            return (d[0] * u - d[1] * v, d[1] * u + d[0] * v, w)
        board = [at(0.06, y, z + dz) for y in (-0.03, 0.03) for dz in (-0.12, 0.12)]
        board += [at(length - 0.2, y, z + dz) for y in (-0.03, 0.03) for dz in (-0.12, 0.12)] + [at(length, y, z) for y in (-0.03, 0.03)]
        mb.hull(board, m["Plank"])
        mb.hull([at(0.12, y, z + dz) for y in (-0.035, 0.035) for dz in (-0.07, 0.07)]
                + [at(length - 0.3, y, z + dz) for y in (-0.035, 0.035) for dz in (-0.07, 0.07)], m["Wood"])
        for u in (0.12, length - 0.3):
            mb.box(at(u, 0.04, z), (0.03, 0.02, 0.03), m["Metal"], rotation=(0, 0, yaw))
    return mb.finish()


def fence():
    """A split-rail fence: two leaning posts, rough rails resting in notches, one rail sagging, a tuft of grass at a post."""
    m = mats()
    rng = random.Random(16)
    mb = lp.MeshBuilder("Fence")
    for x in (-1.5, 1.5):
        lean = rng.uniform(-0.04, 0.04)
        mb.tube([((x, 0, -0.2), 0.08), ((x + lean, 0, 1.15), 0.07)], m["WoodDark"], sides=6)
        mb.frustum((x + lean, 0, 1.15), (x + lean, 0, 1.22), 0.07, 0.04, m["WoodDark"], sides=6)
        for k in range(4):
            a = 2 * math.pi * k / 4 + 0.3
            mb.tube([((x + math.cos(a) * 0.08, math.sin(a) * 0.08, 0.0), 0.012), ((x + math.cos(a) * 0.15, math.sin(a) * 0.15, 0.25), 0.003)],
                    m["Leaves"], sides=3)
    for z, sag in ((0.45, 0.0), (0.92, 0.06)):
        path = [(-1.65, 0.07, z), (0.0, 0.07 + rng.uniform(-0.01, 0.01), z - sag), (1.65, 0.07, z)]
        mb.tube([(q, (0.05, 0.04)) for q in path], m["Plank"] if z < 0.5 else m["Wood"], sides=5)
    return mb.finish()


def crate():
    """A crate of boards in a frame of darker battens, braced across each side, with iron corners."""
    m = mats()
    mb = lp.MeshBuilder("Crate")
    w = 0.9
    h = w / 2
    mb.box((0, 0, h), (w - 0.04, w - 0.04, w - 0.04), m["WoodDark"])
    for k in range(4):
        turn = k * 90
        for i in range(4):
            u = -h + 0.06 + (w - 0.12) * (i + 0.5) / 4
            x, y = (u, -h) if k % 2 == 0 else (h, u)
            x, y = (x, y) if k < 2 else (-x, -y)
            mb.box((x, y, h), (0.19 if k % 2 == 0 else 0.03, 0.03 if k % 2 == 0 else 0.19, w - 0.16), m["Plank"] if i % 2 else m["Wood"])
    for z in (0.06, w - 0.06):
        for k in range(4):
            a = math.radians(90 * k)
            mb.box((math.sin(a) * (h + 0.01), -math.cos(a) * (h + 0.01), z), (w + 0.02, 0.05, 0.1), m["WoodDark"], rotation=(0, 0, 90 * k))
    for k in range(4):
        a = math.radians(90 * k)
        mb.box((math.sin(a) * (h + 0.025), -math.cos(a) * (h + 0.025), h), (w * 1.18, 0.04, 0.09), m["WoodDark"], rotation=(0, 45 if k % 2 else -45, 90 * k))
        for x in (-1, 1):
            for z in (0.06, w - 0.06):
                c = (math.sin(a) * (h + 0.03) + math.cos(a) * x * (h - 0.03), -math.cos(a) * (h + 0.03) + math.sin(a) * x * (h - 0.03), z)
                mb.box(c, (0.09, 0.03, 0.12), m["Metal"], rotation=(0, 0, 90 * k))
    mb.box((0, 0, w + 0.005), (w - 0.02, w - 0.02, 0.03), m["Plank"])
    return mb.finish()


def barrel():
    """A barrel of staves in two tones, bellied, with three iron hoops and a lid of boards."""
    m = mats()
    mb = lp.MeshBuilder("Barrel")
    n = 12
    profile = [(0.0, 0.34), (0.25, 0.41), (0.5, 0.44), (0.75, 0.41), (1.0, 0.34)]
    for k in range(n):
        a0, a1 = 2 * math.pi * k / n, 2 * math.pi * (k + 1) / n
        rings = [[(math.cos(a) * r, math.sin(a) * r, z) for a in (a0 + 0.01, a1 - 0.01)] + [(math.cos(a) * (r - 0.04), math.sin(a) * (r - 0.04), z) for a in (a1 - 0.01, a0 + 0.01)]
                 for z, r in profile]
        mb.loft(rings, m["Wood"] if k % 2 else m["Plank"])
    for z in (0.12, 0.5, 0.88):
        r = 0.34 + 0.1 * math.sin(math.pi * z) + 0.012
        mb.frustum((0, 0, z - 0.035), (0, 0, z + 0.035), r, r, m["Metal"], sides=n, cap_a=False, cap_b=False)
    mb.frustum((0, 0, 0.93), (0, 0, 0.945), 0.31, 0.31, m["WoodDark"], sides=n)
    for i in range(4):
        x = -0.27 + 0.18 * i
        mb.box((x, 0, 0.955), (0.16, 0.62 - abs(x) * 0.9, 0.03), m["WoodDark"] if i % 2 else m["Wood"])
    return mb.finish()


# ---- chests: the lid is a child object "Lid" whose origin is the hinge at the back; the client swings it open
# while a player's loot window shows what is inside (ObjectView.cs).


def _ellipse(y0, a, b, t):
    """A point (y, z) on the half ellipse over y0 (half-width a, height b), from the back (t = 0) to the front (t = pi)."""
    return y0 + a * math.cos(t), b * math.sin(t)


def _arched_lid(name, m, width, depth, rise, wood, strap, steps=5, overhang=0.016):
    """
    An arched lid of planks in two tones with gaps between them, solid ends, and two straps over the arch. Built
    around its hinge: the back edge at the origin, the front edge at y = -depth.
    """
    mb = lp.MeshBuilder(name)
    a, b, y0 = depth / 2 + overhang, rise, -depth / 2
    x0, x1 = -width / 2 - overhang + 0.03, width / 2 + overhang - 0.03
    t, gap = 0.032, 0.045
    for k in range(steps):
        t0, t1 = math.pi * k / steps + gap / 2, math.pi * (k + 1) / steps - gap / 2
        outer = [_ellipse(y0, a, b, s) for s in (t0, t1)]
        inner = [_ellipse(y0, a - t, b - t, s) for s in (t0, t1)]
        ring = [outer[0], outer[1], inner[1], inner[0]]
        mb.loft([[(x, y, z) for y, z in ring] for x in (x0, x1)], wood[k % 2])
    arc = [_ellipse(y0, a, b, math.pi * k / 10) for k in range(11)]
    for x in (x0 - 0.03, x1):
        mb.hull([(x + dx, y, z) for y, z in arc for dx in (0.0, 0.03)], m["WoodDark"])
    for xs in (-width * 0.3, width * 0.3):
        rings = []
        for k in range(13):
            s = math.pi * k / 12
            (yo, zo), (yi, zi) = _ellipse(y0, a + 0.014, b + 0.014, s), _ellipse(y0, a - 0.004, b - 0.004, s)
            rings.append([(xs - 0.04, yo, zo), (xs + 0.04, yo, zo), (xs + 0.04, yi, zi), (xs - 0.04, yi, zi)])
        mb.loft(rings, strap)
        mb.frustum((xs - 0.05, overhang + 0.006, 0.0), (xs + 0.05, overhang + 0.006, 0.0), 0.016, 0.016, m["Metal"], sides=6)
    # The hasp hangs from the front edge over the lock on the body.
    mb.box((0, -depth - overhang - 0.006, -0.035), (0.075, 0.012, 0.11), m["Metal"])
    mb.frustum((-0.045, -depth - overhang - 0.006, 0.01), (0.045, -depth - overhang - 0.006, 0.01), 0.013, 0.013, m["Metal"], sides=6)
    return mb.finish()


def _treasure(mb, gold, floor, spread, coins, rng, gem=None):
    """A heap of coins on the chest's floor with a few strays around it (and a gem)."""
    sx, sy = spread
    mb.sphere((-sx * 0.25, 0.0, floor), (sx * 0.38, sy * 0.36, 0.07), gold, segments=7, rings=4)
    mb.sphere((sx * 0.12, sy * 0.1, floor), (sx * 0.22, sy * 0.24, 0.045), gold, segments=6, rings=3)
    for _ in range(coins):
        x, y = rng.uniform(-sx * 0.45, sx * 0.45), rng.uniform(-sy * 0.4, sy * 0.4)
        z = floor + 0.02 + rng.uniform(0.0, 0.02)
        tilt = (rng.uniform(-0.012, 0.012), rng.uniform(-0.012, 0.012))
        mb.frustum((x, y, z), (x + tilt[0], y + tilt[1], z + 0.008), 0.026, 0.026, gold, sides=6)
    if gem is not None:
        mb.hull([(sx * 0.2 + dx * 0.035, -sy * 0.1 + dy * 0.035, floor + 0.07 + dz * 0.045)
                 for dx, dy, dz in ((1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1))], gem)


def chest():
    """
    A weathered chest: boards in two tones between dark corner posts with iron brackets, rope handles, a lock plate,
    and an arched lid of planks under two wooden straps. Inside, coins on a bundle of cloth.
    """
    m = mats()
    gold = lp.material("Gold", "#d9ab3e", metallic=0.7, roughness=0.35)
    rope = lp.material("Rope", "#a88a5a")
    rng = random.Random(11)
    mb = lp.MeshBuilder("Chest")
    w, d, h = 0.95, 0.6, 0.46
    floor = h - 0.11
    # A dark core shows between the boards; its top is the floor the contents lie on.
    mb.box((0, 0, floor / 2), (w - 0.1, d - 0.1, floor), m["WoodDark"])
    hb = h / 3
    for i in range(3):
        z = hb * (i + 0.5)
        for s in (-1, 1):
            tilt = rng.uniform(-2.5, 2.5)
            mb.box((0, s * (d / 2 - 0.016), z), (w - 0.13, 0.032, hb - 0.014), m["Plank"] if (i + (s > 0)) % 2 else m["Wood"], rotation=(tilt, 0, 0))
            mb.box((s * (w / 2 - 0.016), 0, z), (0.032, d - 0.13, hb - 0.014), m["Wood"] if i % 2 else m["Plank"], rotation=(0, tilt, 0))
    for sx in (-1, 1):
        for sy in (-1, 1):
            mb.box((sx * (w / 2 - 0.035), sy * (d / 2 - 0.035), h / 2), (0.075, 0.075, h), m["WoodDark"])
            for z in (0.06, h - 0.06):
                mb.box((sx * (w / 2 - 0.05), sy * (d / 2 + 0.006), z), (0.11, 0.012, 0.075), m["Metal"])
                mb.box((sx * (w / 2 + 0.006), sy * (d / 2 - 0.05), z), (0.012, 0.11, 0.075), m["Metal"])
        # A rope handle through two iron eyes on each end.
        za, x = h * 0.72, sx * (w / 2 + 0.012)
        mb.tube([((x, -0.1, za), 0.014), ((x + sx * 0.035, -0.07, za - 0.06), 0.015), ((x + sx * 0.045, 0.0, za - 0.085), 0.015),
                 ((x + sx * 0.035, 0.07, za - 0.06), 0.015), ((x, 0.1, za), 0.014)], rope, sides=5)
        for y in (-0.1, 0.1):
            mb.box((x, y, za), (0.014, 0.045, 0.045), m["Metal"])
    mb.box((0, -d / 2 - 0.008, h - 0.07), (0.1, 0.016, 0.1), m["Metal"])
    mb.box((0, -d / 2 - 0.02, h - 0.075), (0.028, 0.012, 0.035), m["WoodDark"])
    # A bundle of cloth with coins on it, a heap of coins beside it.
    mb.box((0.19, 0.03, floor + 0.035), (0.27, 0.24, 0.07), m["CanvasRed"], top=(0.75, 0.8), rotation=(0, 0, 14))
    _treasure(mb, gold, floor, (w - 0.15, d - 0.15), 5, rng)
    body = mb.finish()
    lid = _arched_lid("Lid", m, w, d, 0.2, (m["Wood"], m["Plank"]), m["WoodDark"])
    lid.parent = body
    lid.location = (0, d / 2, h)
    return body


def strongbox():
    """
    A bandit strongbox: heavy dark boards bound in iron (corner angles, two bands over body and lid, rivets), ring
    handles, a lock plate with a keyhole, a coffer lid. Inside, a heap of coins and a red gem.
    """
    m = mats()
    iron = lp.material("Iron", "#3b3a3e")
    dark = lp.material("WoodStained", "#4a3424")
    gold = lp.material("Gold", "#d9ab3e", metallic=0.7, roughness=0.35)
    ruby = lp.material("Ruby", "#b4233a", emission=0.4)
    keyhole = lp.material("Keyhole", "#141210")
    rng = random.Random(12)
    mb = lp.MeshBuilder("Strongbox")
    w, d, h, oh = 0.78, 0.5, 0.4, 0.014
    floor = h - 0.1
    mb.box((0, 0, floor / 2), (w - 0.08, d - 0.08, floor), m["WoodDark"])
    hb = h / 2
    for i in range(2):
        z = hb * (i + 0.5)
        for s in (-1, 1):
            mb.box((0, s * (d / 2 - 0.018), z), (w - 0.04, 0.036, hb - 0.012), dark if (i + (s > 0)) % 2 else m["WoodDark"])
            mb.box((s * (w / 2 - 0.018), 0, z), (0.036, d - 0.04, hb - 0.012), m["WoodDark"] if i % 2 else dark)

    def rivet(c):
        mb.sphere(c, 0.011, m["Metal"], segments=4, rings=2)

    for sx in (-1, 1):
        for sy in (-1, 1):
            mb.box((sx * (w / 2 - 0.035), sy * (d / 2 + 0.006), h / 2), (0.085, 0.014, h + 0.004), iron)
            mb.box((sx * (w / 2 + 0.006), sy * (d / 2 - 0.035), h / 2), (0.014, 0.085, h + 0.004), iron)
            for z in (0.06, h - 0.06):
                rivet((sx * (w / 2 - 0.04), sy * (d / 2 + 0.014), z))
        # A ring handle hanging from a plate on each end.
        x, zc = sx * (w / 2 + 0.024), h * 0.62
        mb.box((sx * (w / 2 + 0.007), 0, zc + 0.02), (0.014, 0.09, 0.07), iron)
        mb.tube([((x, 0.055 * math.sin(s), zc - 0.055 + 0.055 * math.cos(s)), 0.011)
                 for s in (2 * math.pi * k / 8 for k in range(9))], iron, sides=4)
    for xb in (-w * 0.27, w * 0.27):
        for sy in (-1, 1):
            mb.box((xb, sy * (d / 2 + 0.007), h / 2), (0.065, 0.014, h + 0.004), iron)
            for z in (0.08, h / 2, h - 0.08):
                rivet((xb, sy * (d / 2 + 0.015), z))
    mb.box((0, -d / 2 - 0.01, h - 0.085), (0.15, 0.02, 0.13), iron)
    mb.box((0, -d / 2 - 0.021, h - 0.1), (0.016, 0.004, 0.04), keyhole)
    mb.sphere((0, -d / 2 - 0.021, h - 0.072), 0.013, keyhole, segments=6, rings=2)
    for dx in (-0.055, 0.055):
        for dz in (-0.045, 0.045):
            rivet((dx, -d / 2 - 0.021, h - 0.085 + dz))
    _treasure(mb, gold, floor, (w - 0.12, d - 0.12), 7, rng, gem=ruby)
    body = mb.finish()

    lid = lp.MeshBuilder("Lid")
    front, top = -d - oh, 0.16
    profile = [(oh, 0.0), (oh, 0.07), (oh - 0.09, top), (front + 0.09, top), (front, 0.07), (front, 0.0)]
    lid.loft([[(x, y, z) for y, z in profile] for x in (-w / 2 - oh, w / 2 + oh)], dark)
    for x0, x1 in ((-w / 2 + 0.06, -w * 0.12), (w * 0.12, w / 2 - 0.06)):
        lid.box(((x0 + x1) / 2, (oh + front) / 2, top + 0.006), (x1 - x0, -front - 0.2, 0.012), m["WoodDark"])
    band = [(oh + 0.012, 0.012), (oh + 0.012, 0.075), (oh - 0.085, top + 0.012), (front + 0.085, top + 0.012), (front - 0.012, 0.075),
            (front - 0.012, 0.012)]
    for xb in (-w * 0.27, w * 0.27):
        lid.loft([[(x, y, z) for y, z in band] for x in (xb - 0.0325, xb + 0.0325)], iron)
        for y in (oh - 0.12, (oh + front) / 2, front + 0.12):
            lid.sphere((xb, y, top + 0.016), 0.011, m["Metal"], segments=4, rings=2)
        lid.frustum((xb - 0.045, oh + 0.014, 0.0), (xb + 0.045, oh + 0.014, 0.0), 0.016, 0.016, iron, sides=6)
    lid.box((0, front - 0.016, -0.025), (0.07, 0.014, 0.1), iron)
    lid.sphere((0, front - 0.024, -0.05), 0.012, m["Metal"], segments=4, rings=2)
    lid = lid.finish()
    lid.parent = body
    lid.location = (0, d / 2, h)
    return body


def sacks():
    """Three grain sacks slumped against each other, tied at the neck, one spilling a little grain."""
    m = mats()
    mb = lp.MeshBuilder("Sacks")
    rng = random.Random(4)
    grain = lp.material("Grain", "#d8b85a")
    for x, y, z, lean in ((-0.35, 0, 0.0, 12), (0.35, 0.05, 0.0, -10), (0.0, -0.05, 0.42, 4)):
        rings = []
        for h, r in ((0.0, 0.28), (0.08, 0.34), (0.3, 0.37), (0.5, 0.32), (0.62, 0.18), (0.68, 0.08)):
            rings.append([(x + math.cos(t) * r * rng.uniform(0.94, 1.04) + math.radians(lean) * h, y + math.sin(t) * r * 0.85, z + h + 0.02)
                          for t in (2 * math.pi * k / 9 for k in range(9))])
        mb.loft(rings, m["Canvas"])
        top = (x + math.radians(lean) * 0.7, y, z + 0.72)
        mb.tube([((top[0], top[1], top[2] - 0.05), 0.09), (top, 0.09)], m["ReedTop"])
        mb.hull([(top[0] + dx, top[1] + dy, top[2] + dz) for dx, dy, dz in
                 ((0.1, 0, 0.0), (-0.1, 0, 0.0), (0, 0.08, 0.0), (0, -0.08, 0.0), (0.06, 0.03, 0.12), (-0.05, -0.02, 0.1))], m["Canvas"])
    for _ in range(9):
        mb.sphere((rng.uniform(0.6, 0.9), rng.uniform(-0.3, 0.3), 0.02), 0.03, grain, segments=4, rings=3)
    return mb.finish()


def campfire():
    """A ring of rounded stones around crossed logs, embers, and flames in layers: a bright core in tongues of fire."""
    m = mats()
    rng = random.Random(9)
    mb = lp.MeshBuilder("Campfire")
    for i in range(10):
        a = i * 2 * math.pi / 10 + rng.uniform(-0.1, 0.1)
        blob(mb, (math.cos(a) * 0.75, math.sin(a) * 0.75, 0.1), 0.17, m["Stone"] if i % 2 else m["StoneDark"], rng, points=9, squash=0.75)
    for i in range(5):
        a = i * 2 * math.pi / 5 + 0.3
        mb.tube([((math.cos(a) * 0.62, math.sin(a) * 0.62, 0.06), 0.075), ((math.cos(a) * -0.05, math.sin(a) * -0.05, 0.42), 0.06)],
                m["WoodDark"] if i % 2 else m["Wood"], None, sides=6)
        mb.sphere((math.cos(a) * 0.12, math.sin(a) * 0.12, 0.3), 0.065, m["FireGlow"], segments=5, rings=3)
    ember = lp.material("EmberGlow", "#c8461e", emission=2.0)
    mb.hull([(math.cos(a) * 0.42, math.sin(a) * 0.42, 0.02) for a in (i * math.pi / 4 for i in range(8))] + [(0, 0, 0.12)], ember)
    body = mb.finish()
    # Separate meshes let the client move the flames without moving the stones or the burning logs.
    flames = lp.MeshBuilder("FlameOuter")
    core = lp.material("FlameCoreGlow", "#ffe39a", emission=4.0)
    bright_flame = lp.material("FlameBrightGlow", "#ffbd4a", emission=3.0)
    for i in range(5):
        a = i * 2 * math.pi / 5
        r = 0.16
        base = (math.cos(a) * r, math.sin(a) * r, 0.15)
        tip = (math.cos(a) * r * 0.4 + rng.uniform(-0.05, 0.05), math.sin(a) * r * 0.4, 0.75 + rng.uniform(0, 0.3))
        flames.hull([(base[0] + dx, base[1] + dy, base[2]) for dx, dy in ((0.12, 0), (-0.12, 0), (0, 0.12), (0, -0.12))]
                + [((base[0] + tip[0]) / 2, (base[1] + tip[1]) / 2, (base[2] + tip[2]) / 2 + 0.05), tip], bright_flame if i % 2 else m["FireGlow"])
    outer = flames.finish()
    outer.parent = body
    inner = lp.MeshBuilder("FlameCore")
    inner.hull([(0.1, 0, 0.15), (-0.1, 0, 0.15), (0, 0.1, 0.15), (0, -0.1, 0.15), (0.03, 0.02, 1.15), (0, 0, 0.55)], core)
    inner_obj = inner.finish()
    inner_obj.parent = body
    return body

def banner_pole():
    """A banner pole: a post with a finial, a crossbar from which a long swallow-tailed banner hangs with a sigil and a fringe."""
    m = mats()
    mb = lp.MeshBuilder("BannerPole")
    gold = lp.material("GoldMetal", "#d6a740")
    mb.tube([((0, 0, -0.3), 0.1), ((0, 0, 5.0), 0.07)], m["WoodDark"], sides=7)
    mb.frustum((0, 0, 5.0), (0, 0, 5.08), 0.09, 0.09, gold, sides=7)
    mb.hull([(math.cos(t) * 0.05, math.sin(t) * 0.05, 5.08) for t in (2 * math.pi * k / 6 for k in range(6))] + [(0, 0, 5.4)], gold)
    mb.tube([((0, 0.02, 4.75), 0.04), ((0, -1.25, 4.75), 0.04)], m["WoodDark"], sides=5)
    for y in (-1.25,):
        mb.sphere((0, y, 4.75), 0.06, gold, segments=6, rings=4)
    # The banner: a cloth with a slight wave, cut into a swallow tail at the bottom.
    rows = []
    for k, z in enumerate((4.7, 4.1, 3.5, 2.95)):
        wave = 0.05 * math.sin(k * 1.3)
        rows.append([(wave + 0.02 * math.sin(y * 4), y, z) for y in (-0.1, -0.45, -0.8, -1.15)])
    rows.append([(0.03, -0.1, 2.5), (0.0, -0.45, 2.85), (0.0, -0.8, 2.85), (0.03, -1.15, 2.5)])
    mb.grid(rows, m["Banner"], None, lambda q: (q[0] - 1, q[1], q[2]))
    mb.grid(rows, m["Banner"], None, lambda q: (q[0] + 1, q[1], q[2]))
    for side in (1, -1):
        mb.hull([(side * 0.03, y, z) for y, z in ((-0.625, 4.35), (-0.4, 3.95), (-0.625, 3.5), (-0.85, 3.95))], gold)
    mb.tube([((0.0, -0.08, 4.7), 0.02), ((0.0, -1.17, 4.7), 0.02)], gold, sides=4)
    return mb.finish()


def cauldron():
    """An iron cauldron on three legs over a few glowing coals, a thick rim, ring handles, a green brew."""
    m = mats()
    mb = lp.MeshBuilder("Cauldron")
    iron = lp.material("Iron", "#3b3a3e")
    brew = lp.material("BrewGlow", "#7ac24a", emission=0.8)
    rings = []
    for z, r in ((0.15, 0.2), (0.22, 0.38), (0.36, 0.52), (0.52, 0.56), (0.68, 0.5), (0.78, 0.44)):
        rings.append([(math.cos(t) * r, math.sin(t) * r, z) for t in (2 * math.pi * k / 12 for k in range(12))])
    mb.loft(rings, iron, cap_b=False)
    mb.tube([((math.cos(t) * 0.46, math.sin(t) * 0.46, 0.8), 0.045) for t in (2 * math.pi * k / 12 for k in range(13))], iron, sides=5)
    mb.frustum((0, 0, 0.7), (0, 0, 0.72), 0.43, 0.43, brew, sides=12)
    for t in (0.0, math.pi):
        mb.tube([((math.cos(t) * 0.54, math.sin(t) * 0.0 + 0.0, 0.66), 0.02), ((math.cos(t) * 0.64, 0, 0.6), 0.02), ((math.cos(t) * 0.6, 0, 0.5), 0.02),
                 ((math.cos(t) * 0.53, 0, 0.5), 0.02)], m["Metal"], sides=4)
    for i in range(3):
        a = i * 2 * math.pi / 3 + 0.5
        mb.tube([((math.cos(a) * 0.3, math.sin(a) * 0.3, 0.25), 0.05), ((math.cos(a) * 0.42, math.sin(a) * 0.42, 0.1), 0.04),
                 ((math.cos(a) * 0.44, math.sin(a) * 0.44, 0.0), 0.05)], iron, sides=5)
    rng = random.Random(3)
    for i in range(7):
        a = rng.uniform(0, 2 * math.pi)
        r = rng.uniform(0.0, 0.25)
        mb.sphere((math.cos(a) * r, math.sin(a) * r, 0.03), rng.uniform(0.05, 0.08), m["FireGlow"] if i % 2 else m["StoneDark"], segments=5, rings=3)
    return mb.finish()


def bridge():
    """
    A humped footbridge: planks of two tones on two log stringers, posts with braces, rope-bound joints
    and a handrail following the curve on each side.
    """
    m = mats()
    mb = lp.MeshBuilder("Bridge")
    rope = lp.material("Rope", "#a88a5a")
    length, width = 10.0, 3.0
    n = 18
    deck = lambda y: 0.6 + 0.5 * math.cos(math.pi * y / length)
    for x in (-width / 2 + 0.3, width / 2 - 0.3):
        mb.tube([((x, y, deck(y) - 0.14), 0.12) for y in [-length / 2 + length * k / 8 for k in range(9)]], m["WoodDark"], sides=6)
    rng = random.Random(14)
    for i in range(n):
        y = -length / 2 + (i + 0.5) * length / n
        mb.box((rng.uniform(-0.04, 0.04), y, deck(y)), (width + rng.uniform(-0.1, 0.1), length / n - 0.05, 0.1), m["Plank"] if i % 2 else m["Wood"],
               rotation=(math.degrees(math.atan(-0.5 * math.pi / length * math.sin(math.pi * y / length))), 0, rng.uniform(-1.5, 1.5)))
    for x in (-width / 2, width / 2):
        for i in range(5):
            y = -length / 2 + i * length / 4
            mb.tube([((x, y, -1.0), 0.11), ((x, y, deck(y) + 1.05), 0.09)], m["WoodDark"], sides=6)
            mb.frustum((x, y, deck(y) + 0.88), (x, y, deck(y) + 0.96), 0.115, 0.115, rope, sides=6)
        rail = [(x, y, deck(y) + 0.95) for y in [-length / 2 + length * k / 12 for k in range(13)]]
        mb.tube([(q, 0.055) for q in rail], m["Wood"], sides=5)
        for i in range(4):
            y0, y1 = -length / 2 + i * length / 4, -length / 2 + (i + 1) * length / 4
            mb.tube([((x, y0, deck(y0) + 0.1), 0.04), ((x, y1, deck(y1) + 0.85), 0.04)], m["WoodDark"], sides=4)
    return mb.finish()


def dock():
    """A dock of planks on log piles with rope-bound tops, a mooring post, a coil of rope and a little boat tied up."""
    m = mats()
    mb = lp.MeshBuilder("Dock")
    rope = lp.material("Rope", "#a88a5a")
    rng = random.Random(15)
    length, width = 8.0, 2.4
    for i in range(14):
        y = (i + 0.5) * length / 14
        mb.box((rng.uniform(-0.05, 0.05), -y, 0.4), (width + rng.uniform(-0.12, 0.08), length / 14 - 0.05, 0.1), m["Plank"] if i % 2 else m["Wood"],
               rotation=(0, 0, rng.uniform(-2, 2)))
    for x in (-width / 2 + 0.1, width / 2 - 0.1):
        mb.box((x, -length / 2, 0.29), (0.14, length, 0.14), m["WoodDark"])
        for y in (0.3, length / 2, length - 0.3):
            mb.tube([((x, -y, -1.5), 0.13), ((x, -y, 0.7), 0.11)], m["WoodDark"], sides=6)
            mb.frustum((x, -y, 0.55), (x, -y, 0.62), 0.125, 0.125, rope, sides=6)
    mb.tube([((width / 2 - 0.1, -length + 0.3, 0.7), 0.11), ((width / 2 - 0.1, -length + 0.3, 1.0), 0.09)], m["WoodDark"], sides=6)
    for k in range(3):
        mb.frustum((0.6, -length + 1.2, 0.46 + 0.035 * k), (0.6, -length + 1.2, 0.49 + 0.035 * k), 0.2 - 0.03 * k, 0.2 - 0.03 * k, rope, sides=8)
    # A small rowing boat tied alongside.
    bx, by = width / 2 + 0.9, -length + 2.2
    rings = []
    for f, half, depth in ((-1.0, 0.05, 0.25), (-0.7, 0.4, 0.38), (0.0, 0.58, 0.42), (0.7, 0.48, 0.38), (1.0, 0.3, 0.3)):
        y = by + f * 1.5
        rings.append([(bx + math.sin(t) * half, y, 0.15 - depth * max(0.0, -math.cos(t)) * 0.9 + (0.08 if abs(f) > 0.9 else 0.0))
                      for t in (math.pi / 2 + math.pi * k / 6 for k in range(7))])
    mb.grid(rings, m["Wood"], None, lambda q: (bx, q[1], 0.6))
    mb.grid(rings, m["WoodDark"], None, lambda q: (bx, q[1], 0.6), facing_in=True)
    for f in (-0.3, 0.4):
        mb.box((bx, by + f * 1.5, 0.05), (0.95, 0.18, 0.05), m["Plank"])
    mb.tube([((width / 2 - 0.1, -length + 0.3, 0.9), 0.015), ((bx, by - 1.4, 0.2), 0.015)], rope, sides=4)
    return mb.finish()


def boardwalk():
    """
    A length of marsh boardwalk (4 m along -Y, 1.5 m wide, the deck half a meter up): uneven planks on two stringers,
    a plank missing, log posts driven into the mud, and a sagging rope rail on one side.
    """
    m = mats()
    mb = lp.MeshBuilder("Boardwalk")
    rope = lp.material("Rope", "#a88a5a")
    rng = random.Random(23)
    length, width, deck = 4.0, 1.5, 0.5
    planks = 11
    for i in range(planks):
        if i == 7:
            continue
        y = (i + 0.5) * length / planks
        mb.box((rng.uniform(-0.06, 0.06), -y, deck + rng.uniform(-0.03, 0.02)), (width + rng.uniform(-0.15, 0.05), length / planks - 0.06, 0.08),
               m["Plank"] if i % 3 else m["Wood"], rotation=(rng.uniform(-2, 2), 0, rng.uniform(-3, 3)))
    for x in (-width / 2 + 0.12, width / 2 - 0.12):
        mb.box((x, -length / 2, deck - 0.1), (0.12, length, 0.12), m["WoodDark"])
        for y in (0.2, length - 0.2):
            mb.tube([((x, -y, -1.4), 0.1), ((x + rng.uniform(-0.03, 0.03), -y, deck + 0.05), 0.09)], m["WoodDark"], sides=6)
    # The rail: two taller posts on one side and a rope sagging between them.
    x = width / 2 - 0.05
    for y in (0.2, length - 0.2):
        mb.tube([((x, -y, deck), 0.06), ((x, -y, deck + 0.9), 0.05)], m["WoodDark"], sides=5)
    mb.tube([((x, -0.2, deck + 0.85), 0.018), ((x, -length / 2, deck + 0.62), 0.018), ((x, -length + 0.2, deck + 0.85), 0.018)], rope, sides=4)
    return mb.finish()


def lantern_post():
    """A carved post with an iron bracket and a hanging lantern: a glowing glass in an iron cage under a cap."""
    m = mats()
    mb = lp.MeshBuilder("LanternPost")
    iron = lp.material("Iron", "#2d2a28")
    mb.tube([((0, 0, -0.3), 0.11), ((0, 0, 0.3), 0.1), ((0, 0, 3.0), 0.075)], m["WoodDark"], sides=6)
    mb.frustum((0, 0, 3.0), (0, 0, 3.15), 0.09, 0.02, m["WoodDark"], sides=6)
    for z in (0.35, 2.5):
        mb.frustum((0, 0, z), (0, 0, z + 0.06), 0.12, 0.12, iron, sides=6)
    mb.tube([((0, 0, 2.9), 0.03), ((0, -0.4, 2.9), 0.03), ((0, -0.72, 2.88), 0.03)], iron, sides=4)
    mb.tube([((0, -0.05, 2.6), 0.02), ((0, -0.35, 2.88), 0.02)], iron, sides=4)
    x, y, top = 0, -0.7, 2.8
    mb.frustum((x, y, top), (x, y, top - 0.12), 0.05, 0.15, iron, sides=6)
    mb.box((x, y, top - 0.3), (0.2, 0.2, 0.3), m["LanternGlow"])
    for dx in (-0.1, 0.1):
        for dy in (-0.1, 0.1):
            mb.box((x + dx, y + dy, top - 0.3), (0.03, 0.03, 0.32), iron)
    mb.frustum((x, y, top - 0.46), (x, y, top - 0.52), 0.13, 0.05, iron, sides=6)
    return mb.finish()


def ruin_pillar():
    """A broken pillar of drums on a stepped base, its top snapped off, a fallen drum and moss in the joints."""
    m = mats()
    rng = random.Random(12)
    mb = lp.MeshBuilder("RuinPillar")
    mb.box((0, 0, 0.12), (1.4, 1.4, 0.24), m["StoneDark"])
    mb.box((0, 0, 0.32), (1.1, 1.1, 0.18), m["Stone"])
    z = 0.41
    for i in range(4):
        h = rng.uniform(0.48, 0.58)
        mb.frustum((rng.uniform(-0.02, 0.02), rng.uniform(-0.02, 0.02), z), (0, 0, z + h - 0.03), 0.42 - 0.01 * i, 0.41 - 0.01 * i,
                   m["Stone"] if i % 2 == 0 else m["StoneDark"], sides=10)
        mb.frustum((0, 0, z + h - 0.03), (0, 0, z + h), 0.38, 0.38, m["Moss"] if i in (1, 2) else m["StoneDark"], sides=10)
        z += h
    mb.hull([(0.4 * math.cos(i * math.pi / 5), 0.4 * math.sin(i * math.pi / 5), z) for i in range(10)]
            + [(0.3, 0.1, z + 0.6), (-0.2, 0.3, z + 0.3), (0.1, -0.35, z + 0.45)], m["Stone"])
    mb.frustum((0.9, 0.5, 0.2), (1.25, 1.0, 0.2), 0.36, 0.36, m["Stone"], sides=10)
    blob(mb, (-0.8, -0.5, 0.1), 0.25, m["StoneDark"], rng, squash=0.6)
    blob(mb, (0.35, -0.75, 0.05), 0.4, m["Moss"], rng, squash=0.25)
    return mb.finish()


def ruin_wall():
    """A broken wall of fitted stone blocks in courses, crumbling to a jagged top, with moss and fallen stones."""
    m = mats()
    mb = lp.MeshBuilder("RuinWall")
    rng = random.Random(9)
    tops = [2.5, 2.2, 1.6, 1.2, 1.9, 2.6, 2.3, 1.4, 0.9, 1.3, 0.7, 0.5]
    length, depth = 6.0, 0.7
    course_h = 0.32
    for c in range(int(2.6 / course_h) + 1):
        z0 = c * course_h
        offset = 0.25 if c % 2 else 0.0
        x = -length / 2 - offset
        while x < length / 2:
            w = rng.uniform(0.45, 0.7)
            x1 = min(x + w, length / 2)
            x0 = max(x, -length / 2)
            col = int((x0 + x1) / 2 / length * len(tops) + len(tops) / 2)
            if x1 - x0 > 0.15 and z0 + course_h <= tops[max(0, min(len(tops) - 1, col))]:
                mb.box(((x0 + x1) / 2, rng.uniform(-0.02, 0.02), z0 + course_h / 2), (x1 - x0 - 0.03, depth - rng.uniform(0, 0.06), course_h - 0.03),
                       m["Stone"] if rng.random() < 0.6 else m["StoneDark"], rotation=(0, 0, rng.uniform(-2, 2)))
            x = x1
    mb.box((0, 0, -0.1), (length + 0.2, depth + 0.1, 0.2), m["StoneDark"])
    for x in (-2.4, -0.5, 1.7):
        blob(mb, (x, rng.uniform(-0.3, 0.3), tops[int((x / length + 0.5) * len(tops))] - 0.05), 0.3, m["Moss"], rng, squash=0.35)
    for _ in range(4):
        blob(mb, (rng.uniform(-2.5, 2.5), rng.choice((-1, 1)) * rng.uniform(0.7, 1.3), 0.12), rng.uniform(0.18, 0.3), m["Stone"], rng, points=10, squash=0.7)
    return mb.finish()


def copper_vein():
    """
    A slate boulder split by veins of copper ore (Amberfall's mine): bright metal in the cracks, green verdigris
    where it weathers on top, a few nuggets glinting at its foot.
    """
    rng = random.Random(53)
    m = mats()
    copper = lp.material("CopperOre", "#c8743a", metallic=0.6, roughness=0.45)
    bright = lp.material("CopperBright", "#f0a25a", metallic=0.7, roughness=0.35)
    verdigris = lp.material("Verdigris", "#5aa58a")
    slate = lp.material("Slate", "#5e6168")
    slate_light = lp.material("SlateLight", "#7d8088")
    mb = lp.MeshBuilder("CopperVein")
    heap = sc.union(sc.ellipsoid((0.0, 0.0, 0.3), (1.0, 0.8, 0.85)), sc.ellipsoid((0.55, 0.25, 0.05), (0.6, 0.55, 0.5)), k=0.3)
    rock = _above(sc.lumpy(heap, 0.1, 0.7, 53), -0.3)
    star = sc.Star(rock, (0.0, 0.0, 0.35), limit=2.5)
    sc.star_mesh(mb, star, slate, None, lp.res(14, 7), lp.res(22, 9), smooth=False,
                 material_at=lambda c: slate_light if star.normal(c).z > 0.85 else None)
    for k in range(5):
        t = 2 * math.pi * k / 5 + rng.uniform(-0.4, 0.4)
        theta = rng.uniform(0.3, 0.6)
        dirs = []
        while theta < 1.6:
            dirs.append(sc.direction(theta, t))
            theta += 0.17
            t += rng.uniform(-0.25, 0.25)
        pts = star.points(dirs, -0.01)
        mb.tube(list(zip(pts, [0.07 * (1.0 - 0.4 * i / len(pts)) for i in range(len(pts))])), copper, sides=lp.res(4, 3))
        top = pts[0]
        mb.sphere((top[0], top[1], top[2] + 0.02), 0.07, verdigris, segments=6, rings=4)
    for _ in range(5):
        a = rng.uniform(0, 2 * math.pi)
        d = rng.uniform(0.9, 1.2)
        mb.hull([(math.cos(a) * d + rng.uniform(-0.08, 0.08), math.sin(a) * d + rng.uniform(-0.08, 0.08), rng.uniform(0.0, 0.12))
                 for _ in range(6)], bright)
    return mb.finish()


def mine_entrance():
    """
    The mouth of a mine dug into a cliff: a timber frame of two posts under a heavy lintel with knee braces, planks
    over the dark tunnel, a lantern, a cart rail running out of it. Set against a cliff face (its back, +Y, goes in).
    """
    m = mats()
    mb = lp.MeshBuilder("MineEntrance")
    dark = lp.material("TunnelDark", "#141010")
    iron = lp.material("RailIron", "#4a4a4e")
    # The tunnel: a dark box going back into the rock.
    mb.box((0, 1.6, 1.6), (3.2, 3.2, 3.4), dark)
    for x in (-1.85, 1.85):
        mb.box((x, 0, 1.8), (0.42, 0.42, 3.8), m["Wood"])
        mb.box((x, 0.3, 0.0), (0.55, 0.55, 0.25), m["StoneDark"])
    mb.box((0, 0, 3.85), (4.6, 0.5, 0.48), m["WoodDark"])
    mb.box((0, 0.1, 4.25), (4.0, 0.35, 0.3), m["Wood"])
    for x in (-1.3, 1.3):
        mb.tube([((x * 1.38, -0.05, 3.0), 0.09), ((x * 0.85, -0.05, 3.62), 0.09)], m["WoodDark"], sides=5)
    for k in range(7):
        mb.box((-1.8 + k * 0.6, 0.05, 4.55), (0.55, 0.45, 0.12), m["Plank"])
    # Rails and sleepers out of the tunnel.
    for x in (-0.5, 0.5):
        mb.box((x, -1.4, 0.06), (0.08, 6.0, 0.08), iron)
    for k in range(8):
        mb.box((0, -4.0 + k * 0.75, 0.02), (1.4, 0.22, 0.08), m["WoodDark"])
    mb.frustum((1.85, -0.35, 3.0), (1.85, -0.35, 3.45), 0.14, 0.12, m["LanternGlow"], sides=6)
    return mb.finish()


def ore_cart():
    """A mine cart of riveted planks heaped with copper ore, on four iron wheels."""
    m = mats()
    mb = lp.MeshBuilder("OreCart")
    iron = lp.material("RailIron", "#4a4a4e")
    copper = lp.material("CopperOre", "#c8743a", metallic=0.6, roughness=0.45)
    mb.box((0, 0, 0.75), (1.0, 1.5, 0.75), m["WoodDark"], top=(1.15, 1.1))
    mb.box((0, 0, 1.05), (1.12, 1.62, 0.08), iron)
    for x in (-0.48, 0.48):
        for y in (-0.5, 0.5):
            mb.frustum((x - 0.05, y, 0.3), (x + 0.05, y, 0.3), 0.26, 0.26, iron, sides=8)
    rng = random.Random(7)
    pts = [(rng.uniform(-0.45, 0.45), rng.uniform(-0.7, 0.7), 1.05 + rng.uniform(0.0, 0.35)) for _ in range(14)]
    mb.hull(pts + [(-0.5, -0.75, 1.0), (0.5, -0.75, 1.0), (-0.5, 0.75, 1.0), (0.5, 0.75, 1.0)], copper)
    return mb.finish()


PROPS = {
    "CrystalCluster": crystal_cluster, "RotshardCluster": rotshard_cluster,
    "CopperVein": copper_vein, "MineEntrance": mine_entrance, "OreCart": ore_cart,
    "Palisade": palisade, "Gate": gate,
    "Tent": tent, "Signpost": signpost, "Waystone": waystone, "Fence": fence,
    "Crate": crate, "Barrel": barrel, "Chest": chest, "Strongbox": strongbox, "Sacks": sacks, "Campfire": campfire, "BannerPole": banner_pole,
    "Cauldron": cauldron, "Bridge": bridge, "Dock": dock, "Boardwalk": boardwalk, "LanternPost": lantern_post,
    "RuinPillar": ruin_pillar, "RuinWall": ruin_wall,
    "SlagPool": slag_pool, "SlagRock": slag_rock, "BeastSkull": beast_skull,
}
