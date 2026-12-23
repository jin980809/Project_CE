"""풀 침대(grass_bed), 들고 다니는 묶음(bed_kit) 모델과 가방 아이콘(BedKit) 생성. 프로젝트 루트에서 Blender -b -P 로 실행.

통나무 틀을 끈으로 엮고 풀을 두툼하게 깐 1m × 2m 침대. 축: x = 폭, y = 길이(머리 쪽이 +y), z = 높이.
게임(Unity)에서는 머리 쪽이 로컬 -z가 되어, 벽에 붙이면 머리맡이 벽에 닿는다.
풀 윗면 높이(TOP)는 Bed.cs의 LieHeight와 같아야 몸이 뜨거나 묻히지 않는다.
출력 폴더를 바꾸려면 -- <폴더> 를 붙인다(모델과 아이콘을 모두 그 폴더에 쓴다).
"""
import bpy, random, sys
from math import cos, sin, pi, exp
from pathlib import Path
from mathutils import Vector

args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
root = Path(__file__).resolve().parents[2] / "Assets/_Project"
models = Path(args[0]) if args else root / "Core/Resources/WorldProps"
icons = Path(args[0]) if args else root / "Features/Inventory/Art/Resources/InventoryIcons"

TOP = .42
COLORS = [("Bark 0", (.22, .093, .038)), ("Bark 1", (.30, .136, .056)), ("Bark 2", (.17, .062, .023)), ("Exposed cedar", (.49, .27, .125)),
          ("Cedar growth rings", (.30, .142, .064)), ("Plant fiber 0", (.382, .247, .103)), ("Plant fiber 1", (.49, .346, .153)),
          ("Grass 0", (.235, .33, .075)), ("Grass 1", (.32, .40, .10)), ("Grass 2", (.43, .44, .14)), ("Dry grass", (.56, .47, .19)),
          ("Broad leaf 0", (.075, .23, .055)), ("Broad leaf 1", (.11, .30, .075)), ("Leaf rib", (.36, .43, .15))]
CEDAR, RING, FIBER, GRASS, LEAF, RIB = 3, 4, 5, 7, 11, 13
rnd = random.Random(23)
pts, faces, ids = [], [], []


def add(points, polys):
    start = len(pts)
    pts.extend(tuple(p) for p in points)
    for poly, mat in polys:
        faces.append(tuple(start + i for i in poly))
        ids.append(mat)


def frame(line):
    line = line.normalized()
    u = line.cross(Vector((0, 0, 1)) if abs(line.z) < .9 else Vector((1, 0, 0))).normalized()
    return line, u, line.cross(u)


def pole(a, b, r, sides=8):
    """a에서 b까지 둥근 통나무. 끝은 모서리를 깎고 나이테 하나."""
    a, b = Vector(a), Vector(b)
    line, u, v = frame(b - a)
    base, edge = rnd.randrange(3), r * .25
    middle = a.lerp(b, rnd.uniform(.35, .65)) + (u + v) * rnd.uniform(-.06, .06) * r
    rows = [(a, r * .42, 0), (a, r * .52, 0), (a, r - edge, 0), (a + line * edge, r, 0), (middle, r * 1.03, .08), (b - line * edge, r, 0), (b, r - edge, 0), (b, r * .52, 0), (b, r * .42, 0)]
    points = []
    for at, radius, dent in rows:
        for i in range(sides):
            t, k = (i + .5) * 2 * pi / sides, radius * (1 - rnd.random() * dent)
            points.append(at + (u * cos(t) + v * sin(t)) * k)
    polys = []
    for row in range(8):
        for i in range(sides):
            j = (i + 1) % sides
            mat = RING if row in (0, 7) else CEDAR if row in (1, 2, 5, 6) else (rnd.randrange(3) if rnd.random() < .25 else base)
            polys.append(((row * sides + i, row * sides + j, (row + 1) * sides + j, (row + 1) * sides + i), mat))
    polys.append((tuple(reversed(range(sides))), CEDAR))
    polys.append((tuple(range(8 * sides, 9 * sides)), CEDAR))
    add(points, polys)


def rope(center, axis, r, turns=3, size=.011, sides=8):
    """axis 방향 통나무를 감은 끈 여러 줄."""
    center = Vector(center)
    line, u, v = frame(Vector(axis))
    for n in range(turns):
        at = center + line * (n - (turns - 1) / 2) * size * 1.9
        points, polys = [], []
        for i in range(sides):
            t = (i + .5) * 2 * pi / sides
            out = u * cos(t) + v * sin(t)
            for dx, dr in ((-size, 0), (0, size), (size, 0)):
                points.append(at + line * dx + out * (r + dr))
        for i in range(sides):
            j = (i + 1) % sides
            for k in range(2):
                polys.append(((i * 3 + k, j * 3 + k, j * 3 + k + 1, i * 3 + k + 1), FIBER + (i + n) % 2))
        add(points, polys)


def cushion(center, half, power, rows, sides, mats, rough):
    """둥글게 부푼 풀 더미. 면마다 풀 색이 조금씩 다르다."""
    cx, cy, cz = center
    points, polys = [], []
    sup = lambda c, e: abs(c) ** e * (1 if c > 0 else -1)
    for row in range(rows + 1):
        a = -pi / 2 + pi * row / rows
        for i in range(sides):
            t = (i + .5) * 2 * pi / sides
            k = 1 + rnd.uniform(-rough, rough) * (0 < row < rows)
            points.append((cx + half[0] * sup(cos(a), .55) * sup(cos(t), power) * k, cy + half[1] * sup(cos(a), .55) * sup(sin(t), power) * k,
                           cz + half[2] * sup(sin(a), .7) + (rnd.uniform(-1, 0) * rough * .25 if row > rows / 2 else 0)))
    for row in range(rows):
        for i in range(sides):
            j = (i + 1) % sides
            polys.append(((row * sides + i, row * sides + j, (row + 1) * sides + j, (row + 1) * sides + i), rnd.choice(mats)))
    polys.append((tuple(reversed(range(sides))), mats[0]))
    polys.append((tuple(range(rows * sides, (rows + 1) * sides)), mats[-1]))
    add(points, polys)


def blade(at, way, length, width, droop, mat, rise=0.0):
    """끝이 뾰족하고 아래로 처지는 풀잎. 한 면짜리라 뒤에서도 보이게 얇은 세모 기둥으로 만든다."""
    at, way = Vector(at), Vector(way).normalized()
    side = way.cross(Vector((0, 0, 1))).normalized() * width / 2
    points = []
    for t, w in ((0, .7), (.5, 1)):
        p = at + way * length * t + Vector((0, 0, rise * t - droop * t * t))
        points += [p - side * w, p + side * w, p + Vector((0, 0, width * .35))]
    points.append(at + way * length + Vector((0, 0, rise - droop)))
    polys = [((0, 1, 4, 3), mat), ((1, 2, 5, 4), mat), ((2, 0, 3, 5), mat), ((3, 4, 6), mat), ((4, 5, 6), mat), ((5, 3, 6), mat)]
    add(points, polys)


def surface(x, y):
    """풀 더미 윗면 높이. 가장자리로 갈수록 둥글게 내려간다."""
    ex, ey = min(1, abs(x) / .47), min(1, abs(y) / .97)
    return TOP - .10 * ex ** 5 - .09 * ey ** 9


def heap(nx=13, ny=27):
    """풀 더미 윗면. 작은 뭉치가 울퉁불퉁 솟아 푹신해 보인다."""
    tufts = [(rnd.uniform(-.42, .42), rnd.uniform(-.92, .92), rnd.uniform(.05, .11), rnd.uniform(.010, .028)) for _ in range(70)]
    points, polys = [], []
    for j in range(ny):
        for i in range(nx):
            x, y = -.465 + .93 * i / (nx - 1), -.955 + 1.91 * j / (ny - 1)
            edge = i in (0, nx - 1) or j in (0, ny - 1)
            if not edge:
                x += rnd.uniform(-.02, .02)
                y += rnd.uniform(-.02, .02)
            z = surface(x, y) - .02 + max([h * exp(-((x - a) ** 2 + (y - b) ** 2) / (w * w)) for a, b, w, h in tufts])
            points.append((x, y, .30 if edge else z))
    for j in range(ny - 1):
        for i in range(nx - 1):
            a, b, c, d = j * nx + i, j * nx + i + 1, (j + 1) * nx + i + 1, (j + 1) * nx + i
            for tri in (((a, b, c), (a, c, d)) if rnd.random() < .5 else ((a, b, d), (b, c, d))):
                polys.append((tri, GRASS + rnd.choice((0, 1, 1, 1, 2, 2, 3))))
    add(points, polys)


def broad_leaf(base, tip, width, lift, steps=6):
    """덮어 놓은 넓은 잎. 풀 더미 윗면을 따라 눕고 옆은 아래로 늘어진다."""
    base, tip = Vector((*base, 0)), Vector((*tip, 0))
    way = tip - base
    side = Vector((-way.y, way.x, 0)).normalized()
    shade = LEAF + rnd.randrange(2)
    points, polys = [], []
    for i in range(steps + 1):
        t = i / steps
        half = width / 2 * max(.05, (sin(pi * min(1, t * .92 + .08)) ** .6))
        mid = base + way * t
        for off in (-1, -.5, -.06, .06, .5, 1):
            p = mid + side * half * off
            over = max(0, abs(p.x) - .47)
            z = surface(p.x, p.y) + lift + .012 * (1 - abs(off)) - over * 1.5
            points.append((p.x * (1 if over == 0 else (.47 + over * .45) / abs(p.x)), p.y, z))
    n = len(points)
    points += [(x, y, z - .008) for x, y, z in points]
    for i in range(steps):
        for k in range(5):
            a, b = i * 6 + k, (i + 1) * 6 + k
            # 잎맥을 사이에 두고 한쪽만 밝게(접힌 잎처럼).
            mat = RIB if k == 2 else LEAF + (shade - LEAF + (k > 2)) % 2
            polys.append(((a, a + 1, b + 1, b), mat))
            polys.append(((n + b, n + b + 1, n + a + 1, n + a), shade))
    add(points, polys)


# 틀: 기둥 넷(머리 쪽이 높다), 옆 통나무, 앞뒤 통나무, 머리맡 가로대.
X, Y, RAIL = .475, .955, .19
for sx in (-1, 1):
    pole((sx * X, -Y, 0), (sx * X, -Y, .50), .058)
    pole((sx * X, Y, 0), (sx * X, Y, .88), .062)
    pole((sx * X, -Y - .035, RAIL), (sx * X, Y + .035, RAIL), .056)
for y, z, r in ((-Y, RAIL + .03, .052), (Y, RAIL + .03, .052), (-Y, .41, .040), (Y, .60, .040), (Y, .78, .044)):
    pole((-X - .075, y, z), (X + .075, y, z), r)
# 머리맡은 가로대 사이에 가는 가지를 엮는다.
for i in range(7):
    x = -.36 + i * .12
    pole((x + rnd.uniform(-.015, .015), Y + (.028 if i % 2 else -.028), .52), (x + rnd.uniform(-.02, .02), Y + (-.028 if i % 2 else .028), .86 + rnd.uniform(-.03, .05)), .017, 5)
# 만나는 곳마다 끈으로 묶는다.
for sx in (-1, 1):
    for y, zs, r in ((-Y, (RAIL + .035, .41), .062), (Y, (RAIL + .035, .60, .78), .066)):
        for z in zs: rope((sx * X, y, z), (0, 0, 1), r, 4)
        for z, br in ((zs[-1], .044),): rope((sx * (X - .085), y, z), (1, 0, 0), br, 3)
    rope((sx * X, 0, RAIL), (0, 1, 0), .056, 4)

# 풀: 아래쪽 마른풀, 위쪽 푹신한 풀 더미, 옆으로 삐져나온 풀잎.
cushion((0, 0, .235), (.44, .93, .085), .35, 4, 24, [GRASS + 2, GRASS + 3], .02)
cushion((0, 0, .285), (.47, .965, .09), .38, 5, 32, [GRASS, GRASS + 1, GRASS + 1, GRASS + 2], .022)
heap()
for sx in (-1, 1):
    for i in range(34):
        y = -.90 + i * 1.80 / 33 + rnd.uniform(-.02, .02)
        blade((sx * .43, y, rnd.uniform(.27, .39)), (sx, rnd.uniform(-.7, .7), 0), rnd.uniform(.13, .23), rnd.uniform(.022, .036), rnd.uniform(.07, .19), GRASS + rnd.randrange(4), .02)
for i in range(14):
    x = -.38 + i * .76 / 13
    blade((x, -.90, rnd.uniform(.28, .37)), (rnd.uniform(-.5, .5), -1, 0), rnd.uniform(.12, .19), rnd.uniform(.022, .034), rnd.uniform(.05, .13), GRASS + rnd.randrange(4), .02)
for i in range(80):
    x, y = rnd.uniform(-.36, .36), rnd.uniform(-.1, .62)
    t = rnd.uniform(0, 2 * pi)
    blade((x, y, surface(x, y) - .012), (cos(t), sin(t), 0), rnd.uniform(.11, .19), rnd.uniform(.018, .030), .018, GRASS + rnd.randrange(4), .012)

# 베개: 풀을 말아 끈으로 묶은 것.
cushion((0, .74, .455), (.33, .135, .062), .6, 6, 16, [GRASS + 1, GRASS + 2, GRASS + 3], .03)
for x in (-.17, .17):
    points, polys = [], []
    for i in range(12):
        t = (i + .5) * 2 * pi / 12
        for dx, k in ((-.012, 1.0), (0, 1.09), (.012, 1.0)):
            points.append((x + dx, .74 + .139 * cos(t) * k, .455 + .062 * sin(t) * k))
    for i in range(12):
        j = (i + 1) % 12
        for k in range(2): polys.append(((i * 3 + k, j * 3 + k, j * 3 + k + 1, i * 3 + k + 1), FIBER + i % 2))
    add(points, polys)
for sx in (-1, 1):
    for i in range(7):
        a = i * 2 * pi / 7
        blade((sx * .29, .74 + .06 * cos(a), .455 + .025 * sin(a)), (sx, cos(a) * .7, 0), rnd.uniform(.07, .11), .022, .02, GRASS + 1 + rnd.randrange(3), .02 * sin(a))

# 발치 쪽에 덮은 넓은 잎 이불.
for i, y in enumerate((-.80, -.58, -.36, -.16)):
    flip = 1 if i % 2 else -1
    broad_leaf((-.60 * flip, y + rnd.uniform(-.03, .03)), (.60 * flip, y + rnd.uniform(-.05, .05)), .34, .014 + i * .007)

bpy.ops.wm.read_factory_settings(use_empty=True)
materials = []
for name, rgb in COLORS:
    m = bpy.data.materials.new(name)
    m.diffuse_color = (*rgb, 1)
    m.use_nodes = True
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (*rgb, 1)
    bsdf.inputs["Roughness"].default_value = .85
    materials.append(m)


def export(name):
    """지금까지 add로 쌓은 모양을 메시로 만들어 내보내고, 다음 모델을 위해 비운다."""
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(pts, [], faces)
    used = sorted(set(ids))
    for i in used: mesh.materials.append(materials[i])
    for face, i in zip(mesh.polygons, ids): face.material_index = used.index(i)
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    bpy.ops.object.select_all(action="DESELECT")
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.mesh.normals_make_consistent(inside=False)
    bpy.ops.object.mode_set(mode="OBJECT")
    mesh.calc_loop_triangles()
    low = [min(v.co[i] for v in mesh.vertices) for i in range(3)]
    high = [max(v.co[i] for v in mesh.vertices) for i in range(3)]
    print("MODEL", name, "tris", len(mesh.loop_triangles), "min", [round(v, 3) for v in low], "max", [round(v, 3) for v in high], flush=True)
    bpy.ops.export_scene.fbx(filepath=str(models / (name + ".fbx")), use_selection=True, object_types={"MESH"}, axis_forward="-Z", axis_up="Y",
                             apply_scale_options="FBX_SCALE_UNITS", add_leaf_bones=False, bake_anim=False)
    pts.clear(), faces.clear(), ids.clear()
    return obj, mesh, low, high


obj, mesh, low, high = export("grass_bed")

# 들고 다니는 묶음: 돌돌 만 풀 요에 막대 둘을 끼우고 끈으로 묶은 것. 손이 가운데를 쥔다.
for side in (-1, 1): pole((-.27, side * .055, .085), (.27, side * .055, .085), .020, 6)
points, polys = [], []
TURNS, STEPS = 2.6, 30
for x in (-.21, .21):
    for i in range(STEPS + 1):
        t = i / STEPS
        a, r = t * TURNS * 2 * pi, .025 + .075 * t
        for k in (r, r + .022): points.append((x + rnd.uniform(-.008, .008), cos(a) * k, sin(a) * k))
row = (STEPS + 1) * 2
for i in range(STEPS):
    a = i * 2
    tone = GRASS + rnd.choice((0, 1, 1, 2, 3))
    polys += [((a + 1, a + 3, row + a + 3, row + a + 1), tone), ((a, a + 2, row + a + 2, row + a), GRASS + 2),
              ((a, a + 1, a + 3, a + 2), GRASS + 3), ((row + a, row + a + 1, row + a + 3, row + a + 2), GRASS + 3)]
polys.append(((row - 2, row - 1, 2 * row - 1, 2 * row - 2), GRASS + 2))
polys.append(((0, 1, row + 1, row), GRASS + 2))
add(points, polys)
for x in (-.12, .12): rope((x, 0, .012), (1, 0, 0), .122, 2, .010, 12)
for i in range(16):
    a, side = rnd.uniform(0, 2 * pi), rnd.choice((-1, 1))
    blade((side * .2, cos(a) * .08, sin(a) * .08), (side, cos(a) * .6, 0), rnd.uniform(.05, .09), .016, .02, GRASS + rnd.randrange(4), .03 * sin(a))
kit, *_ = export("bed_kit")
kit.hide_render = "--kit-icon" not in sys.argv
if "--kit-icon" in sys.argv:
    # 묶음 모양 확인용 그림(게임에는 쓰지 않음).
    obj.hide_render = True
    mesh = kit.data
    low = [min(v.co[i] for v in mesh.vertices) for i in range(3)]
    high = [max(v.co[i] for v in mesh.vertices) for i in range(3)]

# 아이콘: 다른 제작 아이콘과 같은 비스듬한 정투영, 투명 배경.
scene = bpy.context.scene
scene.render.engine = "CYCLES"
scene.cycles.samples = 32
scene.view_settings.view_transform = "Standard"
scene.world = bpy.data.worlds.new("Sky")
scene.world.color = (.42, .42, .42)
center = Vector([(a + b) / 2 for a, b in zip(low, high)])
direction = Vector((.85, -1, .72)).normalized()
bpy.ops.object.camera_add(location=center + direction * 5)
cam = bpy.context.object
cam.rotation_euler = (-direction).to_track_quat("-Z", "Y").to_euler()
cam.data.type = "ORTHO"
turn = cam.rotation_euler.to_quaternion()
seen = [turn.inverted() @ (v.co - center) for v in mesh.vertices]
span = [(min(p[i] for p in seen), max(p[i] for p in seen)) for i in (0, 1)]
cam.data.ortho_scale = max(b - a for a, b in span) * 1.1
cam.location += turn @ Vector((sum(span[0]) / 2, sum(span[1]) / 2, 0))
scene.camera = cam
for delta, power, size in (((-2, -3, 4), 420, 3), ((3, 1, 2.5), 200, 2)):
    bpy.ops.object.light_add(type="AREA", location=center + Vector(delta))
    lamp = bpy.context.object
    lamp.rotation_euler = (center - lamp.location).to_track_quat("-Z", "Y").to_euler()
    lamp.data.energy, lamp.data.shape, lamp.data.size = power, "DISK", size
scene.render.resolution_x = scene.render.resolution_y = 512
scene.render.film_transparent = True
scene.render.filepath = str(icons / "BedKit.png")
bpy.ops.render.render(write_still=True)
