"""대표 요리 모델을 먹은 만큼 줄어드는 단계로 나누고, 먹기 창에 쓰는 단계별 그림을 만든다. 프로젝트 루트에서 Blender -b -P 로 실행.
-- 뒤에 요리 Id를 쓰면 그 요리만 한다. --out <폴더>를 붙이면 모델과 그림을 모두 그 폴더에 쓴다.

모델(WorldProps/Dishes/<Id>.fbx)은 다시 만들지 않고 나누기만 한다: Vessel(그릇) + Stage3(가득) · Stage2 · Stage1(음식). 게임은 Stage를 하나만 보인다(DishModel).
그림(DishIcons/<Id>_2, _1, _0)은 가득 찬 그림 <Id>.png와 보는 방향·크기가 같아 겹쳐 바꿀 수 있다.
meat_models.py로 요리 모델을 새로 뽑았으면 이것을 다시 돌린다. 이미 나눈 모델은 그림만 다시 만든다.
"""
import bpy, bmesh, sys
sys.dont_write_bytecode = True
from math import radians
from pathlib import Path
from mathutils import Matrix, Vector

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
sys.argv = sys.argv[:1]
sys.path.insert(0, str(Path(__file__).resolve().parent))
import meat_models

root = Path(__file__).resolve().parents[2] / "Assets/_Project"
models, icons = root / "Core/Resources/WorldProps/Dishes", root / "Features/Inventory/Art/Resources/DishIcons"
out = None
if "--out" in argv:
    at = argv.index("--out")
    out = Path(argv[at + 1])
    del argv[at:at + 2]
# 단계마다 남는 음식의 가로 비율(왼쪽부터)과 국물이 내려가는 깊이.
KEEP, DROP = {2: .64, 1: .34}, {2: .014, 1: .028}


def islands(bm):
    seen = set()
    for v in bm.verts:
        if v in seen: continue
        stack, group = [v], []
        seen.add(v)
        while stack:
            a = stack.pop()
            group.append(a)
            for e in a.link_edges:
                b = e.other_vert(a)
                if b not in seen:
                    seen.add(b)
                    stack.append(b)
        yield group


def size(group):
    return [max(v.co[i] for v in group) - min(v.co[i] for v in group) for i in range(3)]


def part(source, name, change):
    """source를 복사해 change(bm)로 고친 물체."""
    bm = bmesh.new()
    bm.from_mesh(source.data)
    change(bm)
    data = bpy.data.meshes.new(name)
    for face in bm.faces: face.smooth = True
    for edge in bm.edges: edge.smooth = not edge.is_manifold or edge.calc_face_angle() < radians(42)
    bm.to_mesh(data)
    bm.free()
    for m in source.data.materials: data.materials.append(m)
    obj = bpy.data.objects.new(name, data)
    bpy.context.collection.objects.link(obj)
    return obj


def is_vessel(group, biggest):
    # 가장 큰 덩어리가 그릇, 25점짜리 긴 줄은 코코넛 껍데기 겉의 섬유다(meat_models.bowl).
    return group is biggest or len(group) == 25 and size(group)[2] > .05 and min(v.co.z for v in group) < .02


def broth_faces(group):
    """국물 윗면: 그릇 안쪽에서 위를 보는 넓은 면. 접시에는 없다."""
    top = max(v.co.z for v in group)
    if top < .05: return []
    faces = {f for v in group for f in v.link_faces}
    big = max((f for f in faces if f.normal.z > .9 and f.calc_center_median().z > top * .6), key=lambda f: f.calc_area())
    level = big.calc_center_median().z
    return [f for f in faces if abs(f.calc_center_median().z - level) < .0012 and f.normal.z > .9 and f.calc_center_median().xy.length < .09]


def split(dish):
    uv_name = dish.data.uv_layers.active.name
    if dish.data.has_custom_normals:
        bpy.context.view_layer.objects.active = dish
        dish.select_set(True)
        bpy.ops.mesh.customdata_custom_splitnormals_clear()

    def groups(bm):
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
        bm.normal_update()
        found = list(islands(bm))
        return found, max(found, key=lambda g: max(size(g)[:2]))

    def vessel(bm):
        found, biggest = groups(bm)
        cap = broth_faces(biggest)
        bmesh.ops.delete(bm, geom=[v for g in found if not is_vessel(g, biggest) for v in g], context="VERTS")
        if not cap: return
        # 국물 밑에는 안쪽 벽이 없다. 국물이 줄면 보이도록 테두리에서 바닥까지 속껍질을 잇는다.
        uv = bm.loops.layers.uv[uv_name]
        rim = [e for f in cap for e in f.edges if sum(g in cap for g in e.link_faces) == 1]
        wall = max((f for e in rim for f in e.link_faces if f not in cap), key=lambda f: f.calc_center_median().z)
        flesh = sum((l[uv].uv for l in wall.loops), Vector((0, 0))) / len(wall.loops)
        center = sum((e.verts[0].co for e in rim), Vector()) / len(rim)
        bmesh.ops.delete(bm, geom=cap, context="FACES")
        rim = [e for e in rim if e.is_valid]
        for scale, drop in ((.93, .014), (.82, .028), (.62, .040), (.30, .047), (.02, .049)):
            made = bmesh.ops.extrude_edge_only(bm, edges=rim)["geom"]
            verts = [g for g in made if isinstance(g, bmesh.types.BMVert)]
            for v in verts:
                r = v.co.xy - center.xy
                v.co.xy = center.xy + r.normalized() * r.length * scale / vessel.last
                v.co.z = center.z - drop * vessel.depth
            for f in made:
                if isinstance(f, bmesh.types.BMFace):
                    for l in f.loops: l[uv].uv = flesh
            rim = [g for g in made if isinstance(g, bmesh.types.BMEdge)]
            vessel.last = scale
        for f in bmesh.ops.holes_fill(bm, edges=rim, sides=0)["faces"]:
            for l in f.loops: l[uv].uv = flesh
        bmesh.ops.recalc_face_normals(bm, faces=[f for f in bm.faces])

    vessel.last, vessel.depth = 1, 1

    def food(stage):
        def change(bm):
            found, biggest = groups(bm)
            cap = broth_faces(biggest)
            keep_cap = set(cap)
            shell = {v for g in found if is_vessel(g, biggest) for v in g}
            bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.verts[0] in shell and f not in keep_cap], context="FACES")
            bmesh.ops.delete(bm, geom=[e for e in bm.edges if not e.link_faces], context="EDGES_FACES") if any(not e.link_faces for e in bm.edges) else None
            bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
            if stage == 3: return
            broth = {v for f in cap if f.is_valid for v in f.verts}
            solid = [g for g in islands(bm) if g[0] not in broth]
            low, high = min(v.co.x for g in solid for v in g), max(v.co.x for g in solid for v in g)
            edge = low + (high - low) * KEEP[stage]
            slope = Vector((1, -.22, 0)).normalized()
            at = Vector((edge, 0, 0))
            uv = bm.loops.layers.uv[uv_name]
            for g in solid:
                side = [(v.co - at).dot(slope) for v in g]
                if max(side) <= 0: continue
                if min(side) >= 0 or max(size(g)) < .032:
                    if sum(side) / len(side) > 0: bmesh.ops.delete(bm, geom=g, context="VERTS")
                    continue
                geom = list(g) + list({e for v in g for e in v.link_edges}) + list({f for v in g for f in v.link_faces})
                cut = bmesh.ops.bisect_plane(bm, geom=geom, plane_co=at, plane_no=slope, clear_outer=True)["geom_cut"]
                edges = [e for e in cut if isinstance(e, bmesh.types.BMEdge) and e.is_valid]
                near = next((l[uv].uv.copy() for e in edges for l in e.link_loops), None)
                for f in bmesh.ops.holes_fill(bm, edges=edges, sides=0)["faces"]:
                    f.material_index = 0
                    for l in f.loops: l[uv].uv = near
            if broth:
                # 국물이 줄면 건더기도 같이 내려앉고, 국물 면은 좁아진 그릇 안쪽에 맞춘다.
                for v in bm.verts: v.co.z -= DROP[stage]
                center = sum((v.co for v in broth), Vector()) / len(broth)
                fit = {2: .925, 1: .815}[stage]
                for v in broth: v.co.xy = center.xy + (v.co.xy - center.xy) * fit
                # 통게처럼 그릇 밖까지 뻗은 것이 벽을 뚫지 않게 국물 너비에 맞춰 줄인다.
                reach = min((v.co.xy - center.xy).length for v in broth if (v.co.xy - center.xy).length > .04)
                rest = [v for v in bm.verts if v not in broth]
                far = max((v.co.xy - center.xy).length for v in rest)
                shrink = min(1, reach * 1.04 / far)
                for v in rest: v.co = center + (v.co - center) * shrink
        return change

    parts = [part(dish, "Vessel", vessel)] + [part(dish, f"Stage{k}", food(k)) for k in (3, 2, 1)]
    bpy.data.objects.remove(dish)
    return parts


def shoot(name, parts):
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
    for at, power, wide in (((-2, -3, 4), 260, 3), ((3, 1, 2.5), 130, 2)):
        bpy.ops.object.light_add(type="AREA", location=at)
        lamp = bpy.context.object
        lamp.rotation_euler = (-lamp.location).to_track_quat("-Z", "Y").to_euler()
        lamp.data.energy, lamp.data.shape, lamp.data.size = power, "DISK", wide
    direction, roll = meat_models.views.get(name, ((.26, -1, 1.29), 0))
    d = Vector(direction).normalized()
    cam.rotation_euler = ((-d).to_track_quat("-Z", "Y").to_matrix() @ Matrix.Rotation(radians(-roll), 3, "Z")).to_euler()
    cam.location = d * 5
    bpy.context.view_layer.update()
    seen = [cam.matrix_world.inverted() @ (o.matrix_world @ v.co) for o in parts[:2] for v in o.data.vertices]
    low, high = (Vector((f(p.x for p in seen), f(p.y for p in seen), 0)) for f in (min, max))
    cam.location += cam.matrix_world.to_3x3() @ ((low + high) / 2)
    cam.data.ortho_scale = max(high.x - low.x, high.y - low.y) * 1.08
    for stage in (2, 1, 0) if out is None else (3, 2, 1, 0):
        for o in parts: o.hide_render = o.name not in ("Vessel", f"Stage{stage}")
        scene.render.filepath = str((out or icons) / f"{name}_{stage}.png")
        bpy.ops.render.render(write_still=True)


for path in sorted(models.glob("*.fbx")):
    if argv and path.stem not in argv: continue
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(path))
    meshes = [o for o in bpy.data.objects if o.type == "MESH"]
    if len(meshes) == 1:
        dish = meshes[0]
        dish.data.transform(dish.matrix_world)
        dish.matrix_world = Matrix.Identity(4)
        parts = split(dish)
        bpy.ops.object.select_all(action="DESELECT")
        for o in parts: o.select_set(True)
        bpy.context.view_layer.objects.active = parts[0]
        bpy.ops.export_scene.fbx(filepath=str((out or models) / path.name), use_selection=True, object_types={"MESH"}, axis_forward="-Z", axis_up="Y",
                                 bake_space_transform=True, apply_scale_options="FBX_SCALE_UNITS", mesh_smooth_type="FACE", add_leaf_bones=False, bake_anim=False)
    else: parts = [bpy.data.objects[n] for n in ("Vessel", "Stage3", "Stage2", "Stage1")]
    print("DISH", path.stem, [(o.name, sum(len(p.vertices) - 2 for p in o.data.polygons)) for o in parts])
    for m in {m for o in parts for m in o.data.materials}: meat_models.relief(m)
    shoot(path.stem, parts)
