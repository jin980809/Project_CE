"""모닥불에 거는 돌 냄비(cooking_pot), 국물·건더기·국자(cooking_stew) 내려놓은 냄비(cooking_pot_down) 모델과 가방 아이콘(StonePot), 모닥불 창 그림(Pot, PotFull) 생성. 프로젝트 루트에서 Blender -b -P 로 실행.

원점은 냄비 바닥 한가운데, x = 꼬챙이 막대 방향, z = 높이. 막대는 바닥에서 BAR 위에 있다(CampPotView.BarHeight와 같아야 줄이 막대에 걸린다).
건더기는 냄비 재료 칸마다 따로 있다: bit<칸 1~3>_<meat|fish|berry|coconut>. 게임에서 넣은 것만 켠다.
출력 폴더를 바꾸려면 -- <폴더> 를 붙인다(모델과 아이콘을 모두 그 폴더에 쓴다).
"""
import bpy, bmesh, math, random, sys
import numpy as np
from pathlib import Path
from mathutils import Vector, noise

args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
root = Path(__file__).resolve().parents[2] / "Assets/_Project"
models = Path(args[0]) if args else root / "Core/Resources/WorldProps"
icons = Path(args[0]) if args else root / "Features/Inventory/Art/Resources/InventoryIcons"

BAR, SOUP = .30, .152
SIDES = 13
rnd = random.Random(4)
bpy.ops.wm.read_factory_settings(use_empty=True)


def mat(name, color, rough=.9):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    m.diffuse_color = (*color, 1)
    b = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    b.inputs["Base Color"].default_value = (*color, 1)
    b.inputs["Roughness"].default_value = rough
    return m


STONE, WORN = mat("Pot stone", (.20, .215, .21)), mat("Pot stone worn", (.36, .37, .345))
SOOT, INSIDE = mat("Pot soot", (.055, .05, .048)), mat("Pot inside", (.10, .10, .095))
ROPE, ROPED = mat("Pot rope 0", (.49, .35, .15)), mat("Pot rope 1", (.34, .22, .08))
BROTH, WOOD = mat("Broth", (.50, .20, .045), .3), mat("Ladle wood", (.42, .22, .09))
MEAT, FISH = mat("Stew meat", (.23, .075, .03)), mat("Stew fish", (.62, .47, .33))
BERRY, COCO = mat("Stew berry", (.42, .02, .035), .4), mat("Stew coconut", (.80, .74, .60))


def mesh(name, points, faces, mats, ids=None, smooth=False):
    data = bpy.data.meshes.new(name)
    data.from_pydata(points, [], faces)
    for m in mats: data.materials.append(m)
    for i, p in enumerate(data.polygons):
        p.use_smooth = smooth
        p.material_index = ids[i] if ids else 0
    obj = bpy.data.objects.new(name, data)
    bpy.context.collection.objects.link(obj)
    return obj


def tube(points, radius, m, sides=4, closed=False, smooth=True):
    out, faces, n = [], [], len(points)
    for i, p in enumerate(points):
        a = points[i - 1] if closed or i else p
        b = points[(i + 1) % n] if closed or i < n - 1 else p
        d = (b - a).normalized()
        x = d.cross(Vector((.13, .97, .21))).normalized()
        y = d.cross(x)
        for s in range(sides):
            t = 2 * math.pi * s / sides
            out.append(p + (x * math.cos(t) + y * math.sin(t)) * radius)
    for i in range(n if closed else n - 1):
        j = (i + 1) % n
        for s in range(sides): faces.append((i * sides + s, i * sides + (s + 1) % sides, j * sides + (s + 1) % sides, j * sides + s))
    if not closed: faces += [tuple(reversed(range(sides))), tuple((n - 1) * sides + s for s in range(sides))]
    obj = mesh("tube", out, faces, [m], smooth=smooth)
    clean(obj)
    return obj


def clean(obj, triangles=False):
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=.0004)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    if triangles: bmesh.ops.triangulate(bm, faces=bm.faces)
    bm.to_mesh(obj.data)
    bm.free()


def curve(a, b, c, d, n):
    return [a * (1 - t) ** 3 + b * 3 * t * (1 - t) ** 2 + c * 3 * t * t * (1 - t) + d * t ** 3 for t in (i / n for i in range(n + 1))]


def join(name, objs):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.join()
    obj = bpy.context.object
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    obj.name = obj.data.name = name
    return obj


def export(name, objs):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.fbx(filepath=str(models / (name + ".fbx")), use_selection=True, object_types={"MESH"}, axis_forward="-Z", axis_up="Y",
                             bake_space_transform=True, apply_scale_options="FBX_SCALE_UNITS", mesh_smooth_type="FACE", add_leaf_bones=False, bake_anim=False)
    print("EXPORT", name, sum(len(p.vertices) - 2 for o in objs for p in o.data.polygons), "tris", len(objs), "objects")


# 냄비: 반지름, 높이, 재질(0 돌, 1 닳은 테두리, 2 그을음, 3 안쪽). 모닥불 돌처럼 각지게 쪼아 낸 면.
PROFILE = [(0, 0, 2), (.06, 0, 2), (.108, .022, 2), (.136, .066, 2), (.143, .112, 0), (.133, .15, 0), (.146, .163, 1), (.150, .180, 1), (.138, .192, 1),
           (.117, .188, 3), (.111, .15, 3), (.118, .11, 3), (.105, .06, 3), (0, .03, 3)]
points, faces, ids = [], [], []
for k, (r, z, _) in enumerate(PROFILE):
    for i in range(SIDES):
        a = 2 * math.pi * (i + (k % 2) * .5) / SIDES
        p = Vector((math.cos(a) * r, math.sin(a) * r, z))
        j = noise.noise_vector(p * 23) * (.013 if k < 9 else .002) + noise.noise_vector(p * 8) * (.007 if k < 9 else 0)
        points.append(p + Vector((j.x, j.y, j.z * .6)) if r else p)
for k in range(len(PROFILE) - 1):
    for i in range(SIDES):
        a, b = k * SIDES + i, k * SIDES + (i + 1) % SIDES
        faces.append((a, b, b + SIDES, a + SIDES))
        ids.append((0 if rnd.random() < .35 else 2) if k == 2 else PROFILE[k + 1][2])
body = mesh("body", points, faces, [STONE, WORN, SOOT, INSIDE], ids)
clean(body, True)
spare = body.copy()
spare.data = body.data.copy()
bpy.context.collection.objects.link(spare)
parts = [body]
for side in (-1, 1):
    # 돌 귀와, 귀에서 막대까지 두 가닥으로 꼰 줄.
    parts.append(tube([Vector((side * (.138 + .030 * math.sin(t * math.pi)), (t - .5) * .074, .135 + .006 * math.sin(t * math.pi))) for t in (i / 4 for i in range(5))], .0125, WORN, 6, smooth=False))
    line = curve(Vector((side * .166, 0, .128)), Vector((side * .165, 0, .20)), Vector((side * .06, 0, BAR - .05)), Vector((side * .012, 0, BAR + .004)), 15)
    for strand, m in ((0, ROPE), (1, ROPED)):
        length, twisted = 0, []
        for i, p in enumerate(line):
            if i: length += (p - line[i - 1]).length
            d = (line[min(i + 1, 15)] - line[max(i - 1, 0)]).normalized()
            x = d.cross(Vector((.1, .98, .17))).normalized()
            t = length * 75 + strand * math.pi
            twisted.append(p + (x * math.cos(t) + d.cross(x) * math.sin(t)) * .0042)
        parts.append(tube(twisted, .0052, m))
    parts.append(tube([Vector((side * .164, math.cos(a) * .019, .138 + math.sin(a) * .019)) for a in (i * math.pi / 4 for i in range(8))], .0075, ROPE, 4, True))
for i, x in enumerate((-.018, -.006, .006, .018)):
    parts.append(tube([Vector((x, math.cos(a) * .0215, BAR + math.sin(a) * .0215)) for a in (k * math.pi / 4 for k in range(8))], .0068, (ROPE, ROPED)[i % 2], 4, True))
pot = join("cooking_pot", parts)

# 불 옆에 내려놓은 냄비: 줄이 앞(-y)으로 넘어가 테두리에 걸쳐 늘어진다.
parts = [spare]
for side in (-1, 1):
    parts.append(tube([Vector((side * (.138 + .030 * math.sin(t * math.pi)), (t - .5) * .074, .135 + .006 * math.sin(t * math.pi))) for t in (i / 4 for i in range(5))], .0125, WORN, 6, smooth=False))
    parts.append(tube([Vector((side * .164, math.cos(a) * .019, .138 + math.sin(a) * .019)) for a in (i * math.pi / 4 for i in range(8))], .0075, ROPE, 4, True))
    line = curve(Vector((side * .172, -.012, .135)), Vector((side * .185, -.10, .15)), Vector((side * .10, -.185, .10)), Vector((0, -.172, .075)), 15)
    for strand, m in ((0, ROPE), (1, ROPED)):
        twisted = []
        for i, p in enumerate(line):
            d = (line[min(i + 1, 15)] - line[max(i - 1, 0)]).normalized()
            x = d.cross(Vector((.1, .17, .98))).normalized()
            t = i * 1.25 + strand * math.pi
            twisted.append(p + (x * math.cos(t) + d.cross(x) * math.sin(t)) * .0042)
        parts.append(tube(twisted, .0052, m))
down = join("cooking_pot_down", parts)

# 국물: 가운데가 원점이라 게임에서 물이 차오르듯 키울 수 있다.
soup = mesh("soup", [(0, 0, SOUP)] + [(math.cos(i * math.pi / 8) * .114, math.sin(i * math.pi / 8) * .114, SOUP) for i in range(16)],
            [(0, 1 + i, 1 + (i + 1) % 16) for i in range(16)], [BROTH])


def lump(x, y, size, m, jitter, z=0, sub=1):
    bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=sub, radius=1, location=(x, y, SOUP + z))
    o = bpy.context.object
    o.data.materials.append(m)
    for v in o.data.vertices: v.co *= 1 + rnd.uniform(-jitter, jitter)
    for p in o.data.polygons: p.use_smooth = sub > 1
    o.scale = size
    o.rotation_euler = (rnd.uniform(-.3, .3), rnd.uniform(-.3, .3), rnd.uniform(0, 6))
    return o


stew = [soup]
for slot in range(3):
    a = math.radians(90 + 120 * slot)

    def at(out, side):
        return math.cos(a) * out - math.sin(a) * side, math.sin(a) * out + math.cos(a) * side
    stew.append(join(f"bit{slot + 1}_meat", [lump(*at(o, s), (.027, .021, .015), MEAT, .18) for o, s in ((.075, -.022), (.045, .035))]))
    stew.append(join(f"bit{slot + 1}_fish", [lump(*at(o, s), (.032, .015, .011), FISH, .12) for o, s in ((.080, .020), (.045, -.030))]))
    stew.append(join(f"bit{slot + 1}_berry", [lump(*at(o, s), (.0125,) * 3, BERRY, 0, .003, 2) for o, s in ((.085, -.010), (.055, .030), (.035, -.020))]))
    stew.append(join(f"bit{slot + 1}_coconut", [lump(*at(o, s), (.022, .013, .008), COCO, .1) for o, s in ((.080, -.025), (.075, .030), (.035, .005))]))
start, end = Vector((.045, -.02, SOUP - .012)), Vector((.125, .10, SOUP + .125))
stew.append(join("ladle", [tube(curve(start, start.lerp(end, .3), start.lerp(end, .7), end, 4), .0085, WOOD, 6, smooth=False)]))
export("cooking_pot", [pot])
export("cooking_stew", stew)
export("cooking_pot_down", [down])

# 아이콘: 빈 냄비. 다른 제작 아이콘과 같은 비스듬한 정투영, 투명 배경.
for o in stew + [down]: o.hide_render = True
scene = bpy.context.scene
scene.render.engine = "CYCLES"
scene.cycles.samples = 32
scene.view_settings.view_transform = "Standard"
scene.world = bpy.data.worlds.new("Sky")
scene.world.color = (.42, .42, .42)
center = Vector((0, 0, .155))
direction = Vector((.55, -1, .62)).normalized()
bpy.ops.object.camera_add(location=center + direction * 5)
cam = bpy.context.object
cam.rotation_euler = (-direction).to_track_quat("-Z", "Y").to_euler()
cam.data.type = "ORTHO"
cam.data.ortho_scale = .40
scene.camera = cam
for delta, power, size in (((-2, -3, 4), 420, 3), ((3, 1, 2.5), 200, 2)):
    bpy.ops.object.light_add(type="AREA", location=center + Vector(delta))
    lamp = bpy.context.object
    lamp.rotation_euler = (center - lamp.location).to_track_quat("-Z", "Y").to_euler()
    lamp.data.energy, lamp.data.shape, lamp.data.size = power, "DISK", size
scene.render.resolution_x = scene.render.resolution_y = 512
scene.render.film_transparent = True
scene.render.filepath = str(icons / "StonePot.png")
bpy.ops.render.render(write_still=True)


# 모닥불 창에 거는 그림(12-28 사용자: 꼬챙이 자리에 냄비): 빈 냄비와 국물이 든 냄비. 창 그림들처럼 어두운 테두리를 두른다.
def outline(path, width):
    img = bpy.data.images.load(str(path))
    w, h = img.size
    px = np.array(img.pixels[:], dtype=np.float32).reshape(h, w, 4)
    grown = np.zeros((h, w), np.float32)
    for dy in range(-width, width + 1):
        for dx in range(-width, width + 1):
            if dx * dx + dy * dy <= width * width: grown = np.maximum(grown, np.roll(px[..., 3], (dy, dx), (0, 1)))
    a = px[..., 3:4]
    out = np.maximum(a, grown[..., None])
    line = np.array((.09, .05, .03), np.float32)
    px[..., :3] = np.where(out > 0, (px[..., :3] * a + line * (out - a)) / np.maximum(out, 1e-4), 0)
    px[..., 3:4] = out
    img.pixels = px.ravel().tolist()
    img.filepath_raw = str(path)
    img.file_format = "PNG"
    img.save()


windows = Path(args[0]) if args else root / "Shared/Resources/Shared/UI/Ingame/Station"
direction = Vector((0, -1, .48)).normalized()
center = Vector((0, 0, .155))
cam.location = center + direction * 5
cam.rotation_euler = (-direction).to_track_quat("-Z", "Y").to_euler()
cam.data.ortho_scale = .38
for name, full in (("Pot", False), ("PotFull", True)):
    soup.hide_render = not full
    path = windows / (name + ".png")
    scene.render.filepath = str(path)
    bpy.ops.render.render(write_still=True)
    outline(path, 5)
