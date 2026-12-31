"""조리 화면(CookingWindow)의 큰 냄비·프라이팬과 그 안에서 익는 재료 그림. 프로젝트 루트에서 Blender -b -P 로 실행.
-- 뒤에 요리 Id나 Tools를 쓰면 그것만 한다. --out <폴더>를 붙이면 그 폴더에 쓴다.

요리 모델(meat_models.py)과 같은 모양을 그릇 없이 그려, 조리하다가 완성 요리로 자연스럽게 이어진다.
<Id>_Raw(날것 색의 고기) → <Id>_Done(다 익은 고기), <Id>_Side(같이 넣는 재료), <Id>_Sauce(고기 밑에 깔리는 소스). 모두 같은 카메라라 조리 도구 그림 위에 같은 자리로 겹쳐 그린다.
국물은 흰 그림(Soup) 하나를 게임에서 물들인다.
"""
import bpy, sys
from math import cos, sin, pi, radians
from pathlib import Path
from mathutils import Matrix, Vector

sys.dont_write_bytecode = True
argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
sys.argv = sys.argv[:1]
sys.path.insert(0, str(Path(__file__).resolve().parent))
import meat_models as mm

root = Path(__file__).resolve().parents[2] / "Assets/_Project"
out = root / "Features/Inventory/Art/Resources/Cooking"
if "--out" in argv:
    at = argv.index("--out")
    out = Path(argv[at + 1])
    del argv[at:at + 2]
out.mkdir(parents=True, exist_ok=True)
mm.preview = Path(bpy.app.tempdir)
# 냄비 국물 높이(m)와, 그 안에 맞춘 건더기 크기. 프라이팬은 접시 바닥(8mm)을 팬 바닥(6mm)에 맞춘다.
SOUP, SOUP_RADIUS, POT_FOOD, PAN_FOOD = .118, .128, 1.42, 1.08
# 통게와 통농어는 커서 도구 안에 들어가게 줄인다.
FIT = {"CrabPot": 1.12, "PerchSaltFry": .84}
DIRECTION = Vector((0, -.66, 1)).normalized()
# 날것일 때의 색. 여기 없는 색(뼈, 비계, 눈)은 익은 것과 같다.
RAW = {
    "RabbitMeat": (.68, .25, .21), "WolfMeat": (.30, .045, .05), "BirdMeat": (.55, .20, .16), "ChickenMeat": (.82, .50, .38),
    "Crab": (.10, .11, .10), "Pike": None, "Venison": (.30, .022, .026), "BoarMeat": (.52, .09, .08), "SharkMeat": (.80, .60, .56),
    "Perch": None, "Salmon": (.80, .30, .17),
}
KEEP = {"bone", "fat", "sinew", "pupil", "silver", "belly", "grain", "tip"}


def split(row):
    """요리의 음식 면을 고기와 곁들임으로 나눈다. (Shape, {이름: 면 번호들}, 국물 높이 mm)"""
    g, tags, level = mm.Shape(), {}, [0]

    def tagged(function, tag):
        def call(shape, *args, **kw):
            start = len(shape.faces)
            function(shape, *args, **kw)
            for i in range(start, len(shape.faces)): tags.setdefault(i, tag)
        return call

    saved = {n: getattr(mm, n) for n in ("berry", "banana", "coconut", "sauce", "plate", "bowl")}
    # 소스는 고기 밑에 깔리므로 따로 그린다. 소스가 부르는 열매는 곁들임이다.
    for n in ("berry", "banana", "coconut"): setattr(mm, n, tagged(saved[n], "Side"))
    mm.sauce = tagged(saved["sauce"], "Sauce")
    mm.plate = lambda *a: None
    def level_of(shape, broth, height): level[0] = height * .8625
    mm.bowl = level_of
    kind = row["needs"][0]["item"]
    try:
        if row["tool"] == "pot": mm.soup(g, kind)
        else: mm.fry(g, kind, row["size"])
    finally:
        for n, f in saved.items(): setattr(mm, n, f)
    parts = {"Main": [], "Side": [], "Sauce": []}
    for i in range(len(g.faces)): parts[tags.get(i, "Main")].append(i)
    return g, parts, level[0]


def palette_of(row):
    kind = row["needs"][0]["item"]
    colors = dict(mm.order["sharedColors"])
    colors.update(mm.models[mm.roasts[kind]]["colors"])
    colors.setdefault("fin", (.19, .073, .018))
    # 그릇이 없으면 열매 꼭지가 이 색으로 나온다.
    colors.setdefault("crust", colors["coconutShell"])
    colors.setdefault("dorsal", colors.get("top", (0, 0, 0)))
    colors.update(pupil=(.015, .019, .012), silver=(.71, .67, .59))
    return colors


def layer(row, g, faces, name, raw):
    kind = row["needs"][0]["item"]
    colors = palette_of(row)
    keep = [i for i in faces if not (raw and g.colors[i] == "saltGrain")]
    if raw:
        base = RAW[kind]
        for key in set(g.colors[i] for i in keep):
            if key in KEEP: continue
            if base is None:
                skin = mm.models[kind]["colors"]
                colors[key] = skin.get(key, skin["top"])
            elif key in ("scorch", "ring"): colors[key] = [c * .82 for c in base]
            elif key == "skin" and kind == "SharkMeat": pass
            else:
                light = sum(colors[key]) / max(.02, sum(palette_of(row).get("skin", palette_of(row).get("meat", colors[key]))))
                colors[key] = [min(1, c * min(1.15, max(.7, light ** .3))) for c in base]
        if "fat" in colors: colors["fat"] = (.83, .66, .54)
    # 텍스처 한 장에 색을 여섯까지만 담을 수 있어 비슷한 것은 합친다.
    alias = {"dorsal": "fin"}
    names = [alias.get(g.colors[i], g.colors[i]) for i in keep]
    while len(set(names)) > 6:
        rare = min(set(names), key=names.count)
        near = min(set(names) - {rare}, key=lambda k: sum((a - b) ** 2 for a, b in zip(colors[k], colors[rare])))
        names = [near if n == rare else n for n in names]
    s = mm.Shape()
    used = {}
    for i in keep:
        face = []
        for v in g.faces[i]:
            if v not in used:
                used[v] = len(s.points)
                s.points.append(g.points[v])
            face.append(used[v])
        s.faces.append(tuple(face))
    s.colors = names
    item = {"id": name, "type": "icon", "raw": kind} if raw else {"id": name, "type": "dish", "needs": row["needs"]}
    build = dict(item, type="dish", id=name)
    build.pop("raw", None)
    obj = s.build(build, {k: mm.material(name + " " + k, colors[k], .4) for k in dict.fromkeys(names)})
    mm.relief(mm.texture(item, obj, maps))
    return obj


def cut(obj, z):
    """국물 아래로 잠긴 부분을 잘라 낸다."""
    import bmesh
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=(0, 0, z), plane_no=(0, 0, 1), clear_inner=True)
    bm.to_mesh(obj.data)
    bm.free()


def load(name, turn):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=str(root / f"Core/Resources/WorldProps/{name}.fbx"))
    made = [o for o in bpy.data.objects if o not in before]
    for o in made:
        if o.parent is None: o.matrix_world = Matrix.Rotation(radians(turn), 4, "Z") @ o.matrix_world
    return [o for o in made if o.type == "MESH"]


bpy.ops.wm.read_factory_settings(use_empty=True)
maps = mm.pattern()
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
cam = scene.camera = bpy.data.objects.new("Camera", bpy.data.cameras.new("Camera"))
scene.collection.objects.link(cam)
cam.data.type = "ORTHO"
cam.rotation_euler = DIRECTION.to_track_quat("Z", "Y").to_euler()
for at, power, wide in (((-2, -3, 4), 260, 3), ((3, 1, 2.5), 130, 2)):
    lamp = bpy.data.objects.new("Lamp", bpy.data.lights.new("Lamp", "AREA"))
    scene.collection.objects.link(lamp)
    lamp.location = at
    lamp.rotation_euler = (-Vector(at)).to_track_quat("-Z", "Y").to_euler()
    lamp.data.energy, lamp.data.shape, lamp.data.size = power, "DISK", wide

pan = load("frying_pan", -32)
pots = {"StonePot": load("cooking_pot_down", 0), "TinPot": load("tin_pot_down", 0)}
bpy.ops.mesh.primitive_circle_add(vertices=64, radius=SOUP_RADIUS, fill_type="NGON", location=(0, 0, SOUP))
soup = bpy.context.object
white = bpy.data.materials.new("Soup")
if bpy.app.version < (5, 0): white.use_nodes = True
shader = next(n for n in white.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
shader.inputs["Base Color"].default_value = (.8, .8, .8, 1)
shader.inputs["Roughness"].default_value = .3
soup.data.materials.append(white)
stage = pan + [o for p in pots.values() for o in p] + [soup]


def look(tool):
    if tool == "pan": center, cam.data.ortho_scale = Vector((.075, -.03, .02)), .47
    else: center, cam.data.ortho_scale = Vector((0, 0, SOUP * .72)), .40
    cam.location = center + DIRECTION * 5


def shoot(name, show, catch=()):
    for o in bpy.data.objects:
        if o.type != "MESH": continue
        o.hide_render = o not in show and o not in catch
        o.is_shadow_catcher = o in catch
    scene.render.filepath = str(out / (name + ".png"))
    bpy.ops.render.render(write_still=True)


if not argv or "Tools" in argv:
    look("pan")
    shoot("Pan", pan)
    look("pot")
    for name, parts in pots.items(): shoot(name, parts)
    shoot("Soup", [soup])
for row in mm.models.values():
    if row["type"] != "dish" or row["id"] == "PlainStew" or argv and row["id"] not in argv: continue
    g, parts, level = split(row)
    pot = row["tool"] == "pot"
    look(row["tool"])
    for name, faces, raw in ((row["id"] + "_Raw", parts["Main"], True), (row["id"] + "_Done", parts["Main"], False), (row["id"] + "_Side", parts["Side"], False),
                             (row["id"] + "_Sauce", parts["Sauce"], False)):
        if not faces: continue
        obj = layer(row, g, faces, name, raw)
        k = FIT.get(row["id"], POT_FOOD if pot else PAN_FOOD)
        if pot: cut(obj, level * .001)
        obj.matrix_world = Matrix.Translation((0, 0, SOUP - level * .001 * k + .0005 if pot else .006 - .008 * k)) @ Matrix.Scale(k, 4)
        shoot(name, [obj], [soup] if pot else pan)
        obj.hide_render = True
    print("COOK", row["id"], {k: len(v) for k, v in parts.items()}, flush=True)
