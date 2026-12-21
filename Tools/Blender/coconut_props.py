"""코코넛 6종(통·과육·껍데기·껍데기에 담긴 물 3가지) 모델과 투명 아이콘 생성. 프로젝트 루트에서 Blender -b -P 로 실행."""
import bpy, math, random
from pathlib import Path
from mathutils import Vector, noise
from math import sin, cos, pi

root = Path(__file__).resolve().parents[2] / "Assets/_Project/Features/Inventory/Art"
names = dict(coconut="Coconut", coconut_flesh="CoconutFlesh", coconut_shell="CoconutShell",
             shell_sea_water="ShellSeaWater", shell_pond_water="ShellPondWater", shell_boiled_water="ShellBoiledWater")
SIDES = 28
R = .085  # 껍데기 반지름(m)

def material(name, rgb, rough=.8):
    m = bpy.data.materials.new(name)
    m.diffuse_color = (*rgb, 1)
    m.use_nodes = True
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (*rgb, 1)
    bsdf.inputs["Roughness"].default_value = rough
    return m

def mesh(name, pts, faces, mats, ids, smooth=True):
    m = bpy.data.meshes.new(name)
    m.from_pydata(pts, [], faces)
    m.update()
    for mat in mats: m.materials.append(mat)
    for f, i in zip(m.polygons, ids):
        f.material_index = i
        f.use_smooth = smooth
    o = bpy.data.objects.new(name, m)
    bpy.context.collection.objects.link(o)
    return o

def lathe(profile, mats, ids, rough=0., name="Lathe"):
    """(반지름, 높이) 줄을 돌려 만든다. 양 끝 반지름이 0이면 한 점으로 막는다. ids는 줄 사이마다의 재질."""
    pts, rings = [], []
    for r, z in profile:
        if r < 1e-6:
            rings.append([len(pts)] * SIDES)
            pts.append((0, 0, z))
            continue
        ring = []
        for j in range(SIDES):
            a = 2 * pi * j / SIDES
            k = 1 + rough * noise.noise(Vector((cos(a) * 3, sin(a) * 3, z * 45)))
            ring.append(len(pts))
            pts.append((r * k * cos(a), r * k * sin(a), z))
        rings.append(ring)
    faces, use = [], []
    for i in range(len(rings) - 1):
        for j in range(SIDES):
            l = (j + 1) % SIDES
            quad = []
            for v in (rings[i][j], rings[i][l], rings[i + 1][l], rings[i + 1][j]):
                if v not in quad: quad.append(v)
            if len(quad) > 2:
                faces.append(tuple(quad)); use.append(ids[i])
    return mesh(name, pts, faces, mats, use)

def tuft(at, out, length, width, mat):
    """껍질 겉의 섬유 한 가닥."""
    out = Vector(out).normalized()
    side = out.cross(Vector((0, 0, 1)))
    side = side.normalized() if side.length > 1e-3 else Vector((1, 0, 0))
    down = side.cross(out).normalized()
    at = Vector(at)
    pts = [at - side * width, at + side * width, at + down * length + out * width * 1.2]
    mesh("Fiber", [tuple(p) for p in pts] , [(0, 1, 2), (2, 1, 0)], [mat], [0, 0], False)

def coconut():
    n = 14
    # 위아래로 조금 길고 위가 뾰족한 공.
    prof = []
    for i in range(n + 1):
        t = pi * i / n
        z = -cos(t) * .108
        prof.append((max(0, sin(t)) * .094 * (1 - .10 * (z / .108)), z))
    lathe(prof, [husk, dark], [0] * n, .05)
    random.seed(4)
    for _ in range(150):
        t, a = random.uniform(.35, 2.6), random.uniform(0, 2 * pi)
        out = Vector((sin(t) * cos(a), sin(t) * sin(a), cos(t)))
        tuft((out.x * .0925, out.y * .0925, out.z * .106), out, random.uniform(.018, .04), random.uniform(.0012, .0026), random.choice([fiber, dark, husk]))
    # 꼭지 쪽의 눈 세 개.
    for i in range(3):
        a = 2 * pi * i / 3 + .4
        out = Vector((cos(a) * .42, sin(a) * .42, .9)).normalized()
        bpy.ops.mesh.primitive_uv_sphere_add(segments=12, ring_count=6, location=(out.x * .086, out.y * .086, out.z * .099))
        o = bpy.context.object
        o.scale = (.014, .014, .007)
        o.rotation_euler = out.to_track_quat("Z", "Y").to_euler()
        o.data.materials.append(char)

def bowl(outer, inner_mat, edge_mat, thick):
    """반으로 쪼갠 껍데기. 가장자리가 위(+Z)를 본다."""
    n = 9
    out = [(outer * sin(pi / 2 * i / n), -outer * .86 * cos(pi / 2 * i / n)) for i in range(n + 1)]
    ins = [((outer - thick) * sin(pi / 2 * i / n), -(outer - thick) * .86 * cos(pi / 2 * i / n)) for i in range(n, -1, -1)]
    prof = out + ins
    ids = [0] * n + [2] + [1] * n
    return lathe(prof, [husk, inner_mat, edge_mat], ids, .035, "Shell")

def shell(water=None):
    bowl(R, inner, edge, .009)
    random.seed(8)
    for _ in range(34):
        t, a = random.uniform(.25, 1.35), random.uniform(0, 2 * pi)
        out = Vector((sin(t) * cos(a), sin(t) * sin(a), -cos(t)))
        tuft((out.x * R * .99, out.y * R * .99, out.z * R * .85), out, random.uniform(.012, .026), random.uniform(.0015, .003), random.choice([fiber, dark]))
    if water:
        level = -.016
        r = (R - .009) * math.sqrt(max(0, 1 - (level / ((R - .009) * .86)) ** 2)) * 1.01
        lathe([(0, level), (r * .55, level + .0006), (r * .8, level + .0002), (r, level + .001)], [water], [0, 0, 0], 0, "Water")

def flesh():
    """껍데기에서 떼어 낸 흰 과육 두 조각."""
    def piece(at, turn, tilt, a0, a1):
        steps, rows, ro, ri = 12, 6, .078, .056
        pts, faces, ids = [], [], []
        for r in (ro, ri):
            for i in range(rows + 1):
                t = .28 + (pi / 2 - .28) * i / rows
                for j in range(steps + 1):
                    a = a0 + (a1 - a0) * j / steps
                    pts.append((r * sin(t) * cos(a), r * sin(t) * sin(a), -r * .86 * cos(t)))
        w, half = steps + 1, (rows + 1) * (steps + 1)
        def quad(a, b, c, d, i): faces.append((a, b, c, d)); ids.append(i)
        for i in range(rows):
            for j in range(steps):
                k = i * w + j
                quad(k, k + 1, k + w + 1, k + w, 1)
                quad(half + k + w, half + k + w + 1, half + k + 1, half + k, 0)
        for i in range(rows):
            for j in (0, steps):
                k = i * w + j
                q = (k, k + w, half + k + w, half + k)
                quad(*(q if j == 0 else q[::-1]), 0)
        for j in range(steps):
            quad(j, half + j, half + j + 1, j + 1, 0)
            k = rows * w + j
            quad(k, k + 1, half + k + 1, half + k, 0)
        o = mesh("Flesh", pts, faces, [white, skin], ids)
        for p in o.data.polygons: p.use_smooth = p.index < rows * steps * 2
        o.location = at
        o.rotation_euler = (tilt, 0, turn)
    piece((0, .012, .0), 0, 0, 0, pi * .95)
    piece((.012, -.018, .0), .25, .12, pi * 1.05, pi * 1.9)

for key, label in names.items():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    husk = material("Husk", (.17, .085, .036))
    dark = material("HuskDark", (.085, .04, .018))
    fiber = material("HuskFiber", (.36, .215, .10))
    char = material("Eye", (.028, .015, .009))
    inner = material("ShellInside", (.33, .19, .095), .55)
    edge = material("ShellEdge", (.62, .47, .29))
    white = material("Flesh", (.90, .87, .77), .5)
    skin = material("FleshSkin", (.40, .235, .12))
    sea, pond, boiled = [material(n, c, .12) for n, c in (("SeaWater", (.022, .17, .25)), ("PondWater", (.105, .25, .115)), ("BoiledWater", (.30, .60, .80)))]
    {"coconut": coconut, "coconut_flesh": flesh, "coconut_shell": shell, "shell_sea_water": lambda: shell(sea),
     "shell_pond_water": lambda: shell(pond), "shell_boiled_water": lambda: shell(boiled)}[key]()
    bpy.ops.object.select_all(action="SELECT")
    bpy.context.view_layer.objects.active = bpy.context.selected_objects[0]
    bpy.ops.object.join()
    o = bpy.context.object
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    o.name = o.data.name = key
    bpy.ops.export_scene.fbx(filepath=str(root / "HeldItems/Models" / (key + ".fbx")), use_selection=True, axis_forward="-Z", axis_up="Y",
                             bake_space_transform=True, add_leaf_bones=False, bake_anim=False)
    # 아이콘에만 섬유 결을 넣는다(모델은 다른 손 모델처럼 단색 재질).
    for mat, tone in ((husk, (.30, .165, .075)), (inner, (.20, .10, .045)), (skin, (.24, .13, .06))):
        nodes, links = mat.node_tree.nodes, mat.node_tree.links
        bsdf = nodes.get("Principled BSDF")
        where, stretch, grain, ramp, bump = [nodes.new("ShaderNode" + n) for n in ("TexCoord", "Mapping", "TexNoise", "ValToRGB", "Bump")]
        stretch.inputs["Scale"].default_value = (90, 90, 14)
        grain.inputs["Detail"].default_value = 6
        ramp.color_ramp.elements[0].position, ramp.color_ramp.elements[1].position = .35, .68
        ramp.color_ramp.elements[0].color = bsdf.inputs["Base Color"].default_value
        ramp.color_ramp.elements[1].color = (*tone, 1)
        bump.inputs["Strength"].default_value = .5
        bump.inputs["Distance"].default_value = .003
        links.new(where.outputs["Object"], stretch.inputs["Vector"])
        links.new(stretch.outputs["Vector"], grain.inputs["Vector"])
        links.new(grain.outputs["Fac"], ramp.inputs["Fac"])
        links.new(ramp.outputs["Color"], bsdf.inputs["Base Color"])
        links.new(grain.outputs["Fac"], bump.inputs["Height"])
        links.new(bump.outputs["Normal"], bsdf.inputs["Normal"])
    # 아이콘: 껍데기 안의 물이 보이게 위에서 내려다본다.
    sc = bpy.context.scene
    sc.render.engine = "CYCLES"
    sc.cycles.samples = 24
    sc.view_settings.view_transform = "Standard"
    sc.world = bpy.data.worlds.new("Sky")
    sc.world.color = (.30, .30, .30)
    verts = [v.co for v in o.data.vertices]
    center = Vector([(max(p[i] for p in verts) + min(p[i] for p in verts)) * .5 for i in range(3)])
    direction = Vector((.3, -1, .35 if key == "coconut" else .8)).normalized()
    bpy.ops.object.camera_add(location=center + direction * 4)
    cam = bpy.context.object
    cam.rotation_euler = (-direction).to_track_quat("-Z", "Y").to_euler()
    cam.data.type = "ORTHO"
    q = cam.rotation_euler.to_quaternion().inverted()
    proj = [q @ (v - center) for v in verts]
    cam.data.ortho_scale = max(max(v[i] for v in proj) - min(v[i] for v in proj) for i in (0, 1)) * 1.14
    cam.location += cam.rotation_euler.to_quaternion() @ Vector([(max(v[i] for v in proj) + min(v[i] for v in proj)) * .5 if i < 2 else 0 for i in range(3)])
    sc.camera = cam
    for delta, power, size in [((-2, -3, 4), 120, 3), ((2, 2, 2), 70, 2)]:
        bpy.ops.object.light_add(type="AREA", location=center + Vector(delta))
        lamp = bpy.context.object
        lamp.rotation_euler = (center - lamp.location).to_track_quat("-Z", "Y").to_euler()
        lamp.data.energy = power
        lamp.data.shape = "DISK"
        lamp.data.size = size
    sc.render.resolution_x = sc.render.resolution_y = 512
    sc.render.resolution_percentage = 100
    sc.render.film_transparent = True
    sc.render.filepath = str(root / "Resources/InventoryIcons" / (label + ".png"))
    bpy.ops.render.render(write_still=True)
