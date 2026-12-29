"""선착장 건물에 이어 붙인 기념품점 방(CE_Dock_Shop)과 문을 닫았을 때 문을 막는 덧문(CE_Dock_Shop_Shutter) 생성. 프로젝트 루트에서 Blender -b -P 로 실행.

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

X0, X1, DEEP = -2.5, 1.7, 4.42      # 방의 동쪽·서쪽 바깥면, 깊이
CX = (X0 + X1) / 2
FLOOR, DOOR, HEAD = .35, 1.2, 3.14  # 건물 바닥 높이, 문 반폭, 문 위
WALL_IN = -.18                      # 건물 안쪽 벽면
TOP = FLOOR + .92                   # 판매대 윗면
BACK = DEEP - .09
STEP = .78                          # 물건 사이 간격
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
    return 4.15 - .19 * y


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
    else: line += [((4.15 - z0) / .19, z0)]
    if z1 < roof(y0): line += [((4.15 - z1) / .19, z1), (y0, z1)]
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
n = 14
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
# 모서리·굽도리·허리띠: 건물과 같은 높이.
for x in (X0, X1): box(x - .05, x + .05, DEEP - .05, DEEP + .05, 0, roof(DEEP), "Trim_red")
for x0, x1, y0, y1 in ((X0 - .06, X0 + .02, .12, DEEP), (X1 - .02, X1 + .06, .12, DEEP), (X0 - .06, X1 + .06, DEEP - .02, DEEP + .06)): box(x0, x1, y0, y1, 0, .42, "Timber_post")
for x0, x1, y0, y1 in ((X0 - .02, X0 + .01, .04, DEEP), (X1 - .01, X1 + .02, .04, DEEP), (X0, X1, DEEP - .01, DEEP + .02)): box(x0, x1, y0, y1, 1.13, 1.27, "Trim_red")

# 동쪽 창과 바깥 차양, 간판.
box(X0 + .02, X0 + .035, wy0, wy1, wz0, wz1, "Glass")
for y0, y1, z0, z1 in ((wy0 - .06, wy1 + .06, wz0 - .06, wz0 + .05), (wy0 - .06, wy1 + .06, wz1 - .05, wz1 + .06), (wy0 - .06, wy0 + .05, wz0, wz1), (wy1 - .05, wy1 + .06, wz0, wz1),
                       ((wy0 + wy1) / 2 - .03, (wy0 + wy1) / 2 + .03, wz0, wz1)): box(X0 - .03, X0 + .11, y0, y1, z0, z1, "Trim_red")
awning(lambda a, d, z: (X0 - d, a, 2.58 + z), wy0 - .2, wy1 + .2, 10)
box(X0 - .06, X0, 1.15, 3.05, 2.97, 3.45, "Trim_red")
box(X0 - .08, X0 - .05, 1.19, 3.01, 3.01, 3.41, "Cream")

# 지붕: 골이 진 철판. 건물 벽에 닿는 곳은 빨간 띠로 덮는다.
over = .16
y0, y1 = .02, DEEP + .25
slab([(X0 - over, y0, roof(y0)), (X1 + over, y0, roof(y0)), (X1 + over, y1, roof(y1)), (X0 - over, y1, roof(y1))], .06, "Roof_metal")
for i in range(14):
    x = X0 - over + .08 + (X1 - X0 + 2 * over - .16) * i / 13
    slab([(x - .02, y0, roof(y0) + .06), (x + .02, y0, roof(y0) + .06), (x + .02, y1, roof(y1) + .06), (x - .02, y1, roof(y1) + .06)], .035, "Roof_metal")
box(X0 - over, X1 + over, 0, .07, roof(0) - .04, roof(0) + .16, "Trim_red")
box(X0 - over, X1 + over, y1 - .02, y1 + .03, roof(y1) - .08, roof(y1) + .08, "Trim_red")
for y in (1.45, 2.95): box(X0 + .05, X1 - .05, y - .05, y + .05, roof(y) - .16, roof(y) - .01, "Timber_post")

# 건물 안쪽: 문 위 차양과 간판 판. 글자는 씬이 쓴다.
awning(lambda a, d, z: (a, WALL_IN - d, 3.36 + z), -DOOR - .15, DOOR + .15, 10)
box(-1.15, 1.15, WALL_IN - .06, WALL_IN, 3.86, 4.5, "Trim_red")
box(-1.1, 1.1, WALL_IN - .08, WALL_IN - .05, 3.91, 4.45, "Cream")


# 판매대: 안쪽에 길게, 양옆에 짧게.
def counter(x0, x1, y0, y1, top, lip):
    box(x0, x1, y0, y1, FLOOR, top - .05, "Shutter_green")
    box(x0 - lip, x1 + lip, y0 - .04, y1, top - .05, top, "Timber_post")
    box(x0 - lip / 3, x1 + lip / 3, y0 - .012, y1, FLOOR, FLOOR + .1, "Dark")


IN0, IN1 = X0 + .09, X1 - .09
counter(IN0, IN1, BACK - .75, BACK, TOP, 0)
for i in range(6):
    x = IN0 + .04 + (IN1 - IN0 - .08) * i / 5
    box(x - .035, x + .035, BACK - .77, BACK - .74, FLOOR + .1, TOP - .05, "Cream")
SIDE = TOP - .2
# 안쪽 끝의 가격표를 가리지 않고 그 앞에 설 수 있게 짧게 끝낸다.
counter(IN0, IN0 + .42, .75, 2.55, SIDE, .02)
counter(IN1 - .42, IN1, .75, 2.55, SIDE, .02)
# 파는 물건 받침 다섯 개와 모자 걸이(가장 동쪽 = Blender -x).
for i in range(5):
    x = CX + (i - 2) * STEP
    box(x - .29, x + .29, BACK - .62, BACK - .16, TOP, TOP + .05, "Rug_sand")
hx = CX - 2 * STEP
post(hx, BACK - .39, TOP + .05, TOP + .08, .11, "Timber_post", 14)
post(hx, BACK - .39, TOP + .08, TOP + .30, .022, "Timber_post", 8)

# 벽 선반과 구경만 하는 기념품: 유리병, 엽서, 조개 상자.
L0, L1 = IN0 + .15, IN1 - .15
for z in (2.0, 2.46):
    box(L0, L1, BACK - .26, BACK, z, z + .035, "Timber_post")
    for x in (L0 + .3, CX, L1 - .3): box(x - .02, x + .02, BACK - .2, BACK, z - .14, z, "Dark")
colors = ["Yellow", "Red", "Blue", "Leaf_2", "Buoy_orange", "White", "Town_pink", "Town_green"]
x = L0 + .06
while x < L1 - .2:
    z, kind, m = 2.495, rnd.randrange(3), rnd.choice(colors)
    if kind == 0:
        post(x + .06, BACK - .13, z, z + .16, .05, m, 10)
        post(x + .06, BACK - .13, z + .16, z + .20, .025, "Cork", 8)
    elif kind == 1: box(x, x + .15, BACK - .19, BACK - .06, z, z + .10 + rnd.random() * .08, m)
    else: post(x + .07, BACK - .13, z, z + .13, .065, m, 10, .045)
    x += .21 + rnd.random() * .1
x = L0 + .06
while x < L1 - .2:  # 엽서: 뒤로 기댄 작은 그림
    m, z = rnd.choice(colors), 2.035
    solid([(x + dx, BACK - .15 + dz * .35 + dy, z + dz) for dy in (0, .012) for dx, dz in ((0, 0), (.17, 0), (.17, .24), (0, .24))],
          [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)], "White")
    solid([(x + dx, BACK - .154 + dz * .35, z + dz) for dx, dz in ((.015, .07), (.155, .07), (.155, .225), (.015, .225))], [(0, 1, 2, 3)], m)
    x += .235
for s in (0, 1):  # 옆 판매대의 상자와 병
    cx = IN1 - .22 if s else IN0 + .22
    for i in range(4):
        y, m = 1.0 + i * .44, colors[(i * 3 + s) % len(colors)]
        if (i + s) % 2:
            box(cx - .14, cx + .14, y - .15, y + .15, SIDE, SIDE + .12, "Timber_post")
            for dx, dy in ((-.07, -.06), (.06, -.07), (0, .06), (.08, .07), (-.08, .05)): post(cx + dx, y + dy, SIDE + .12, SIDE + .18, .045, m, 8, .02)
        else:
            post(cx - .07, y, SIDE, SIDE + .18, .05, m, 10)
            post(cx + .08, y + .05, SIDE, SIDE + .14, .055, "White", 10, .04)
# 서쪽 벽에 건 구명 튜브.
cx, cz, cy = IN1 - .04, 2.25, 2.1
for k in range(12):
    a, b = k * math.pi / 6, (k + 1) * math.pi / 6
    ring = [(cx + dx, cy + math.cos(t) * r, cz + math.sin(t) * r) for t in (a, b) for dx, r in ((-.035, .20), (.035, .20), (.035, .31), (-.035, .31))]
    solid(ring, [(0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)], "Red" if k % 3 == 0 else "White")
# 들보에 단 등.
for x in (CX - .95, CX + .95):
    post(x, 1.45, 2.92, roof(1.45) - .15, .012, "Dark", 6)
    post(x, 1.45, 2.80, 2.94, .17, "Red", 14, .05)
    post(x, 1.45, 2.75, 2.81, .07, "Lamp_glow", 10)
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
