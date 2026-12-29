"""선착장 건물에 이어 붙인 기념품점 방(CE_Dock_Shop)과 문을 닫았을 때 문을 막는 덧문(CE_Dock_Shop_Shutter) 생성. 프로젝트 루트에서 Blender -b -P 로 실행.

방은 문보다 서쪽으로 넓어서 건물 남쪽 창문의 반(가운데 살까지)이 가게 안에 들어온다. 그 창으로 로비가 보인다.
작업대 옆 남쪽 벽에 원래 뚫려 있는 문(폭 2.4m, 바닥 0.35m, 높이 3.14m) 뒤로 방을 잇는다. 벽 널·테두리·지붕은 건물과 같은 재질과 간격이다.
재질은 이름만 붙인다. 씬을 만들 때(DockSceneBuilder) 같은 이름의 Dock_*.mat으로 바꿔 끼워 건물과 색이 같아진다.
원점은 문 가운데의 바깥벽 면, 땅 높이. Blender +y가 방 안쪽(유니티 -z), -y가 건물 안, +x가 서쪽이다. 물건은 안쪽 판매대 위에 씬이 놓는다(DockShop).
출력 폴더를 바꾸려면 -- <폴더> [미리보기 1] 을 붙인다. 미리보기는 건물 모델을 함께 놓고 찍는다.
"""
import bpy, bmesh, math, random, re, sys
from pathlib import Path
from mathutils import Vector

args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
root = Path(__file__).resolve().parents[2] / "Assets/_Project/Features/Dock/Art"
out = Path(args[0]) if args else root / "Models"

X0, X1, DEEP = -2.5, 4.9, 6.1      # 방의 동쪽·서쪽 바깥면, 깊이
CX = (X0 + X1) / 2
FLOOR, DOOR, HEAD = .35, 1.2, 3.14  # 건물 바닥 높이, 문 반폭, 문 위
WALL_IN = -.18                      # 건물 안쪽 벽면
TOP = FLOOR + .92                   # 판매대 윗면
BACK = DEEP - .09
STEP = .66                          # 물건 사이 간격
SHELF = .6                          # 판매대 깊이
SLOPE = .12                         # 지붕 기울기
WIN = (1.0, 3.2, 1.55, 2.5)         # 동쪽 창: y 두 끝, z 두 끝
rnd = random.Random(7)
bpy.ops.wm.read_factory_settings(use_empty=True)
mats = {}


def mat(name):
    if name in mats: return mats[name]
    m = mats[name] = bpy.data.materials.new("Dock_" + name)
    text = (root / f"Materials/Dock_{name}.mat").read_text(encoding="utf-8")
    c = [float(v) for v in re.search(r"_BaseColor: \{r: ([\d.e-]+), g: ([\d.e-]+), b: ([\d.e-]+)", text).groups()]
    c = [v / 12.92 if v <= .04045 else ((v + .055) / 1.055) ** 2.4 for v in c]
    m.use_nodes = True
    m.diffuse_color = (*c, 1)
    next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED").inputs["Base Color"].default_value = (*c, 1)
    return m


parts = []


def solid(points, faces, m):
    data = bpy.data.meshes.new("part")
    data.from_pydata([tuple(p) for p in points], [], faces)
    data.materials.append(mat(m))
    bm = bmesh.new()
    bm.from_mesh(data)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(data)
    bm.free()
    o = bpy.data.objects.new("part", data)
    bpy.context.collection.objects.link(o)
    parts.append(o)
    return o


def box(x0, x1, y0, y1, z0, z1, m):
    return solid([(x, y, z) for z in (z0, z1) for x, y in ((x0, y0), (x1, y0), (x1, y1), (x0, y1))],
                 [(3, 2, 1, 0), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)], m)


def post(x, y, z0, z1, r, m, sides=10, r2=None):
    r2 = r if r2 is None else r2
    ring = [(math.cos(2 * math.pi * i / sides), math.sin(2 * math.pi * i / sides)) for i in range(sides)]
    return solid([(x + c * r, y + s * r, z0) for c, s in ring] + [(x + c * r2, y + s * r2, z1) for c, s in ring],
                 [tuple(range(sides)), tuple(range(sides, 2 * sides))] + [(i, (i + 1) % sides, sides + (i + 1) % sides, sides + i) for i in range(sides)], m)


def finish(name):
    bpy.ops.object.select_all(action="DESELECT")
    for o in parts: o.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    bpy.ops.object.join()
    obj = bpy.context.object
    obj.name = obj.data.name = name
    parts.clear()
    bpy.ops.export_scene.fbx(filepath=str(out / (name + ".fbx")), use_selection=True, object_types={"MESH"}, axis_forward="-Z", axis_up="Y",
                             bake_space_transform=True, apply_scale_options="FBX_SCALE_UNITS", mesh_smooth_type="FACE", add_leaf_bones=False, bake_anim=False)
    print("EXPORT", name, sum(len(p.vertices) - 2 for p in obj.data.polygons), "tris", [round(v, 2) for v in obj.dimensions])
    return obj




def roof(y):  # 건물 벽에 기대어 뒤로 낮아지는 한쪽 지붕
    return 4.15 - SLOPE * y


def slab(points, dz, m):
    """네 점(위에서 볼 때 한 바퀴)을 dz만큼 두껍게."""
    return solid([(x, y, z + d) for d in (0, dz) for x, y, z in points],
                 [(3, 2, 1, 0), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)], m)


def side(x0, x1, y0, y1, z0, z1, m):
    """옆벽 한 조각. 지붕선을 넘으면 비스듬히 자른다."""
    if z0 >= roof(y0) - .02: return
    if z1 <= roof(y1): return box(x0, x1, y0, y1, z0, z1, m)
    line = [(y0, z0)]
    if z0 < roof(y1): line += [(y1, z0), (y1, roof(y1))]
    else: line += [((4.15 - z0) / SLOPE, z0)]
    if z1 < roof(y0): line += [((4.15 - z1) / SLOPE, z1), (y0, z1)]
    else: line += [(y0, roof(y0))]
    n = len(line)
    solid([(x, y, z) for x in (x0, x1) for y, z in line],
          [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)], m)


def awning(place, a0, a1, stripes, m0="White"):
    """줄무늬 차양과 물결 끝단. place(가로, 벽에서 나온 거리, 높이) → 자리"""
    REACH, HIGH, LOW = .62, .34, 0
    for i in range(stripes):
        m = "Red" if i % 2 else m0
        a, b = a0 + (a1 - a0) * i / stripes, a0 + (a1 - a0) * (i + 1) / stripes
        slab([place(a, REACH, LOW), place(b, REACH, LOW), place(b, 0, HIGH), place(a, 0, HIGH)], .02, m)
        rim = [(a + (b - a) * (1 - math.cos(t * math.pi / 6)) / 2, .01 - .07 - .05 * math.sin(t * math.pi / 6)) for t in range(7)]
        face = [(a, .02), *rim, (b, .02)]
        n = len(face)
        solid([place(h, d, z) for d in (REACH - .01, REACH + .01) for h, z in face],
              [tuple(range(n)), tuple(range(n, 2 * n))] + [(j, (j + 1) % n, n + (j + 1) % n, n + j) for j in range(n)], m)


# 바닥: 건물과 같은 방향의 널. 문턱은 건물 마루(안쪽 벽 -0.08)까지 잇는다.
n = 24
for i in range(n):
    a, b = X0 + .04 + (X1 - X0 - .08) * i / n, X0 + .04 + (X1 - X0 - .08) * (i + 1) / n
    box(a, b - .008, .02, DEEP - .04, FLOOR - .05, FLOOR, "Timber_post" if i % 2 else "Cork")
box(-DOOR, DOOR, -.09, .03, FLOOR - .05, FLOOR, "Timber_post")
box(X0 + .05, X1 - .05, .15, DEEP - .05, .22, FLOOR - .05, "Dark")

# 벽: 건물 널(0.22m)과 높이·색 순서를 맞춘다.
wy0, wy1, wz0, wz1 = WIN
for k in range(18):
    z0, z1 = FLOOR + .22 * k, FLOOR + .22 * (k + 1)
    m = "Wall_white" if k % 2 else "Wall_white_2"
    if z0 < roof(DEEP): box(X0, X1, DEEP - .05, DEEP, z0, min(z1, roof(DEEP)), m)
    side(X1 - .05, X1, .02, DEEP, z0, z1, m)
    # 동쪽 벽은 창을 비운다.
    if z1 <= wz0 or z0 >= wz1: side(X0, X0 + .05, .02, DEEP, z0, z1, m)
    else:
        box(X0, X0 + .05, .02, wy0, z0, z1, m)
        box(X0, X0 + .05, wy1, DEEP, z0, z1, m)
        if z0 < wz0: box(X0, X0 + .05, wy0, wy1, z0, wz0, m)
        if z1 > wz1: box(X0, X0 + .05, wy0, wy1, wz1, z1, m)
# 안벽.
box(X0 + .05, X1 - .05, DEEP - .09, DEEP - .05, FLOOR, roof(DEEP) - .02, "Wall_inside")
side(X1 - .09, X1 - .05, .02, DEEP - .05, FLOOR, 5, "Wall_inside")
for y0, y1, z0, z1 in ((.02, wy0, FLOOR, 5), (wy1, DEEP - .05, FLOOR, 5), (wy0, wy1, FLOOR, wz0), (wy0, wy1, wz1, 5)):
    side(X0 + .05, X0 + .09, y0, y1, z0, z1, "Wall_inside")
# 건물 쪽 벽: 바깥 널과 덧창을 안벽으로 가린다. 문과 창, 창 밑 화단은 비운다.
for x0, x1, z0, z1 in ((X0 + .09, -1.35, FLOOR, 5), (1.35, 2.47, FLOOR, 5), (-1.35, 1.35, 3.3, 5), (2.47, X1 - .09, 3.88, 5), (2.47, X1 - .09, FLOOR, .98)):
    box(x0, x1, .085, .11, z0, min(z1, roof(.11) - .02), "Wall_inside")
# 모서리·굽도리·허리띠: 건물과 같은 높이.
for x in (X0, X1): box(x - .05, x + .05, DEEP - .05, DEEP + .05, 0, roof(DEEP), "Trim_red")
for x0, x1, y0, y1 in ((X0 - .06, X0 + .02, .12, DEEP), (X1 - .02, X1 + .06, .12, DEEP), (X0 - .06, X1 + .06, DEEP - .02, DEEP + .06)): box(x0, x1, y0, y1, 0, .42, "Timber_post")
for x0, x1, y0, y1 in ((X0 - .02, X0 + .01, .04, DEEP), (X1 - .01, X1 + .02, .04, DEEP), (X0, X1, DEEP - .01, DEEP + .02)): box(x0, x1, y0, y1, 1.13, 1.27, "Trim_red")

# 동쪽 창과 바깥 차양.
box(X0 + .02, X0 + .035, wy0, wy1, wz0, wz1, "Glass")
for y0, y1, z0, z1 in ((wy0 - .06, wy1 + .06, wz0 - .06, wz0 + .05), (wy0 - .06, wy1 + .06, wz1 - .05, wz1 + .06), (wy0 - .06, wy0 + .05, wz0, wz1), (wy1 - .05, wy1 + .06, wz0, wz1),
                       ((wy0 + wy1) / 2 - .03, (wy0 + wy1) / 2 + .03, wz0, wz1)): box(X0 - .03, X0 + .11, y0, y1, z0, z1, "Trim_red")
awning(lambda a, d, z: (X0 - d, a, 2.58 + z), wy0 - .2, wy1 + .2, 10)

# 지붕: 골이 진 철판. 건물 벽에 닿는 곳은 빨간 띠로 덮는다.
over = .16
y0, y1 = .02, DEEP + .25
slab([(X0 - over, y0, roof(y0)), (X1 + over, y0, roof(y0)), (X1 + over, y1, roof(y1)), (X0 - over, y1, roof(y1))], .06, "Roof_metal")
for i in range(24):
    x = X0 - over + .08 + (X1 - X0 + 2 * over - .16) * i / 23
    slab([(x - .02, y0, roof(y0) + .06), (x + .02, y0, roof(y0) + .06), (x + .02, y1, roof(y1) + .06), (x - .02, y1, roof(y1) + .06)], .035, "Roof_metal")
box(X0 - over, X1 + over, 0, .07, roof(0) - .04, roof(0) + .16, "Trim_red")
box(X0 - over, X1 + over, y1 - .02, y1 + .03, roof(y1) - .08, roof(y1) + .08, "Trim_red")
for y in (1.6, 3.2, 4.8): box(X0 + .05, X1 - .05, y - .05, y + .05, roof(y) - .16, roof(y) - .01, "Timber_post")

# 건물 안쪽: 문 위 차양. 가게 이름 간판은 두지 않는다(12-29 사용자).
awning(lambda a, d, z: (a, WALL_IN - d, 3.36 + z), -DOOR - .15, DOOR + .15, 10)


# 진열: 가운데 진열대 6칸(앞 3, 뒤 3), 안쪽 벽 6칸, 양옆 벽 4칸씩. 칸 자리는 DockSceneBuilder.ShopSlot과 같아야 한다.
IN0, IN1 = X0 + .09, X1 - .09
FRONT = BACK - SHELF                # 안쪽 판매대의 앞면
MID = (IN0 + IN1) / 2
SIDE_Y = [FRONT - .37 - i * STEP for i in range(4)]
BACK_X = [MID - 2.5 + i for i in range(6)]
ISLE_X, ISLE_Y, ISLE_HALF, ISLE_TOP = .75, 3.4, .75, TOP - .27
near = SIDE_Y[-1] - STEP / 2
colors = ["Yellow", "Red", "Blue", "Leaf_2", "Buoy_orange", "White", "Town_pink", "Town_green"]


def span(p, q, z0, z1, m):
    """바닥 두 모서리로 만드는 상자(순서 상관없음)."""
    return box(min(p[0], q[0]), max(p[0], q[0]), min(p[1], q[1]), max(p[1], q[1]), z0, z1, m)


def panels(at, a0, a1, z0, z1, tones=("Town_blue", "Town_blue_2")):
    """세로 널을 댄 앞판. at(가로, 앞으로 나온 거리) → 바닥 자리"""
    k = max(1, round((a1 - a0) / .165))
    for i in range(k):
        span(at(a0 + (a1 - a0) * i / k, -.02), at(a0 + (a1 - a0) * (i + 1) / k - .008, .012), z0, z1, tones[i % 2])


def goods(at, a0, a1, z):
    """선반 위 구경거리: 유리병, 상자, 컵. at(가로, 벽에서 나온 거리)"""
    a = a0 + .08
    while a < a1 - .16:
        m, kind = rnd.choice(colors), rnd.randrange(3)
        x, y = at(a + .06, .13)
        if kind == 0:
            post(x, y, z, z + .16, .05, m, 10)
            post(x, y, z + .16, z + .20, .025, "Cork", 8)
        elif kind == 1: span(at(a, .06), at(a + .15, .19), z, z + .10 + rnd.random() * .08, m)
        else: post(x, y, z, z + .13, .065, m, 10, .045)
        a += .23 + rnd.random() * .12


def cards(at, a0, a1, z):
    """뒤로 기댄 엽서 한 줄."""
    a = a0 + .06
    while a < a1 - .18:
        for w0, w1, h0, h1, d, m in ((0, .17, 0, .24, 0, "White"), (.015, .155, .07, .225, .006, rnd.choice(colors))):
            p = [(*at(a + w, .16 - h * .35 + d + e), z + h) for e in (0, .01) for w, h in ((w0, h0), (w1, h0), (w1, h1), (w0, h1))]
            solid(p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)], m)
        a += .235


def shelf(at, a0, a1, z):
    span(at(a0, 0), at(a1, .27), z, z + .035, "Timber_post")
    for a in (a0 + .12, (a0 + a1) / 2, a1 - .12): span(at(a - .02, 0), at(a + .02, .2), z - .12, z, "Dark")


# 벽마다 "가로, 벽에서 나온 거리 → 바닥 자리".
back = lambda a, d: (a, BACK - d)
east = lambda a, d: (IN0 + d, a)
west = lambda a, d: (IN1 - d, a)

# 안쪽 벽 판매대.
span(back(IN0, 0), back(IN1, SHELF), FLOOR, TOP - .05, "Timber_post")
span(back(IN0, 0), back(IN1, SHELF + .04), TOP - .05, TOP, "Cork")
panels(lambda a, d: back(a, SHELF + d), IN0 + SHELF, IN1 - SHELF, FLOOR + .1, TOP - .05)
span(back(IN0, 0), back(IN1, SHELF + .015), FLOOR, FLOOR + .1, "Dark")
# 양옆 벽 판매대.
for wall in (east, west):
    span(wall(near, 0), wall(FRONT, SHELF), FLOOR, TOP - .05, "Timber_post")
    span(wall(near - .03, 0), wall(FRONT, SHELF + .04), TOP - .05, TOP, "Cork")
    panels(lambda a, d: wall(a, SHELF + d), near, FRONT, FLOOR + .1, TOP - .05)
    span(wall(near, 0), wall(FRONT, SHELF + .015), FLOOR, FLOOR + .1, "Dark")
# 가운데 진열대: 앞뒤로 물건, 가운데 단에는 구경거리.
ix0, ix1 = ISLE_X - 1.2, ISLE_X + 1.2
box(ix0 + .04, ix1 - .04, ISLE_Y - ISLE_HALF, ISLE_Y + ISLE_HALF, FLOOR + .08, ISLE_TOP - .05, "Timber_post")
box(ix0 + .1, ix1 - .1, ISLE_Y - ISLE_HALF + .06, ISLE_Y + ISLE_HALF - .06, FLOOR, FLOOR + .08, "Dark")
box(ix0, ix1, ISLE_Y - ISLE_HALF - .04, ISLE_Y + ISLE_HALF + .04, ISLE_TOP - .05, ISLE_TOP, "Cork")
for s in (-1, 1):
    panels(lambda a, d: (a, ISLE_Y + s * (ISLE_HALF + d)), ix0 + .04, ix1 - .04, FLOOR + .1, ISLE_TOP - .05, ("Town_pink", "Town_pink_2"))
    panels(lambda a, d: (ISLE_X + s * (1.16 + d), a), ISLE_Y - ISLE_HALF, ISLE_Y + ISLE_HALF, FLOOR + .1, ISLE_TOP - .05, ("Town_pink", "Town_pink_2"))
box(ix0 + .15, ix1 - .15, ISLE_Y - .17, ISLE_Y + .17, ISLE_TOP, ISLE_TOP + .22, "Timber_post")
box(ix0 + .12, ix1 - .12, ISLE_Y - .2, ISLE_Y + .2, ISLE_TOP + .22, ISLE_TOP + .25, "Cork")
goods(lambda a, d: (a, ISLE_Y + .13 - d), ix0 + .15, ix1 - .15, ISLE_TOP + .25)

# 물건 받침 20개. 모자 걸이는 5번 칸(안쪽 벽의 왼쪽 두 번째).
trays = [(x, BACK - .3, TOP) for x in BACK_X] + [(x, y, TOP) for x in (IN0 + .3, IN1 - .3) for y in SIDE_Y]
trays += [(ISLE_X + (i - 1) * .78, ISLE_Y + s * .45, ISLE_TOP) for i in range(3) for s in (-1, 1)]
for x, y, z in trays: box(x - .22, x + .22, y - .22, y + .22, z, z + .05, "Rug_sand")
post(BACK_X[1], BACK - .3, TOP + .05, TOP + .08, .11, "Timber_post", 14)
post(BACK_X[1], BACK - .3, TOP + .08, TOP + .30, .022, "Timber_post", 8)

# 안쪽 벽 선반 세 칸: 아래는 엽서, 위는 병과 상자. 칸 사이에 기둥.
for i in range(3):
    a0, a1 = IN0 + .12 + i * (IN1 - IN0 - .24) / 3 + .04, IN0 + .12 + (i + 1) * (IN1 - IN0 - .24) / 3 - .04
    for z in (2.0, 2.46): shelf(back, a0, a1, z)
    cards(back, a0, a1, 2.035)
    goods(back, a0, a1, 2.495)
for i in range(4):
    a = IN0 + .12 + i * (IN1 - IN0 - .24) / 3
    span(back(a - .03, 0), back(a + .03, .29), TOP, 2.8, "Timber_post")
span(back(IN0 + .09, 0), back(IN1 - .09, .29), 2.8, 2.84, "Timber_post")
# 동쪽 벽 창 옆 선반.
shelf(east, 3.5, 5.7, 2.1)
goods(east, 3.5, 5.7, 2.135)


# 벽에 건 반소매 옷: 납작한 모양과 가슴의 무늬.
def shirt(at, a, z, m, mark):
    edge = [(-.17, 0), (.17, 0), (.17, .33), (.27, .27), (.33, .39), (.17, .52), (.07, .52), (0, .47), (-.07, .52), (-.17, .52), (-.33, .39), (-.27, .27), (-.17, .33)]
    n = len(edge)
    solid([(*at(a + u, d), z + v) for d in (.01, .035) for u, v in edge], [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)], m)
    ring = [(a + math.cos(i * math.pi / 5) * .085, z + .26 + math.sin(i * math.pi / 5) * .085) for i in range(10)]
    solid([(*at(u, d), v) for d in (.035, .042) for u, v in ring], [tuple(range(10)), tuple(range(10, 20))] + [(i, (i + 1) % 10, 10 + (i + 1) % 10, 10 + i) for i in range(10)], mark)


for i, (m, mark) in enumerate((("White", "Red"), ("Yellow", "Blue"), ("Town_pink", "White"))): shirt(west, 3.35 + i * .85, 1.85, m, mark)

# 계산대: 문 오른쪽(서쪽). 손님은 문 쪽에서, 직원은 창가 벽 쪽에서 선다. 사람은 세우지 않는다.
cx0, cx1, cy0, cy1, CT = 3.0, 3.6, .75, 2.05, FLOOR + 1.02
box(cx0, cx1, cy0, cy1, FLOOR, CT - .05, "Timber_post")
box(cx0 - .07, cx1 + .04, cy0 - .05, cy1 + .05, CT - .05, CT, "Cork")
panels(lambda a, d: (cx0 - d, a), cy0, cy1, FLOOR + .1, CT - .05, ("Red", "White"))
panels(lambda a, d: (a, cy1 + d), cx0, cx1, FLOOR + .1, CT - .05, ("Red", "White"))
box(cx0 - .015, cx1, cy0, cy1 + .015, FLOOR, FLOOR + .1, "Dark")
# 금전 등록기: 돈 서랍, 비스듬한 자판, 손님 쪽 표시창.
ry = 1.5
box(3.12, 3.54, ry - .22, ry + .22, CT, CT + .13, "Dark")
box(3.535, 3.55, ry - .19, ry + .19, CT + .02, CT + .11, "Aluminium")
solid([(x, y, z) for y in (ry - .2, ry + .2) for x, z in ((3.14, CT + .13), (3.5, CT + .13), (3.5, CT + .19), (3.26, CT + .33), (3.14, CT + .33))],
      [(0, 1, 2, 3, 4), (5, 6, 7, 8, 9)] + [(i, (i + 1) % 5, 5 + (i + 1) % 5, 5 + i) for i in range(5)], "Cream")
for i in range(4):
    for j in range(3):
        x, y = 3.46 - j * .06, ry - .13 + i * .075
        z = CT + .19 + (3.5 - x) * .14 / .24
        box(x - .02, x + .02, y - .026, y + .026, z - .01, z + .018, "Red" if i == 3 else "White")
box(3.17, 3.2, ry - .03, ry + .03, CT + .33, CT + .4, "Dark")
box(3.14, 3.2, ry - .13, ry + .13, CT + .4, CT + .52, "Dark")
box(3.132, 3.142, ry - .11, ry + .11, CT + .42, CT + .5, "Lamp_glow")
# 종, 거스름돈 접시, 작은 사탕 통, 종이봉투.
post(3.13, 1.12, CT, CT + .015, .06, "Dark", 14)
post(3.13, 1.12, CT + .015, CT + .06, .05, "Yellow", 14, .025)
post(3.13, 1.12, CT + .06, CT + .08, .01, "Dark", 8)
box(3.02, 3.2, 1.83, 1.98, CT, CT + .015, "Town_blue")
post(3.14, .9, CT, CT + .17, .06, "Town_pink", 12)
post(3.14, .9, CT + .17, CT + .20, .065, "Red", 12)
for i, m in enumerate(("Cork", "White", "Town_blue")): box(3.36 + i * .05, 3.4 + i * .05, .82, 1.06, CT, CT + .32 - i * .03, m)
# 직원 뒤 벽 선반과 의자.
shelf(west, .7, 2.5, 2.05)
goods(west, .7, 2.5, 2.085)
post(4.25, 1.45, FLOOR, FLOOR + .03, .2, "Dark", 14)
post(4.25, 1.45, FLOOR + .03, FLOOR + .62, .03, "Aluminium", 8)
post(4.25, 1.45, FLOOR + .62, FLOOR + .7, .18, "Red", 14)

# 문 왼쪽 창가: 돌리는 엽서대와 우산·물놀이 튜브가 꽂힌 통.
sx, sy = -1.95, 1.9
post(sx, sy, FLOOR, FLOOR + .04, .24, "Dark", 14)
post(sx, sy, FLOOR + .04, FLOOR + 1.5, .025, "Aluminium", 8)
post(sx, sy, FLOOR + 1.5, FLOOR + 1.56, .05, "Red", 10)
for level in range(4):
    z = FLOOR + .42 + level * .27
    for k in range(6):
        t0 = (k + level * .5) * math.pi / 3
        c, s0 = math.cos(t0), math.sin(t0)
        for w, h0, h1, d, m in ((.075, 0, .22, .17, "White"), (.062, .05, .205, .177, colors[(k * 3 + level) % len(colors)])):
            solid([(sx + c * (d + e) - s0 * u, sy + s0 * (d + e) + c * u, z + v) for e in (0, .008) for u, v in ((-w, h0), (w, h0), (w, h1), (-w, h1))],
                  [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)], m)
post(-2.05, .75, FLOOR, FLOOR + .5, .22, "Timber_post", 14, .25)
for dx, dy, m in ((-.09, -.06, "Red"), (.08, -.05, "Blue"), (0, .09, "Yellow")):
    post(-2.05 + dx, .75 + dy, FLOOR + .3, FLOOR + 1.0, .055, m, 10, .03)
    post(-2.05 + dx, .75 + dy, FLOOR + 1.0, FLOOR + 1.16, .013, "Timber_post", 6)
# 들어오는 자리의 깔개.
box(-1.0, 2.2, .55, 2.15, FLOOR, FLOOR + .012, "Rug_sand")
box(-.9, 2.1, .65, 2.05, FLOOR + .012, FLOOR + .02, "Rug")
# 안쪽 벽 구명 튜브.
def buoy(at, a, z):
    for k in range(12):
        ring = [(*at(a + math.cos(q) * r2, d), z + math.sin(q) * r2) for q in (k * math.pi / 6, (k + 1) * math.pi / 6) for d, r2 in ((.01, .18), (.08, .18), (.08, .28), (.01, .28))]
        solid(ring, [(0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)], "Red" if k % 3 == 0 else "White")
buoy(east, 4.6, 2.75)
# 천장 들보에 늘어뜨린 삼각 깃발.
for y in (2.2, 4.4):
    top = roof(y) - .06
    flags = 22
    for i in range(flags):
        a, b = IN0 + (IN1 - IN0) * i / flags, IN0 + (IN1 - IN0) * (i + 1) / flags
        drop = lambda v: .3 * (1 - ((v - IN0) / (IN1 - IN0) * 4 % 2 - 1) ** 2)
        za, zb = top - drop(a), top - drop(b - 1e-6)
        solid([(a, y - .006, za - .012), (b, y - .006, zb - .012), (b, y - .006, zb), (a, y - .006, za), (a, y + .006, za - .012), (b, y + .006, zb - .012), (b, y + .006, zb), (a, y + .006, za)],
              [(3, 2, 1, 0), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)], "Dark")
        solid([(a + .03, y - .004, za - .01), (b - .03, y - .004, zb - .01), ((a + b) / 2, y - .004, (za + zb) / 2 - .24), (a + .03, y + .004, za - .01), (b - .03, y + .004, zb - .01), ((a + b) / 2, y + .004, (za + zb) / 2 - .24)],
              [(0, 1, 2), (3, 4, 5), (0, 1, 4, 3), (1, 2, 5, 4), (2, 0, 3, 5)], ("Red", "White", "Blue", "Yellow")[i % 4])
# 들보에 단 등.
for x, y in ((-1.2, 1.6), (3.3, 1.6), (.1, 3.2), (1.4, 3.2), (-1.2, 4.8), (1.2, 4.8), (3.4, 4.8)):
    post(x, y, 2.92, roof(y) - .15, .012, "Dark", 6)
    post(x, y, 2.80, 2.94, .17, "Red", 14, .05)
    post(x, y, 2.75, 2.81, .07, "Lamp_glow", 10)
finish("CE_Dock_Shop")

# 덧문: 문을 막는 가로 살과 틀. 안내 글자판은 건물 안쪽을 본다.
low, W = FLOOR, DOOR - .02
for i in range(18):
    z = low + .02 + i * (HEAD - low - .02) / 18
    box(-W, W, -.13, -.09, z, z + .14, "Shutter_green")
box(-W, W, -.09, -.06, low, HEAD, "Dark")
for x in (-W + .05, W - .05): box(x - .05, x + .05, -.15, -.06, low, HEAD, "Shutter_green")
box(-.95, .95, -.17, -.12, 1.65, 2.2, "Cream")
shutter = finish("CE_Dock_Shop_Shutter")

if len(args) > 1:
    # 건물은 원점이 가운데라, 문 자리(-2.7, 7.58)를 원점으로 옮겨 놓는다.
    bpy.ops.import_scene.fbx(filepath=str(root / "Models/CE_Dock_Building.fbx"))
    for o in bpy.context.selected_objects:
        if o.parent is None: o.location += Vector((2.7, -7.58, 0))
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_WORKBENCH"
    scene.display.shading.color_type = "MATERIAL"
    scene.display.shading.show_cavity = True
    scene.render.resolution_x, scene.render.resolution_y = 1000, 640
    bpy.ops.object.camera_add()
    cam = scene.camera = bpy.context.object
    cam.data.lens, cam.data.clip_start = 22, .05
    for name, at, to, shut in (("room_door", (1.6, -6.2, 2.0), (-.2, 0, 2.0), False), ("room_shut", (1.6, -6.2, 2.0), (-.2, 0, 2.0), True), ("room_in", (-.1, -.3, 2.2), (-.4, 4.3, 1.5), False),
                               ("room_out", (-9.5, 9, 4.2), (0, 0, 2.2), False), ("room_yard", (8, 10, 4.2), (1, 0, 2.2), False)):
        shutter.hide_render = not shut
        cam.location = at
        cam.rotation_euler = (Vector(to) - Vector(at)).to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = str(out / (name + ".png"))
        bpy.ops.render.render(write_still=True)
