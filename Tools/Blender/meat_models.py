"""생고기, 구이, 대표 요리와 프라이팬. blender -b -P Tools/Blender/meat_models.py [-- 미리보기폴더]

주문서의 todo 항목을 순서대로 출력한다. 재생성하려면 원하는 항목만 todo로 되돌린다.
원형과 식재료 배치 수치는 mm로 쓰고, 메시를 만들 때 한 번만 m로 변환한다.
--extra-icons 옵션은 일반 생선·구운 생선·바나나 아이콘도 출력한다.
"""
import json
import sys
from contextlib import contextmanager
from math import cos, sin, pi, radians, copysign
from pathlib import Path

import bmesh
import bpy
import numpy as np
from mathutils import Vector, Matrix, Euler, noise
from mathutils.bvhtree import BVHTree

script = Path(__file__).resolve()
order = json.loads(script.with_name("model_requests.json").read_text(encoding="utf-8-sig"))
models = {row["id"]: row for row in order["models"]}
roasts = {row["raw"]: row["id"] for row in models.values() if "raw" in row}
args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
extras = "--extra-icons" in args
args = [a for a in args if a != "--extra-icons"]
preview = Path(args[0]).resolve() if args else None
root = script.parents[2]
sides = (-1, 1)


def material(name, color, rough=.5):
    m = bpy.data.materials.new("Meat " + name)
    if bpy.app.version < (5, 0):
        m.use_nodes = True
    m.diffuse_color = (*color, 1)
    shader = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    shader.inputs["Base Color"].default_value = (*color, 1)
    shader.inputs["Roughness"].default_value = rough
    return m


def power(x, exponent):
    return copysign(abs(x) ** exponent, x)


def angles(n):
    return [2*pi*j/n for j in range(n)]


def blend(keys, x):
    """단면 사이의 표면에 무늬와 지느러미를 밀착시킨다."""
    for a, b in zip(keys, keys[1:]):
        if x <= b[0]:
            t = max(0, (x-a[0]) / (b[0]-a[0]))
            return [v+(w-v)*t for v, w in zip(a[1:], b[1:])]
    return keys[-1][1:]


class Shape:
    def __init__(self):
        self.points, self.faces, self.colors = [], [], []
        self.matrix = Matrix.Identity(4)

    @contextmanager
    def pose(self, at=(0, 0, 0), rot=(0, 0, 0), scale=1):
        old = self.matrix
        if isinstance(scale, (int, float)):
            scale = (scale,)*3
        self.matrix = old @ Matrix.LocRotScale(Vector(at), Euler(tuple(map(radians, rot))), Vector(scale))
        try:
            yield
        finally:
            self.matrix = old

    def rings(self, rows, color, closed=False, caps=None):
        """고리를 연결한다. 팬 손잡이의 구멍처럼 단면이 닫히면 앞뒤 뚜껑을 생략한다."""
        base, n = len(self.points), len(rows[0])
        for row in rows:
            self.points.extend(self.matrix @ Vector(p) for p in row)
        for i in range(len(rows) if closed else len(rows)-1):
            a, b = base+i*n, base+(i+1) % len(rows)*n
            for j in range(n):
                k = (j+1) % n
                self.faces.append((a+j, a+k, b+k, b+j))
                self.colors.append(color(i, j) if callable(color) else color)
        if not closed:
            end = len(self.points)
            self.faces.extend((tuple(reversed(range(base, base+n))), tuple(range(end-n, end))))
            self.colors.extend(caps or (color, color))

    def stack(self, profile, color, n=24, exponent=1, warp=None, caps=None):
        # 높이, 가로 반경, 세로 반경. 그릇 안쪽은 단면을 다시 내려가며 만든다.
        rows = []
        for i, (z, rx, ry) in enumerate(profile):
            row = []
            for a in angles(n):
                p = (rx*power(cos(a), exponent), ry*power(sin(a), exponent), z)
                row.append(warp(i, a, *p) if warp else p)
            rows.append(row)
        self.rings(rows, color, caps=caps)

    def loin(self, sections, color, n=20, exponent=1, caps=None):
        # x, 단면 중심 높이, 폭 반경, 높이 반경
        self.rings([[(x, w*power(cos(a), exponent), z+h*power(sin(a), exponent))
                     for a in angles(n)] for x, z, w, h in sections], color, caps=caps)

    def contour(self, start):
        # 표면 무늬를 투영하기 전에 윤곽에 작은 굴곡을 만든다.
        for v in self.points[start:]:
            v += noise.noise_vector(v*.025)*2.9 + noise.noise_vector(v*.07)*.65

    def oval(self, at, size, color, n=10, steps=6, rot=(0, 0, 0), exponent=1):
        with self.pose(at, rot, size):
            profile = []
            for i in range(steps):
                a = pi*((i+.17)/(steps-.66)-.5)
                profile.append((power(sin(a), exponent), cos(a)**exponent, cos(a)**exponent))
            self.stack(profile, color, n, exponent)

    def tube(self, path, radii, color, n=8):
        pts = list(map(Vector, path))
        rows = []
        for i, p in enumerate(pts):
            d = (pts[min(len(pts)-1, i+1)]-pts[max(0, i-1)]).normalized()
            u = d.orthogonal().normalized() if not i else (u-d*u.dot(d)).normalized()
            v = d.cross(u)
            r = radii[i] if isinstance(radii, (list, tuple)) else radii
            rows.append([p+r*(cos(a)*u+sin(a)*v) for a in angles(n)])
        self.rings(rows, color)

    def joint(self, a, b, r, color="bone"):
        a, b = Vector(a), Vector(b)
        self.tube([a, a.lerp(b, .48), a.lerp(b, .84), b], [r*1.18, r*.87, r, r*1.27], color, 10)
        tangent = (b-a).cross(Vector((0, 0, 1))).normalized()
        for s in sides:
            self.oval(b+tangent*s*r*.72, r*1.25, color, 9, 6)

    def surface(self, start=0):
        """살결과 그을음을 밑면에 투영한다. 그릇이나 먼저 만든 다른 부위는 제외한다."""
        inv = self.matrix.inverted()
        surface = BVHTree.FromPolygons([inv @ v for v in self.points], self.faces[start:])

        def stripe(path, widths, color, normal=(0, 0, 1), lift=.65):
            d = Vector(normal).normalized()
            pts = list(map(Vector, path))
            rows = []
            for i, p in enumerate(pts):
                tangent = pts[min(i+1, len(pts)-1)]-pts[max(i-1, 0)]
                across = d.cross(tangent).normalized()
                row = []
                for side in (-1, 1):
                    target = p+side*across*widths[i]
                    hit = surface.ray_cast(target+300*d, -d)[0]
                    if hit is None:
                        break
                    row.append(hit)
                if len(row) == 2:
                    a, b = row
                    rows.append([a+d*lift, b+d*lift, b-d, a-d])
            if len(rows) >= 2:
                self.rings(rows, color)
        return stripe

    def build(self, row, palette):
        name = row["id"]
        data = bpy.data.meshes.new(name)
        if row["type"] in ("raw", "roast") and row.get("rule") != "fish":
            center = Vector([(min(axis)+max(axis))/2 for axis in zip(*self.points)])
        else:
            center = Vector()
        data.from_pydata([(p-center)*.001 for p in self.points], [], self.faces)
        slots = list(dict.fromkeys(self.colors))
        for key in slots:
            data.materials.append(palette[key])
        for face, key in zip(data.polygons, self.colors):
            face.material_index = slots.index(key)
        bm = bmesh.new()
        bm.from_mesh(data)
        if row.get("raw", name) == "BoarMeat":
            # 울퉁불퉁한 껍질의 비평면 다각형을 Unity가 임포트 중 버리지 않게 한다.
            bmesh.ops.triangulate(bm, faces=list(bm.faces))
        bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
        assert all(e.is_manifold for e in bm.edges), name
        # 기존 인벤토리 소품처럼 곡면은 부드럽게, 단면과 칼날 모서리는 각을 살린다.
        for face in bm.faces:
            face.smooth = True
        for edge in bm.edges:
            edge.smooth = edge.calc_face_angle() < radians(42)
        bm.to_mesh(data)
        bm.free()
        data.update()
        obj = bpy.data.objects.new(name, data)
        bpy.context.collection.objects.link(obj)
        return obj


def rabbit(g, cooked):
    # 허벅지에서 정강이로 꺾이는 곡선은 구이와 스튜에도 같이 쓴다.
    g.joint((4, 0, -7), (128, 0, 24), 9)
    start = len(g.faces)
    leg = [(-140, 8, 8, 12), (-136, 7, 22, 29), (-124, 5, 35, 43), (-105, 3, 43, 52),
           (-80, 0, 46, 55), (-55, -4, 44, 51), (-31, -8, 36, 43), (-10, -11, 28, 32),
           (6, -10, 23, 25), (23, -5, 20, 20), (47, 3, 15, 16), (65, 8, 11, 12), (70, 10, 7, 9)]
    with g.pose(scale=.935 if cooked else 1):
        main = "skin" if cooked else "meat"
        first = len(g.points)
        g.loin(leg, lambda i, j: "dark" if 15 <= j <= 20 or (i > 9 and j < 8) else main,
               24, caps=("dark", main))
        g.oval((-48, -21, -16), (56, 23, 32), main, 16, 9, (0, 16, 0))
        g.contour(first)
        stripe = g.surface(start)
        if cooked:
            for x in (-95, -57):
                path = [(x+(j-9)*1.7, 33-j*4, 0) for j in range(19)]
                stripe(path, [.4+5*sin(pi*j/18) for j in range(19)], "dark")
                stripe(path, [.2+2.4*sin(pi*j/18) for j in range(19)], "scorch", lift=1.15)
        else:
            for s in sides:
                g.tube([(-76, s*39, 24), (-42, s*36, 11), (-9, s*27, -1),
                        (19, s*19, 0), (46, s*14, 7), (70, s*8, 13)], [.6, 2, 3, 4, 3, .8], "sinew")
            for j in range(4):
                stripe([(-122+i*7, -26+10*j+6*sin(.4*i+j*.5), 0) for i in range(16)],
                       [.15+(1.7 if j == 1 else .6)*sin(i*pi/15) for i in range(16)],
                       "sinew" if j == 1 else "dark")


def venison(g, cooked):
    main = "crust" if cooked else "meat"
    profile = [(-110, -7, 24, 26), (-105, -5, 37, 35), (-91, -4, 48, 42), (-62, -1, 54, 46),
               (-21, 0, 58, 48), (20, 1, 60, 50), (60, 1, 58, 49), (103, 0, 53, 46),
               (109, 0, 51, 44), (110, 0, 44, 37)]
    with g.pose(scale=.935 if cooked else 1):
        g.loin(profile, main, 32, .78, (main, "cut"))
        g.contour(0)
        stripe = g.surface()
        for j in range(8):
            y = (j-3.5)*9
            span = 31-abs(y)*.36
            stripe([(110, y+9*t+3*sin(t*3+j*.6), span*t) for t in [i/6-1 for i in range(13)]],
                   [.18+1.1*sin(i*pi/12)**2 for i in range(13)], "grain" if cooked else main, (1, 0, 0), .25)
        if cooked:
            for x in (-55, 2, 59):
                stripe([(x-24+2*i, 46-i*4, 0) for i in range(25)],
                       [.6+(4.3+sin(i*3))*sin(i*pi/24)**.6 for i in range(25)], "scorch")
        else:
            for j in range(3):
                stripe([(-101+i*8, -22+j*11+7*sin(i*.22+j*.3)+.55*i, 0) for i in range(26)],
                       [.2+(1, 5, 1.5)[j]*(1+.4*sin(i*.6))*sin(i*pi/25) for i in range(26)],
                       "silverskin")


def boar(g, cooked):
    for i, x in enumerate((-74, -25, 25, 74)):
        with g.pose((x, 0, 0), (0, 0, -x*.065)):
            g.tube([(0, 5, -26), (0, 42, -15), (0, 72, 6), (0, 88, 20-i*1.8)],
                   [13, 10, 9, 10], "bone", 12)
            g.oval((0, 88, 20-i*1.8), (11, 8, 9), "bone", 10, 5)
    with g.pose((0, -29, 0), scale=.935 if cooked else 1):
        start = len(g.faces)
        layers = [(-49, 88, 47), (-45, 101, 59), (-31, 105, 64), (-17, 105, 64),
                  (-12, 105, 64), (8, 104, 63), (27, 102, 62), (35, 100, 61), (43, 91, 54)]
        layers.extend((47+2*sin(pi*i/12), 88-7*i, 51-4*i) for i in range(13))
        rind = "crackling" if cooked else "skin"
        bands = ["meat", "meat", "meat", "fat", "meat", "fat"]
        def skin(i, a, x, y, z):
            relief = noise.noise(Vector((x*.056, y*.073, .84)))
            # 중심으로 갈수록 고리가 작아지므로 옆으로 휘는 폭도 줄인다.
            warp = min(1, layers[i][2]/35)
            return (x+3*warp*sin(a*3), y+2*warp*sin(5*a), z+3*sin(.064*x+.04*y+i*.3)+
                    (11 if cooked and i >= 8 else 3)*relief)
        g.stack(layers, lambda i, j: bands[i] if i < 6 else rind, 48, .53, skin, ("meat", rind))
        stripe = g.surface(start)
        for k in range(5):
            stripe([(-80+36*k+1.55*i, -49+4*i, 0) for i in range(25)],
                   [.16+(2 if cooked else .74)*sin(i*pi/24) for i in range(25)],
                   "scorch" if cooked else "fat", lift=.75)


def wolf(g, cooked):
    for s in sides:
        g.joint((s*48, 0, 0), (s*133, 0, -s*5), 13)
    shank = [(-111, 4, 14, 14), (-98, 5, 24, 23), (-78, 6, 33, 34), (-54, 5, 41, 41),
             (-25, 3, 46, 47), (4, 0, 48, 50), (39, -3, 47, 46), (63, -6, 41, 39),
             (84, -6, 34, 33), (100, -4, 23, 25), (105, -4, 16, 18)]
    start = len(g.faces)
    with g.pose(scale=.936 if cooked else 1):
        dark = "scorch" if cooked else "dark"
        g.loin(shank, lambda i, j: dark if (j+i//4) % 6 == 2 else "meat", 24, caps=(dark, dark))
        stripe = g.surface(start)
        for j in range(6):
            stripe([(-79+8*i, 0, -26+j*9+4*sin(i*.4+j*.25)) for i in range(21)],
                   [.1+1.5*sin(i*pi/20)**2 for i in range(21)], dark, (0, -1, 0))
        for a in (.74, 1.86, 2.94):
            path = []
            for i, (x, z, w, h) in enumerate(shank):
                t = a+.35*sin(i*.46)
                path.append((x, w*cos(t), z+h*sin(t)))
            g.tube(path, [1, 2, 4, 4, 3, 2, 3, 4, 4, 2, 1], "sinew")


def game_bird(g, cooked):
    # 팔다리를 벌리면 개구리처럼 보인다. 날개를 옆구리에 접고 목과 가는 발을 남겨 새로 읽히게 한다.
    body = [(-52, 9, 11, 11), (-47, 7, 20, 20), (-36, 5, 29, 29), (-20, 4, 35, 34), (-2, 2, 36, 34),
            (16, -1, 32, 30), (32, -4, 25, 23), (46, -5, 17, 15), (56, -3, 11, 9), (63, 1, 9, 5), (67, 3, 5, 3)]
    edge = "scorch" if cooked else "dark"
    with g.pose(scale=.94 if cooked else 1):
        g.loin(body, lambda i, j: "dark" if i > 7 or j in range(15, 22) else "skin", 24, caps=("dark", "dark"))
        # 가슴뼈를 따라 살이 솟는다.
        g.oval((-14, 0, 21), (31, 15, 19), "skin", 16, 9, (0, 6, 0))
        g.tube([(-42, 0, 9), (-56, 1, 13), (-68, 4, 12), (-78, 9, 7)], [15, 10.5, 9, 8.5], "skin", 14)
        g.oval((-79, 9.5, 6.5), (3.5, 6, 6), "bone", 10, 5, (0, 0, -30))
        for s in sides:
            # 어깨 → 팔꿈치 → 손목 → 날개 끝으로 접힌 Z자.
            g.tube([(-36, 27*s, 10), (-20, 36*s, 5), (2, 39*s, -2), (12, 37*s, -5)], [9, 10, 8, 6], "skin", 12)
            g.tube([(13, 38*s, -5), (-2, 42*s, 3), (-20, 42*s, 9), (-28, 40*s, 11), (-32, 37*s, 12)], [6, 7, 6, 4.4, 1.6], "skin", 12)
            g.tube([(-31, 38*s, 12), (-26, 41*s, 12), (-14, 44*s, 12), (8, 43*s, 7), (30, 35*s, 1), (40, 30*s, -1)],
                   [1.5, 4.2, 5.5, 5, 3.4, 1], edge, 10)
            g.tube([(14, 19*s, 1), (28, 23*s, 5), (43, 22*s, 8), (58, 19*s, 10), (66, 17*s, 11)],
                   [12, 14.5, 11.5, 6.5, 4.5], "skin", 14)
    for s in sides:
        g.tube([(62, 17*s, 10), (68, 16*s, 11), (82, 14*s, 12), (98, 12*s, 12)], [3.6, 3.2, 2.6, 3.2], "leg")
        for j in (-1, 0, 1):
            g.tube([(97, 12*s, 12), (107, (12+j*5)*s, 14), (115-abs(j)*3, (12+j*8)*s, 10)],
                   [2.6, 1.9, .7], edge if cooked else "leg", 6)
        g.tube([(97, 12*s, 12), (99, 12*s, 6), (103, 12*s, 2)], [2.4, 1.6, .6], edge if cooked else "leg", 6)


def poultry(g, cooked):
    # 가슴에서 꼬리로 갈수록 좁아진다.
    body = [(-117, -9, 13, 16), (-110, -5, 35, 35), (-94, -2, 52, 51), (-71, 3, 65, 59),
            (-44, 5, 70, 63), (-9, 3, 71, 62), (25, 0, 68, 57), (51, -7, 59, 49),
            (73, -13, 45, 36), (85, -17, 26, 25), (90, -18, 14, 16)]
    edge = "scorch" if cooked else "dark"
    with g.pose(scale=.94 if cooked else 1):
        g.loin(body, lambda i, j: "dark" if i == 0 or j in range(13, 18) else "skin",
               20, caps=("dark", "dark"))
        g.oval((83, 0, -16), (22, 22, 17), "dark")
        g.contour(0)
    for s in sides:
        with g.pose(scale=.94 if cooked else 1):
            g.oval((-66, s*57, -17), (47, 24, 26), "dark", 14, 7, (0, -24, s*7))
            g.oval((-57, s*72, -1), (38, 14, 17), "skin", 12, 7, (0, 27, s*-6))
            g.tube([(-84, s*69, 11), (-80, s*62, 23), (-52, s*54, 32)], [13, 10, 3], edge)
            with g.pose((36, s*61, -6), (0, -18, -s*24)):
                g.loin([(-42, 0, 14, 13), (-34, 0, 30, 31), (-18, 0, 36, 38), (5, 0, 37, 40),
                        (25, 1, 29, 33), (40, 2, 21, 23), (60, 4, 12, 13), (67, 5, 10, 10)],
                       lambda i, j: "dark" if i > 5 or (cooked and cos(2*pi*j/16)*s > .7) else "skin",
                       16, caps=("dark", "dark"))
        g.joint((74, s*44, 12), (121, s*23, 27), 9)


def shark(g, cooked):
    with g.pose(scale=.94 if cooked else 1):
        start = len(g.faces)
        red = "ring" if cooked else "red"
        def shape(i, a, x, y, z):
            return x*(1-.29*sin(a)), y+6*cos(2*a), z
        g.stack([(-30, 89, 70), (-29, 96, 76), (-25, 101, 81), (-17, 102, 81),
                 (19, 102, 81), (26, 101, 80), (29, 96, 76), (30, 89, 70)],
                lambda i, j: "flesh" if i in (0, 6) else "skin", 40, warp=shape, caps=("flesh", "flesh"))
        stripe = g.surface(start)
        for s in sides:
            for k in sides:
                for j in range(4):
                    path = [(k*(12+i*4+j*5), 39-12*j-2*i-8*sin(i*.28), 0) for i in range(13)]
                    stripe(path, [.15+.74*sin(pi*i/12) for i in range(13)],
                           "bone" if not cooked else red, (0, 0, s), .4)
            with g.pose(rot=(90-90*s, 0, 0)):
                g.oval((0, -6, 29), (21, 19, 2.3), red, 18, 4)
                g.oval((0, -6, 30), (14, 13, 3), "bone", 16, 5)
                for k in sides:
                    g.oval((k*78, -16, 29), (10, 26, 2.2), red, 12, 4, (0, 0, 15*k))
                if cooked:
                    for x in (-46, 0, 46):
                        g.tube([(x-19, -64, 30), (x-12, -39, 30), (x+12, 19, 30), (x+19, 43, 30)],
                               [.8, 3.8, 3.8, .8], "scorch")
                else:
                    for k in sides:
                        g.tube([(k*18, -11, 30), (k*31, -19, 30), (k*49, -41, 30), (k*59, -56, 30)],
                               [.5, 2, 1.6, .6], "bone")


def crab(g, cooked):
    rim, leg, claw, tip = ("dark", "shell", "shell", "scorch") if cooked else ("leg", "leg", "claw", "tip")
    # 등딱지의 양쪽 모서리를 뾰족하게 올리고 앞 가장자리에 작은 톱니를 남긴다.
    def shell(i, a, x, y, z):
        spike = (1+.065*cos(12*a)) if i in (2, 3) else 1
        return x*(1-.13*sin(a))*spike, y+5*cos(2*a), z+2*cos(4*a)
    start = len(g.faces)
    g.stack([(-16, 39, 32), (-11, 57, 45), (-4, 71, 52), (1, 72, 52),
             (6, 62, 48), (15, 50, 41), (21, 33, 29), (24, 17, 15)],
            lambda i, j: rim if i in (1, 3) else "shell", 32, warp=shell, caps=(rim, "shell"))
    stripe = g.surface(start)
    g.oval((0, 0, -14), (49, 40, 10), "belly" if cooked else leg, 16, 6)
    for s in sides:
        g.oval((s*24, -46, 4), (7, 8, 7), rim)
        g.oval((s*24, -50, 7), (5, 5, 6), tip, 8, 5)
        for i, (x, y, u, v) in enumerate(((103, -33, 137, -18), (106, -1, 135, 26),
                                         (95, 30, 116, 68), (66, 55, 70, 102))):
            knee = (s*x, y, 9-i*3)
            ankle = (s*(u-4), v-10, -12)
            g.tube([(s*37, -26+i*18, -10), (s*(x-14), y-2, 5-i*3), knee], [7, 7, 5], leg)
            g.oval(knee, 6, rim, 8, 4)
            g.tube([knee, ankle], [5.5, 4], leg)
            g.tube([ankle, (s*u, v, -23)], [4.2, .7], tip)
            g.oval(ankle, 4.3, rim if cooked else tip, 7, 4)
        g.tube([(s*37, -31, -6), (s*79, -50, 1), (s*74, -72, 2)], [11, 11, 9], leg, 10)
        with g.pose((s*61, -77, 3), (0, 0, 18*s)):
            g.oval((0, 0, 0), (25, 20, 18), claw, 14, 8, exponent=.82)
            for k in sides:
                base, mid = (-s*11, k*10, 0), (-s*36, k*10, k*3)
                g.tube([base, (-s*24, k*12, k*3), mid], [9, 8, 5], claw)
                g.tube([mid, (-s*43, k*8, k*3), (-s*49, k*3, k*2)], [5.4, 3.8, .65], tip)
    if cooked:
        for y in (-20, 0, 20):
            stripe([(x, y+x*.22, 0) for x in range(-44, 45, 4)],
                   [.2+3*sin(pi*j/22) for j in range(23)], "scorch")


# 꼬리자루에서 주둥이까지의 단면. 머리의 끝 15%에 넓은 단면을 남긴다.
fish_body = {
    "Perch": [(-142, 1, 7, 14), (-124, 2, 11, 18), (-96, 6, 17, 32), (-73, 9, 23, 45),
              (-42, 12, 30, 59), (-8, 13, 35, 68), (28, 12, 36, 71), (55, 9, 35, 67),
              (77, 5, 32, 58), (99, 0, 30, 46), (128, -4, 24, 34), (150, -9, 15, 21),
              (163, -12, 8, 10)],
    "Pike": [(-192, 0, 7, 12), (-171, 2, 10, 17), (-153, 3, 14, 25), (-125, 3, 18, 31),
             (-73, 3, 22, 36), (-14, 2, 25, 39), (61, 0, 26, 38), (104, -2, 24, 34),
             (131, -4, 21, 28), (155, -6, 18, 21), (169, -9, 17, 15), (200, -12, 18, 12),
             (227, -11, 20, 12), (237, -9, 17, 10), (241, -10, 10, 7)],
    "Salmon": [(-172, 2, 7, 14), (-146, 2, 12, 20), (-115, 3, 17, 29), (-86, 5, 24, 41),
               (-35, 7, 31, 54), (12, 7, 35, 61), (54, 5, 35, 60), (94, 3, 31, 51),
               (128, 0, 27, 40), (158, -4, 22, 29), (184, -9, 15, 19), (201, -9, 7, 9)]
}


def fish(g, kind, cooked, head=False):
    perch, pike = kind == "Perch", kind == "Pike"
    body = fish_body[kind]
    ink = "scorch" if cooked else ("bar" if perch else "pupil" if pike else "spot")
    light = "belly" if not cooked or pike or perch else "silver"
    fin = "fin"
    accent = "bar" if perch else "top"
    def skin(i, j):
        up = sin((j+.5)*pi/12)
        if up > .61:
            return "top"
        if up < -.53:
            return light
        if kind == "Salmon" and not cooked and abs(up) < .24 and 1 <= i <= 7:
            return "blush"
        return "side"

    def flank(x, a, s, offset=0):
        z, w, h = blend(body, x)
        return (x, s*(w*cos(a)+offset), z+h*sin(a))

    # 수프에는 머리 단면까지만 남긴다.
    start = len(g.faces)
    g.loin(body[7:] if head else body, skin, 24, caps=(light, "side"))
    stripe = g.surface(start)
    eye, jaw, lip, size = (124, 85, 161, 12) if perch else (148, 113, 237, 9) if pike else (159, 113, 199, 10)
    for s in sides:
        x, y, z = flank(eye, .37, s)
        g.oval((x, y, z), (size, size*.54, size), light, 12, 6)
        g.oval((x+1, y+s*size*.36, z), (size*.78, size*.36, size*.8), ink, 10, 6)
        g.oval((x+size*.22, y+s*size*.67, z+size*.24), size*.17, light, 6, 4)
        g.tube([flank(jaw-13*cos(a*1.5), a, s) for a in [-1+j*.21 for j in range(11)]],
               [.4, 1, 1.6, 2, 2, 2, 2, 2, 1.6, 1, .4], accent, 6)
        g.tube([flank(eye+(lip-eye)*j/8, -.35+.23*j/8, s) for j in range(9)],
               [.5, 1, 1.5, 1.7, 1.7, 1.7, 1.5, 1, .6], ink, 6)
    if head:
        return

    def web(rays, base, edge, y=0, lean=0):
        # 지느러미 뿌리부터 끝까지 두께를 가늘게 하고 살 사이의 막을 사선으로 접는다.
        for i in range(len(rays)-1):
            rows = []
            for t, w in ((0, 2.2), (.78, 1.38), (1, .65)):
                row = []
                for j, sign in ((i, -1), (i+1, -1), (i+1, 1), (i, 1)):
                    x, z, a, b = rays[j]
                    row.append((x+(a-x)*t, y+lean*t+sign*w+(.9 if j%2 else 0), z+(b-z)*t))
                rows.append(row)
            g.rings(rows, lambda k, j: edge if k and cooked else base, caps=(base, edge))
        for x, z, a, b in rays[::2]:
            g.tube([(x, y, z), (a, y+lean, b)], [2.5, .85], edge, 5)

    tail = body[0][0]
    tip, height = (-237, 57) if perch else (-289, 47) if pike else (-269, 59)
    web([(tail+8, 13, tip+7, height), (tail+3, 9, tip, height*.83),
         (tail, 4, tip+19, 14), (tail, 0, tip+22, 1), (tail, -5, tip+19, -18),
         (tail+3, -9, tip+12, -height*.7), (tail+8, -12, tip+4, -height*.91)], fin, ink if cooked else accent)
    if perch:
        dorsal = fin if cooked else "dorsal"
        web([(-45+12*i, 58, -66+15*i, h) for i, h in enumerate((71, 103, 93, 118, 103, 124, 104, 118, 93, 105))],
            dorsal, ink)
        web([(-108, 24, -125, 43), (-92, 34, -105, 71), (-76, 43, -76, 77), (-59, 44, -55, 60)], dorsal, ink)
    elif pike:
        web([(-168, 13, -196, 40), (-151, 18, -177, 64), (-135, 21, -150, 79),
             (-116, 24, -119, 76), (-92, 28, -88, 35)], fin, ink)
    else:
        web([(-52, 47, -79, 66), (-31, 49, -58, 82), (-14, 49, -40, 103),
             (4, 49, -19, 109), (25, 50, 28, 62)], fin, ink)
        web([(-127, 25, -142, 36), (-117, 27, -128, 47), (-99, 28, -97, 36)], fin, ink)
    x = -120 if pike else -69
    depth = -57 if pike else -76
    web([(x-30, -14, x-54, depth+19), (x-15, -19, x-41, depth+13),
         (x, -22, x-23, depth), (x+17, -22, x+21, -31)], fin, ink if cooked else accent)
    for s in sides:
        web([(5, -24, -34, depth+3), (14, -25, -15, depth-7), (30, -25, 24, depth+22)],
            fin, ink if cooked else accent, s*7, s*8)
        w = blend(body, jaw)[1]
        web([(jaw-9, -5, jaw-71, -25), (jaw-8, -10, jaw-58, -37), (jaw, -15, jaw-29, -39)],
            fin, ink if cooked else accent, s*(w-3), s*12)
        if perch:
            for i, x in enumerate((-106, -68, -28, 12, 53)):
                path = [flank(x+5*sin(j*.36), 1.05-j*.14, s) for j in range(12)]
                stripe(path, [3, 6, 8, 9, 9, 8, 8, 7, 6, 5, 3, .55], "bar", (0, s, 0), 1.05)
        elif not cooked or pike:
            for i in range(11):
                for j in range(2):
                    if cooked and (i+j*3)%4:
                        continue
                    x = (-142+i*22+j*9 if pike else -109+i*18+j*8)+5*sin(3*i+j)
                    a = -.29+j*.63+.16*sin(i*3) if pike else .54+j*.34+.19*cos(i*4+j)
                    r = (4.9 if pike else 3.2)*(.83+.17*cos(i*4+j))
                    g.oval(flank(x, a, s), (r*1.35, r*.44, r), light if cooked else "spot",
                           6, 4, (s*a*36, 0, 0))
        if cooked:
            for x in ([-109, -52, 5, 62] if pike else [-78, -34, 10]):
                path = [flank(x+14-j*3.5, .71-j*.15, s) for j in range(9)]
                stripe(path, [.4, 3, 4, 5, 5, 5, 4, 3, .4], ink, (0, s, 0), 1.25)
                inside = "flesh" if kind == "Salmon" else light
                stripe(path[1:-1], [.3, 2, 3, 3, 3, 2, .3], inside, (0, s, 0), 1.65)


def meat(g, kind, cooked):
    if kind in fish_body:
        with g.pose(scale=(.965, .935, .94) if cooked else 1):
            fish(g, kind, cooked)
    elif kind in ("BirdMeat", "ChickenMeat"):
        (game_bird if kind == "BirdMeat" else poultry)(g, cooked)
    else:
        makers = dict(RabbitMeat=rabbit, Venison=venison, WolfMeat=wolf, BoarMeat=boar, SharkMeat=shark, Crab=crab)
        makers[kind](g, cooked)


def bowl(g, broth, height):
    # 속껍질과 국물 사이에 얇은 턱을 남긴다. 바닥은 평평하다.
    with g.pose(scale=(1, 1, height/80)):
        g.stack([(0, 32, 32), (4, 43, 43), (13, 57, 57), (27, 69, 69), (44, 79, 79),
                 (62, 86, 86), (78, 88, 88), (80, 86, 86), (80, 82, 82), (77, 79, 79), (69, 78, 78)],
                lambda i, j: "coconutShell" if i < 8 else "coconutFlesh", 40,
                warp=lambda i, a, x, y, z: (x+1.5*sin(6*a), y+1.7*cos(5*a),
                                             z+(1.3*sin(5*a)+.8*cos(11*a) if 4 < i < 10 else 0)),
                caps=("coconutShell", broth))
        for j in range(23):
            a = j*2.4
            path = [(r*cos(a)+1.5*sin(6*a), r*sin(a)+1.7*cos(5*a), z)
                    for r, z in ((57, 13), (69, 27), (79, 44), (86, 62), (88, 75-j%5))]
            g.tube(path, [.3, .8, .8+j%3*.25, .85, .15], "coconutShell", 5)
    for j in range(14):
        a = j*2.4
        r = 68-j%4*5
        g.oval((r*cos(a), r*sin(a), height*.861), (2+j%3, 2+j%3, 1.35), broth, 7, 4)


def berry(g, x, y, z, radius=10):
    g.oval((x, y, z), (radius, radius, .94*radius), "berry", 12, 7)
    g.oval((x+1, y, z+.89*radius), (2.8, 2.8, 1.1), "coconutShell" if "coconutShell" in g.colors else "crust", 6, 4)


def banana(g, at, tilt, toasted):
    with g.pose(at, (tilt, -9, 17)):
        g.stack([(-6, 11, 12), (-5, 14, 15), (4, 14, 15), (6, 12, 13)],
                "banana", 12, .84, caps=("banana", "fat" if toasted else "banana"))
        for j in range(3):
            a = j*2*pi/3
            g.oval((4*cos(a), 4*sin(a), 6), (1.6, 2.1, .8), "crackling" if toasted else "dark", 6, 4)


def coconut(g, at, angle, toasted=False):
    with g.pose(at, (18, 0, angle)):
        g.loin([(-17, 4, 3, 2), (-10, 1, 7, 3), (0, 0, 8, 3), (11, 2, 7, 3), (18, 5, 3, 2)],
               lambda i, j: "ring" if toasted and i in (0, 3) else "coconutFlesh",
               8, .55, ("ring" if toasted else "coconutShell",)*2)


def soup(g, kind):
    broth, height = {
        "RabbitMeat": ("berrySoup", 76), "WolfMeat": ("darkSoup", 78),
        "BirdMeat": ("goldSoup", 73), "ChickenMeat": ("coconutBroth", 81),
        "Crab": ("clearBroth", 92), "Pike": ("coconutBroth", 83), "Meat": ("stewBroth", 78)
    }[kind]
    with g.pose(scale=(1.16, 1.16, 1) if kind == "Crab" else 1):
        bowl(g, broth, height)
    z = height*.8625
    if kind == "RabbitMeat":
        with g.pose((0, 8, z+14), (0, -20, 32), .515):
            rabbit(g, True)
        for x, y in ((-52, 30), (-24, 45), (15, -36), (41, -43), (55, -13)):
            berry(g, x, y, z+4, 11)
    elif kind == "WolfMeat":
        for x, y, a in ((-33, -23, -12), (25, -25, 21), (27, 29, -32)):
            with g.pose((x, y, z+7), (9, 8, a)):
                g.oval((0, 0, 0), (27, 24, 20), "meat", 14, 8, exponent=.57)
                for k in (-10, 6):
                    g.tube([(-23, k-4, 16), (-10, k-2, 20), (8, k+2, 20), (23, k, 16)],
                           [.8, 2, 2, .65], "sinew")
        g.joint((-22, 12, z-9), (-38, 34, z+33), 11)
    elif kind in ("BirdMeat", "ChickenMeat"):
        bird = kind == "BirdMeat"
        for s in sides:
            with g.pose((27*s, 2, z+14), (0, -23, 90-s*22), .83 if bird else 1):
                g.joint((0, 0, 0), (54, 0, 7), 7)
                g.loin([(-42, -3, 11, 13), (-35, -1, 21, 19), (-21, 0, 25, 24),
                        (-6, 0, 23, 22), (10, 1, 18, 16), (24, 2, 11, 10), (31, 4, 8, 8)],
                       lambda i, j: "dark" if i in (0, 5) or j in (7, 8) else "skin",
                       18, caps=("dark", "dark"))
        for i, (x, y) in enumerate(((-52, 10), (-12, -49), (21, -51), (57, 0))):
            if bird:
                banana(g, (x, y, z+3), i*10-13, False)
            else:
                coconut(g, (x, y, z+2), i*63+71)
    elif kind == "Meat":
        # 대표 요리가 아닌 냄비 요리: 무엇을 넣었든 어울리는 잡탕.
        for x, y, a in ((-30, 14, -20), (22, 27, 31), (6, -28, 8), (47, -14, -35)):
            with g.pose((x, y, z+4), (7, -6, a)):
                g.oval((0, 0, 0), (19, 17, 14), "meat", 14, 8, exponent=.6)
        for x, y in ((-45, -22), (-8, 52), (31, -48)):
            berry(g, x, y, z+4, 9)
        for x, y, a in ((-57, 12, 70), (56, 20, 15), (-20, -53, 130)):
            coconut(g, (x, y, z+2), a)
    elif kind == "Crab":
        with g.pose((0, -19, z+17), (6, 0, 0), .79):
            crab(g, True)
    else:
        with g.pose((-101, 13, z-21), (0, -20, 0), .736):
            fish(g, kind, True, head=True)
        for x, y, a in ((-37, -19, -17), (27, -30, 21)):
            with g.pose((x, y, z+8), (0, -19, a)):
                g.stack([(-19, 26, 20), (10, 26, 20), (14, 24, 18), (15, 19, 14)],
                        "top", 20, caps=("top", "side"))
                g.oval((0, 0, 15), (6, 5, 2), "coconutFlesh")
        for x, y, a in ((-53, 26, 65), (-2, 49, -12), (51, -7, 59)):
            coconut(g, (x, y, z+2), a)


def plate(g, size):
    with g.pose(scale=(size[0]/.22, size[1]/.22, 1)):
        g.stack([(0, 76, 76), (2, 85, 85), (9, 102, 102), (15, 109, 109), (19, 110, 110),
                 (21, 108, 108), (21, 104, 104), (19, 102, 102), (20, 100, 100),
                 (19, 97, 97), (12, 88, 88), (8, 79, 79)], "woodPlate", 40,
                warp=lambda i, a, x, y, z: (x+.8*sin(4*a), y+.6*cos(7*a), z))


def sauce(g, count):
    for x, y, w, h in ((0, -39, 75, 29), (-24, 30, 51, 37), (33, 30, 49, 23), (19, -65, 12, 7)):
        g.oval((x, y, 8), (w, h, 3), "berry", 16, 5)
    for x, y in [(43, -54), (62, -39), (63, -15), (20, -62)][:count]:
        berry(g, x, y, 20, 11)


def fry(g, kind, size):
    plate(g, size)
    if kind == "Venison":
        sauce(g, 4)
        for i in range(3):
            with g.pose((-44+i*42, -13+18*i, 27), (0, -17, -21+i*5)):
                g.loin([(-19, 0, 40, 16), (-16, 0, 46, 18), (15, 0, 46, 18),
                        (19, 0, 42, 16), (20, 0, 36, 12)], "crust", 20, .72, ("cut", "cut"))
                for j in (-1, 0, 1):
                    g.tube([(20, j*16-8, -7), (20, j*16, 1), (20, j*16+7, 8)], [.4, 1.3, .5], "grain", 6)
                    g.tube([(-15, j*23-4, 16), (0, j*23, 18), (16, j*23+4, 16)], [.5, 2, .5], "scorch", 6)
    elif kind == "BoarMeat":
        for i, (x, y, z, a) in enumerate(((-48, -8, 24, 20), (-9, -40, 23, -15), (31, -22, 23, 11),
                                           (47, 21, 24, 24), (-20, 30, 23, -17), (0, 3, 45, 32))):
            with g.pose((x, y, z), (i*4-9, 9, a)):
                g.stack([(-14, 17, 15), (-12, 22, 19), (2, 22, 19), (9, 22, 19), (14, 19, 16)],
                        lambda k, j: ("meat", "meat", "fat", "crackling")[k], 12, .45,
                        caps=("meat", "crackling"))
        for at in ((-44, -48, 16), (32, -57, 17), (6, 54, 17), (-41, 18, 38), (39, -6, 40)):
            banana(g, at, at[0]*.4, True)
    elif kind == "SharkMeat":
        with g.pose((0, 0, 28), (0, 0, 14), (.79, .79, .61)):
            shark(g, True)
        for x, y, a in ((-38, 14, 25), (33, -21, -20), (17, 34, 28), (-26, -39, -3)):
            coconut(g, (x, y, 48), a, True)
    elif kind == "Perch":
        with g.pose((22, -9, 30), (-90, 0, 0), (.66, .55, .56)):
            meat(g, kind, True)
        for j in range(10):
            x, y = -62+j*13, (-1)**j*(46+j%4*3)
            with g.pose((x, y, 11), (4, 12, j*53)):
                g.stack([(-3, 3, 3), (2, 3.5, 3.5), (3, 2.6, 2.6)], "saltGrain", 4)
    else:
        sauce(g, 3)
        with g.pose((-6, 6, 8), (0, 0, 18)):
            g.stack([(0, 69, 37), (7, 75, 42), (16, 76, 42), (30, 73, 39), (37, 67, 34)],
                    lambda i, j: "top" if i < 2 else "flesh", 24, .56, caps=("top", "flesh"))
            for x in (-46, -16, 14, 44):
                g.tube([(x-6, -34, 35), (x+3, -21, 37), (x+9, 0, 37),
                        (x-2, 24, 37), (x-5, 34, 35)], [1, 1.9, 2.1, 1.8, .7], "silver")


def frying_pan(g):
    # 안쪽 조리면은 6mm, 테두리는 46mm. 손잡이 구멍은 안쪽 벽까지 연결한다.
    g.stack([(0, 97, 97), (2, 105, 105), (6, 111, 111), (35, 126, 126),
             (40, 130, 130), (45, 130, 130), (46, 128, 128), (46, 124, 124),
             (44, 122, 122), (37, 120, 120), (12, 107, 107), (7, 102, 102), (6, 96, 96)],
            lambda i, j: "worn" if i == 6 or (i in (5, 7) and j%9 < 3) else "iron",
            56, caps=("iron", "iron"))
    g.loin([(109, 28, 27, 8), (128, 31, 23, 10), (157, 36, 14, 8), (189, 38, 16, 9)],
           "iron", 16, .56)
    for s in sides:
        g.oval((111, 15*s, 28), (4, 6, 6), "worn")
    g.loin([(155, 36, 17, 12), (164, 37, 20, 15), (182, 38, 19, 14), (237, 41, 16, 13),
            (277, 44, 19, 14), (294, 45, 19, 14), (298, 45, 17, 12)], "wood", 16, .68)
    g.loin([(151, 36, 16, 12), (154, 36, 20, 15), (170, 37, 21, 16), (173, 37, 20, 15)],
           "worn", 16, .7)
    with g.pose((312, 0, 46)):
        g.rings([[(w*cos(a), h*sin(a), z) for a in angles(24)] for z, w, h in
                 ((-12, 9, 9), (-12, 16, 18), (-9, 19, 21), (9, 19, 21),
                  (12, 16, 18), (12, 9, 9), (10, 7, 7), (-10, 7, 7))],
                lambda i, j: "iron" if i >= 5 else "wood", closed=True)
    for start in (181, 251):
        cord = []
        for j in range(81):
            a, x = j*pi/8, start+j*.435
            r = 16+abs(x-235)*.054
            cord.append((x, (r+1)*power(cos(a), .68), 38+(x-182)*.065+(r-2.6)*power(sin(a), .68)))
        g.tube(cord, 3.45, "cord", 7)


def bananas(g):
    # 껍질의 오각 능선, 꼭지와 마른 꽃받침을 살리고 송이마다 휨과 길이를 다르게 한다.
    for j, (angle, spread, length) in enumerate(((31, 7, .93), (-2, -9, 1), (-33, 7, .94), (14, 40, .88))):
        with g.pose((38, 0, 82), (spread, angle, 0), length):
            rows = []
            for i in range(23):
                t = i/22
                a = t*1.84
                r = 6+15*sin(pi*t)**.52
                p = Vector((-104*(1-cos(a)), 12*sin(a)*sin(j*5), -108*sin(a)))
                u, v = Vector((cos(a), 0, -sin(a))), Vector((0, 1, 0))
                rows.append([p+r*(1+.036*cos(5*b))*(u*cos(b)+v*sin(b)) for b in angles(25)])
            g.rings(rows, "peel")
            g.tube([p, p+Vector((-4, 0, 1)), p+Vector((-8, 0, 4))], [6.1, 5, 3.8], "tip")
    g.tube([(38, 0, 75), (43, 0, 90), (55, 0, 110), (60, 0, 116)], [18, 14, 9, 9], "stalk")
    g.oval((60, 0, 116), (9, 9, 2), "tip", rot=(0, 32, 0))


def additional_icons():
    return [
        dict(id="Banana", type="icon", colors=dict(peel=(.94, .57, .023), tip=(.085, .032, .008), stalk=(.29, .21, .026))),
        dict(id="Fish", raw="Salmon", type="icon", colors=dict(top=(.028, .13, .14), side=(.27, .45, .42),
             belly=(.82, .84, .73), blush=(.42, .58, .52), spot=(.019, .043, .035))),
        dict(id="RoastFish", raw="Salmon", type="icon", colors=dict(top=(.14, .052, .014),
             side=(.45, .21, .044), flesh=(.9, .57, .28)))
    ]


def make(row):
    g = Shape()
    name, group = row["id"], row["type"]
    colors = dict(order["sharedColors"])
    if group == "icon":
        if name == "Banana":
            bananas(g)
        else:
            with g.pose(scale=(.83, 1, 1.18)):
                meat(g, "Salmon", name == "RoastFish")
    elif group == "dish":
        kind = row["needs"][0]["item"]
        if kind in roasts:
            colors.update(models[roasts[kind]]["colors"])
        if row["tool"] == "pot":
            soup(g, kind)
        else:
            fry(g, kind, row["size"])
        # 접시 위의 작은 재료는 같은 계열의 색을 공유해 렌더러 재질 슬롯을 아낀다.
        aliases = {
            "RabbitMeat": {"bone": "coconutFlesh", "scorch": "coconutShell"},
            "Crab": {"belly": "coconutFlesh"},
            "Perch": {"dorsal": "top", "fin": "top", "belly": "saltGrain"},
            "Salmon": {"crust": "top"},
            "SharkMeat": {"bone": "coconutFlesh"},
            "Pike": {"belly": "coconutFlesh", "side": "coconutBroth", "scorch": "coconutShell"},
            "ChickenMeat": {"bone": "coconutFlesh"},
            "BirdMeat": {"bone": "coconutFlesh"},
        }
        g.colors = [aliases.get(kind, {}).get(k, k) for k in g.colors]
    elif group == "tool":
        frying_pan(g)
    else:
        meat(g, row.get("raw", name), group == "roast")
    colors.update(row.get("colors", {}))
    colors.setdefault("fin", (.19, .073, .018) if group == "roast" or name == "RoastFish" else (.116, .18, .22))
    if "dorsal" in g.colors:
        colors["dorsal"] = colors["top"]
    colors.update(pupil=(.015, .019, .012), silver=(.71, .67, .59), berrySoup=(.39, .076, .029),
                  darkSoup=(.17, .057, .021), goldSoup=(.83, .45, .066), cord=(.53, .31, .13))
    palette = {}
    for key in dict.fromkeys(g.colors):
        rough = .31 if key in ("fat", "berry", "shell") or key.endswith(("Broth", "Soup")) else .5
        palette[key] = material(name+" "+key, colors[key], rough)
    return g.build(row, palette)


# FBX의 UV와 아이콘에 같은 원본 색 지도를 쓴다. 한 장으로 합쳐 재질 경계마다 그리기 호출이 늘지 않게 한다.
def grain(rng, x, y, nx, ny):
    grid = rng.standard_normal((ny+2, nx+2), dtype=np.float32)
    u, v = x*nx, y*ny
    i, j = u.astype(np.int32), v.astype(np.int32)
    a, b = u-i, v-j
    a, b = a*a*(3-2*a), b*b*(3-2*b)
    return ((grid[j, i]*(1-a)+grid[j, i+1]*a)*(1-b) +
            (grid[j+1, i]*(1-a)+grid[j+1, i+1]*a)*b).astype(np.float32)


def pattern():
    # 표면의 큰 얼룩, 미세한 요철, 길이 방향의 근섬유를 서로 다른 간격으로 만든다.
    rng = np.random.default_rng(219)
    y, x = np.mgrid[:340, :512].astype(np.float32)
    x, y = x/512, y/340
    def field(nx, ny, u=x, v=y):
        return grain(rng, u, v, nx, ny)
    coarse = field(7, 6)
    mid = field(31, 23)
    fine = field(102, 83)
    grit = field(235, 185)
    u = np.clip(x+.017*field(9, 9)+.006*mid+.002*grit, 0, 1)
    v = np.clip(y+.03*coarse+.008*field(39, 28)+.004*fine, 0, 1)
    fibers = field(28, 211, u, v)
    pore = field(143, 92, u, v)
    # 불규칙하게 갈라지는 마블링과 볶아진 가장자리를 만든다.
    fat = np.abs(field(16, 11, u, v)+.19*fibers)
    fat = np.clip(1-fat*5.3, 0, 1)*np.clip(.24+.44*field(10, 8)+.14*mid, 0, 1)
    grain_line = np.sin(70*v+5*coarse+1.4*mid)
    # 지느러미 방향과 평행한 반원들이 반 칸씩 엇갈려 겹치는 비늘.
    a = 51*x+.025*mid+.009*fine
    b = 29*y+.14*coarse+.032*mid
    arc = b%1-.5
    edge = (a+np.floor(b)*.5-.48*(arc*2)**2)%1
    scales = np.sin(2*pi*edge)*.14 + .41*np.exp(-((edge-.26)/.123)**2) - .37*np.exp(-((edge-.09)/.076)**2)
    return x, y, coarse, mid, fine, grit, fibers, pore, fat, grain_line, scales


def paint(row, key, rgb, maps):
    x, y, coarse, mid, fine, grit, fibers, pore, fat, lines, scales = maps
    kind = row.get("raw", row["id"])
    if row["type"] == "dish":
        kind = row["needs"][0]["item"]
    cooked = row["type"] in ("roast", "dish")
    base = np.array(rgb, np.float32)
    def mix(a, b, t):
        k = np.clip(t, 0, 1)[..., None]
        return a*(1-k)+np.asarray(b, np.float32)*k
    def tint(f):
        return base*np.maximum(f, .035)[..., None]
    weather = coarse*.23+mid*.23+fine*.19+grit*.16
    speck = np.clip(.85*pore+.57*grit+.33*fine-1.15, 0, 1)
    if key in ("iron", "worn", "cord"):
        return tint(.86+.56*weather+.13*fibers+.38*speck)
    if key in ("wood", "woodPlate", "coconutShell"):
        streak = fibers if key != "coconutShell" else np.sin(x*1020+fine+mid*2)
        return tint(.96+weather*.42+lines*.105+streak*.21+fine*.07)
    if key in ("bone", "silverskin", "sinew", "saltGrain", "coconutFlesh", "fat"):
        return tint(.95+weather*.19+fibers*.055)
    if key in ("berry", "banana") or key.endswith(("Broth", "Soup")):
        return tint(.97+weather*(.14 if key.endswith(("Broth", "Soup")) else .41)+speck*.16)
    if key in ("pupil", "scorch", "tip"):
        return tint(.83+.54*weather)
    if key == "peel":
        freckle = np.clip((mid*.5+fine*.85+grit*.7-1.76)*1.6, 0, 1)
        return mix(tint(.95+.15*coarse+.08*mid+.07*fibers), (.105, .032, .006), freckle)
    if key == "stalk":
        return tint(.9+.48*weather+.15*lines)
    if kind in fish_body and row["type"] != "dish":
        if key in ("fin", "dorsal"):
            rays = np.where(x < .23, np.arctan2(y-.43, .25-x)*37, x*349-y*91)
            return tint(.83+.22*weather+.22*np.sin(rays)+.13*np.cos(2*rays))
        if key in ("bar", "spot"):
            return tint(.87+weather*.28+scales*.4)
        body = np.clip((.86-x)*11, 0, 1)
        color = tint(1.02+scales*body*(.59 if cooked else .82)+.27*weather+grit*.063)
        if not cooked:
            if key == "side":
                band = np.clip((y-.45)*4, 0, 1)
                color = mix(color, models[kind]["colors"]["top"], band*.69)
                color = mix(color, (.86, .84, .74), (.39-y)*2.5)
            color = mix(color, (.88, .97, 1), np.maximum(0, scales+.16*fine-.28)*.76*body)
            return mix(color, (.02, .025, .012), speck*.22)
    elif kind == "Crab":
        color = tint(.87+weather*.57+.13*pore)
        return mix(color, (.045, .012, .008), speck*.78)
    elif not cooked and kind in ("ChickenMeat", "BirdMeat"):
        color = tint(.99+.22*weather+.045*fine-.13*speck)
        return mix(color, (.75, .19, .092), .1+.09*coarse)
    elif not cooked and kind == "SharkMeat" and key == "flesh":
        return mix(tint(.99+.16*weather+.046*fibers), (.9, .37, .29), .12+.11*lines)
    elif not cooked or key == "cut":
        strength = .56 if kind == "RabbitMeat" else .89
        color = tint(.99+strength*(weather+.25*fibers+.1*lines))
        if key == "skin":
            return mix(color, (.09, .037, .017), speck*.58)
        amount = .54 if kind == "Venison" else .78
        color = mix(color, (.95, .68, .51), fat*amount)
        return mix(color, (1, .87, .81), speck**2*.24)
    else:
        color = tint(1.02+.72*weather+.17*grit+.15*fibers)
        if kind in ("ChickenMeat", "BirdMeat"):
            color = mix(color, (.24, .037, .007), .12+.27*coarse+.11*mid)
    # 그을음 주변에 작은 캐러멜색 얼룩과 윤기를 남긴다.
    char = np.clip(-coarse*.41-mid*.51-fine*.26-grit*.19-.64, 0, 1)
    color = mix(color, (.054, .013, .004), char*.86)
    return mix(color, (.99, .78, .48), speck**2*.27)


def texture(row, obj, maps):
    data = obj.data
    name = row["id"]
    image = bpy.data.images.new(name+" Albedo", width=1024, height=1024, alpha=False)
    pixels = np.ones((1024, 1024, 4), dtype=np.float32)
    keys = [m.name.split()[-1] for m in data.materials]
    assert len(keys) <= 6, (name, keys)
    for i, (key, mat) in enumerate(zip(keys, data.materials)):
        rgb = paint(row, key, mat.diffuse_color[:3], maps)
        y, x = i//2*340, i%2*512
        pixels[y:y+340, x:x+512, :3] = np.clip(1.055*np.maximum(rgb, 0)**(1/2.4)-.055, 0, 1)
    image.pixels.foreach_set(pixels.ravel())
    image.update()
    if row["type"] != "icon":
        path = output(row, "model").parent / "Textures" / (name+"_BaseColor.png")
        path.parent.mkdir(parents=True, exist_ok=True)
        image.filepath_raw = str(path)
        image.file_format = "PNG"
        image.save()

    # 원통형 물체의 옆면은 길이 방향, 스테이크와 접시는 윗면이 끊어지지 않게 투영한다.
    uv = data.uv_layers.new(name="UVMap")
    low = np.min([v.co[:] for v in data.vertices], axis=0)
    high = np.max([v.co[:] for v in data.vertices], axis=0)
    coords = (np.array([v.co[:] for v in data.vertices])-low)/(high-low)
    kind = row.get("raw", name)
    for face in data.polygons:
        i = face.material_index
        key = keys[i]
        axis = max(range(3), key=lambda j: abs(face.normal[j]))
        if kind in fish_body or kind == "Banana":
            axis = 1
        elif key == "cut" and row["type"] != "dish":
            axis = 0
        elif key in ("woodPlate", "iron") or kind in ("SharkMeat", "Crab"):
            axis = 2 if abs(face.normal.z) > .34 else axis
        a, b = [(1, 2), (0, 2), (0, 1)][axis]
        for loop in face.loop_indices:
            p = coords[data.loops[loop].vertex_index]
            uv.data[loop].uv = ((i%2*512+7+498*p[a])/1024, (i//2*340+7+326*p[b])/1024)

    mat = material(name+" surface", (1, 1, 1), .34 if kind in fish_body or row["type"] == "roast" else .42)
    nodes, links = mat.node_tree.nodes, mat.node_tree.links
    shader = next(n for n in nodes if n.type == "BSDF_PRINCIPLED")
    tex = nodes.new("ShaderNodeTexImage")
    tex.image = image
    tex.location = (-590, 250)
    links.new(tex.outputs["Color"], shader.inputs["Base Color"])
    data.materials.clear()
    data.materials.append(mat)
    for f in data.polygons:
        f.material_index = 0
    return mat


def relief(mat):
    # FBX에는 범용 색 지도만 담고 아이콘에는 같은 지도에서 추출한 미세한 높낮이를 더한다.
    nodes, links = mat.node_tree.nodes, mat.node_tree.links
    tex = next(n for n in nodes if n.type == "TEX_IMAGE")
    shader = next(n for n in nodes if n.type == "BSDF_PRINCIPLED")
    bump = nodes.new("ShaderNodeBump")
    bump.inputs["Strength"].default_value = .41
    bump.inputs["Distance"].default_value = .00083
    links.new(tex.outputs["Color"], bump.inputs["Height"])
    links.new(bump.outputs["Normal"], shader.inputs["Normal"])


def check(row, obj):
    vertices = [v.co for v in obj.data.vertices]
    lo, hi = [Vector([f(v) for v in zip(*vertices)]) for f in (min, max)]
    size = hi-lo
    tris = sum(len(p.vertices)-2 for p in obj.data.polygons)
    slots = len(obj.data.materials)
    name = row["id"]
    print("CHECK", name, tris, "tris", slots, "materials", [round(v, 4) for v in size], flush=True)
    assert 1000 <= tris <= (7000 if row["type"] == "dish" else 5000), name
    assert slots <= 6 and all(abs(d/s-1) <= .15 for d, s in zip(size, row["size"])), name
    if row.get("rule") == "fish":
        tail = [p.y for p in vertices if p.x <= lo.x+.15*size.x]
        head = [p.y for p in vertices if p.x >= hi.x-.15*size.x]
        print("FISH", name, "head/tail", max(head)-min(head), max(tail)-min(tail), "up/down", hi.z, -lo.z)
        assert size.x > size.z > size.y and hi.z > -lo.z and max(head)-min(head) > max(tail)-min(tail)
    elif row["type"] in ("dish", "tool"):
        assert abs(lo.z) < 1e-6, name
    else:
        assert (hi+lo).length < 1e-5, name


def output(row, field):
    template = order["folders"]["raw" if row["type"] == "icon" else row["type"]][field]
    path = Path(template.replace("<id>", row["id"]).replace("<file>", row.get("file", "")))
    return preview / path.name if preview else root / path


def export(row, obj):
    path = output(row, "model")
    path.parent.mkdir(parents=True, exist_ok=True)
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.export_scene.fbx(filepath=str(path), use_selection=True, object_types={"MESH"}, axis_forward="-Z", axis_up="Y",
                             bake_space_transform=True, apply_scale_options="FBX_SCALE_UNITS", mesh_smooth_type="FACE", add_leaf_bones=False, bake_anim=False)


views = dict(RabbitMeat=((.2, -1, .55), 25), Venison=((.95, -.85, .75), 0), BoarMeat=((.45, .9, .85), 0),
             WolfMeat=((.1, -1, .5), 28), BirdMeat=((-.35, -.9, .8), 18), ChickenMeat=((-.55, -.85, .85), 0),
             SharkMeat=((.3, -.75, 1), 0), Crab=((.25, -.75, 1), 0), Perch=((.15, -1, .3), 15),
             Pike=((.15, -1, .3), 30), Salmon=((.15, -1, .3), 20), FryingPan=((.24, -1, 1), 26),
             VenisonBerrySteak=((.85, -.72, 1), 0), PerchSaltFry=((.1, -1, 1.6), 20))


def render(batch):
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 24
    scene.view_settings.view_transform = "Standard"
    scene.world = bpy.data.worlds.new("Sky")
    scene.world.color = (.42, .42, .42)
    scene.render.film_transparent = True
    scene.render.resolution_x = scene.render.resolution_y = 512
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    bpy.ops.object.camera_add()
    cam = scene.camera = bpy.context.object
    cam.data.type = "ORTHO"
    for delta, power, size in (((-2, -3, 4), 260, 3), ((3, 1, 2.5), 130, 2)):
        bpy.ops.object.light_add(type="AREA", location=delta)
        lamp = bpy.context.object
        lamp.rotation_euler = (-lamp.location).to_track_quat("-Z", "Y").to_euler()
        lamp.data.energy, lamp.data.shape, lamp.data.size = power, "DISK", size

    for row, obj in batch:
        for _, other in batch:
            other.hide_render = other is not obj
        key = row["id"] if row["type"] == "icon" else row.get("raw", row["id"])
        direction, roll = views.get(key, ((.26, -1, 1.29), 0))
        d = Vector(direction).normalized()
        cam.rotation_euler = ((-d).to_track_quat("-Z", "Y").to_matrix() @ Matrix.Rotation(radians(-roll), 3, "Z")).to_euler()
        cam.location = d * 5
        bpy.context.view_layer.update()
        seen = [cam.matrix_world.inverted() @ v.co for v in obj.data.vertices]
        low, high = (Vector((f(p.x for p in seen), f(p.y for p in seen), 0)) for f in (min, max))
        cam.location += cam.matrix_world.to_3x3() @ ((low + high) / 2)
        cam.data.ortho_scale = max(high.x - low.x, high.y - low.y) * 1.08
        path = output(row, "icon")
        path.parent.mkdir(parents=True, exist_ok=True)
        scene.render.filepath = str(path)
        bpy.ops.render.render(write_still=True)


if __name__ == "__main__":
    requests = [row for row in models.values() if row["status"] == "todo"]
    if extras:
        requests += additional_icons()
        views.update(Banana=((.16, -1, .28), -8), Fish=((.19, -1, .26), -20), RoastFish=((.19, -1, .26), -20))
    if requests:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        batch = [(row, make(row)) for row in requests]
        maps = pattern()
        for row, obj in batch:
            mat = texture(row, obj, maps)
            if row["type"] != "icon":
                check(row, obj)
        for row, obj in batch:
            if row["type"] != "icon":
                export(row, obj)
            relief(obj.data.materials[0])
        render(batch)
