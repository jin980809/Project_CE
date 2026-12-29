"""모닥불 창에 놓는 프라이팬 그림(Station/Pan.png) 생성. 프로젝트 루트에서 Blender -b -P 로 실행. 출력 폴더를 바꾸려면 -- <폴더> 를 붙인다.

냄비 그림(souvenirs.py)과 보는 방향·크기·테두리가 같다. 손잡이는 창의 걸이 기둥에 가리지 않게 앞쪽 오른쪽으로 비스듬히 둔다.
"""
import bpy, math, sys
import numpy as np
from pathlib import Path
from mathutils import Matrix, Vector

args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
root = Path(__file__).resolve().parents[2] / "Assets/_Project"
out = (Path(args[0]) if args else root / "Shared/Resources/Shared/UI/Ingame/Station") / "Pan.png"
SIZE, EDGE = 512, 5

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=str(root / "Core/Resources/WorldProps/frying_pan.fbx"))
for o in list(bpy.data.objects):
    if o.parent is None: o.matrix_world = Matrix.Rotation(math.radians(-38), 4, "Z") @ o.matrix_world

scene = bpy.context.scene
for engine in ("BLENDER_EEVEE", "BLENDER_EEVEE_NEXT"):
    try:
        scene.render.engine = engine
        break
    except TypeError: pass
scene.render.film_transparent = True
scene.view_settings.view_transform = "Standard"
scene.world = bpy.data.worlds.new("World")
scene.world.use_nodes = True
next(n for n in scene.world.node_tree.nodes if n.type == "BACKGROUND").inputs["Color"].default_value = (.55, .5, .46, 1)
for energy, direction in ((3.2, (-.5, -.6, 1)), (1.4, (.8, -.4, .5))):
    light = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN"))
    light.data.energy = energy
    light.rotation_euler = Vector(direction).to_track_quat("Z", "Y").to_euler()
    scene.collection.objects.link(light)
cam = bpy.data.objects.new("Camera", bpy.data.cameras.new("Camera"))
scene.collection.objects.link(cam)
scene.camera = cam
d = Vector((0, -1, .48)).normalized()
cam.location = Vector((.062, 0, .03)) + d * 5
cam.rotation_euler = d.to_track_quat("Z", "Y").to_euler()
cam.data.type = "ORTHO"
cam.data.ortho_scale = .47
scene.render.resolution_x = scene.render.resolution_y = SIZE
scene.render.filepath = str(out)
bpy.ops.render.render(write_still=True)

# 냄비 그림과 같은 어두운 테두리.
img = bpy.data.images.load(str(out))
px = np.array(img.pixels[:], dtype=np.float32).reshape(SIZE, SIZE, 4)
alpha = np.pad(px[..., 3], EDGE)
grown = np.zeros_like(alpha)
for dy in range(-EDGE, EDGE + 1):
    for dx in range(-EDGE, EDGE + 1):
        if dx * dx + dy * dy <= EDGE * EDGE: grown = np.maximum(grown, np.roll(alpha, (dy, dx), (0, 1)))
grown = grown[EDGE:-EDGE, EDGE:-EDGE]
a = px[..., 3:4]
full = np.maximum(a, grown[..., None])
line = np.array((.09, .05, .03), np.float32)
px[..., :3] = np.where(full > 0, (px[..., :3] * a + line * (full - a)) / np.maximum(full, 1e-4), 0)
px[..., 3:4] = full
img.pixels = px.ravel().tolist()
img.filepath_raw = str(out)
img.file_format = "PNG"
img.save()
