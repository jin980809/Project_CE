"""통나무 묶음(log_panel), 이음부 마감용 통나무 하나(log_single), 문(log_door) 모델 생성. 프로젝트 루트에서 Blender -b -P 로 실행.

통나무 굵기 하나를 1칸(1/3m)으로 보고, 묶음이 가로 3칸 × 길이 3칸 × 두께 1칸(1m × 1m × 1/3m)을 빈틈없이 채운다.
그래서 1칸씩 밀어 놓아도 옆·위 묶음과 통나무 줄이 맞는다. 축: x = 폭, y = 길이, z = 두께.
출력 폴더를 바꾸려면 -- <폴더> 를 붙인다.
"""
import bpy, random, sys
from pathlib import Path
from math import cos, sin, pi
from mathutils import Vector

args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
out = Path(args[0]) if args else Path(__file__).resolve().parents[2] / "Assets/_Project/Core/Resources/WorldProps"
CELL = 1 / 3
R = CELL / 2
LENGTH = 1.0
SIDES = 12
BEVEL = .014
# 끈이 지나는 자리(1칸 가운데가 아니라 칸 경계 가까이) 와 굵기.
ROPES = (-.27, .27)
ROPE = .011

COLORS = [("Bark 0", (.22, .093, .038)), ("Bark 1", (.30, .136, .056)), ("Bark 2", (.17, .062, .023)), ("Bark 3", (.25, .105, .040)),
          ("Exposed cedar", (.49, .27, .125)), ("Cedar growth rings", (.30, .142, .064)),
          ("Plant fiber 0", (.382, .247, .103)), ("Plant fiber 1", (.49, .346, .153)), ("Plant fiber 2", (.34, .218, .084))]
CEDAR, RING, FIBER = 4, 5, 6


def around(angle, r=R):
    """모서리를 둥글린 네모에 가까운 단면: 옆 통나무와 면으로 맞닿아 틈이 보이지 않는다."""
    c, s, n = cos(angle), sin(angle), 2 / 2.9
    # 위아래·양옆 면이 정확히 칸 경계(R)에 오게 늘린다.
    r /= cos(pi / SIDES) ** n
    return (abs(c) ** n * (1 if c > 0 else -1) * r, abs(s) ** n * (1 if s > 0 else -1) * r)


class Shape:
    def __init__(self):
        self.pts, self.faces, self.ids = [], [], []

    def ring(self, pts):
        start = len(self.pts)
        self.pts += pts
        return list(range(start, start + len(pts)))

    def bridge(self, a, b, pick):
        n = len(a)
        for i in range(n):
            j = (i + 1) % n
            self.faces.append((a[i], a[j], b[j], b[i]))
            self.ids.append(pick(i))

    def log(self, x, seed):
        rnd = random.Random(seed)
        # 면마다 껍질 색을 다르게, 길이로는 두 토막.
        barks = [[rnd.randrange(4) for _ in range(SIDES)] for _ in range(2)]
        base = rnd.randrange(4)
        turn = pi / SIDES

        def circle(y, r, dent=0):
            pts = []
            for i in range(SIDES):
                px, pz = around(turn + i * 2 * pi / SIDES, r - (rnd.random() * dent if dent else 0))
                pts.append((x + px, y, pz))
            return self.ring(pts)

        half = LENGTH / 2
        middle = rnd.uniform(-.12, .12)
        rows = [circle(-half, R - BEVEL), circle(-half + BEVEL, R), circle(middle, R, .006), circle(half - BEVEL, R), circle(half, R - BEVEL)]
        self.bridge(rows[0], rows[1], lambda i: CEDAR)
        for k in range(2):
            self.bridge(rows[1 + k], rows[2 + k], lambda i, k=k: barks[k][i] if i % 3 == 0 else base)
        self.bridge(rows[3], rows[4], lambda i: CEDAR)
        for end, y, sign in ((rows[0], -half, -1), (rows[4], half, 1)):
            # 나이테: 밝은 면 안에 어두운 가는 고리 둘.
            last = end
            for r, mat in ((.098, CEDAR), (.088, RING), (.052, CEDAR), (.042, RING)):
                ring = self.ring([(x + around(turn + i * 2 * pi / SIDES, r)[0], y, around(turn + i * 2 * pi / SIDES, r)[1]) for i in range(SIDES)])
                a, b = (last, ring) if sign > 0 else (ring, last)
                self.bridge(a, b, lambda i, mat=mat: mat)
                last = ring
            self.faces.append(tuple(last) if sign > 0 else tuple(reversed(last)))
            self.ids.append(CEDAR)

    def rope(self, y, xs, seed, size=R, angles=(150, 115, 65, 30), sides=5):
        """통나무들을 한 바퀴 감는 끈. 통나무 사이 골로 조금 내려간다."""
        rnd = random.Random(seed)
        lift = size + ROPE * .35
        path = []
        for x in xs:
            for a in angles:
                px, pz = around(a * pi / 180, lift)
                path.append((x + px, max(pz, size * .72)))
        first, last = xs[0], xs[-1]
        right = [(last + lift, size * .3), (last + lift, -size * .3)]
        left = [(first - lift, -size * .3), (first - lift, size * .3)]
        bottom = [(-px, -pz) for px, pz in path] if abs(first + last) < 1e-6 else [(first + last - px, -pz) for px, pz in path]
        path = path + right + bottom + left
        n, rings = len(path), []
        for i, (px, pz) in enumerate(path):
            ax, az = path[i - 1]
            bx, bz = path[(i + 1) % n]
            tx, tz = bx - ax, bz - az
            step = (tx * tx + tz * tz) ** .5
            nx, nz = -tz / step, tx / step
            wobble = rnd.uniform(-.004, .004)
            rings.append(self.ring([(px + nx * cos(k * 2 * pi / sides) * ROPE, y + wobble + sin(k * 2 * pi / sides) * ROPE * 1.5, pz + nz * cos(k * 2 * pi / sides) * ROPE) for k in range(sides)]))
        for i in range(n):
            self.bridge(rings[i], rings[(i + 1) % n], lambda k, i=i: FIBER + (i + k) % 3)

    def pole(self, a, b, r, seed, sides=8, bark=None):
        """a에서 b까지 곧은 둥근 막대. 끝은 모서리를 깎고 나이테 하나."""
        rnd = random.Random(seed)
        a, b = Vector(a), Vector(b)
        line = (b - a).normalized()
        u = line.cross(Vector((0, 0, 1))).normalized()
        v = line.cross(u)
        base = rnd.randrange(4) if bark is None else bark
        edge = r * .22

        def circle(at, radius, dent=0):
            pts = []
            for i in range(sides):
                t, k = (i + .5) * 2 * pi / sides, radius - rnd.random() * dent
                pts.append(tuple(at + u * cos(t) * k + v * sin(t) * k))
            return self.ring(pts)

        middle = a.lerp(b, rnd.uniform(.35, .65))
        rows = [circle(a, r - edge), circle(a + line * edge, r), circle(middle, r, r * .05), circle(b - line * edge, r), circle(b, r - edge)]
        for k in range(4):
            tones = [rnd.randrange(4) if rnd.random() < .2 else base for _ in range(sides)]
            self.bridge(rows[k], rows[k + 1], lambda i, k=k: CEDAR if k in (0, 3) else tones[i])
        for last, at in ((rows[0], a), (rows[4], b)):
            for radius, mat in ((r * .5, CEDAR), (r * .4, RING)):
                ring = circle(at, radius)
                self.bridge(last, ring, lambda i, mat=mat: mat)
                last = ring
            self.faces.append(tuple(last))
            self.ids.append(CEDAR)

    def build(self, name):
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata(self.pts, [], self.faces)
        used = sorted(set(self.ids))
        for i in used: mesh.materials.append(materials[i])
        for face, i in zip(mesh.polygons, self.ids):
            face.material_index = used.index(i)
            face.use_smooth = False
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.collection.objects.link(obj)
        bpy.ops.object.select_all(action="DESELECT")
        obj.select_set(True)
        bpy.context.view_layer.objects.active = obj
        bpy.ops.object.mode_set(mode="EDIT")
        bpy.ops.mesh.select_all(action="SELECT")
        bpy.ops.mesh.normals_make_consistent(inside=False)
        bpy.ops.object.mode_set(mode="OBJECT")
        mesh.calc_loop_triangles()
        print("MODEL", name, "tris", len(mesh.loop_triangles), "size", [round(v, 4) for v in obj.dimensions], flush=True)
        bpy.ops.export_scene.fbx(filepath=str(out / (name + ".fbx")), use_selection=True, object_types={"MESH"}, **AXES,
                                 add_leaf_bones=False, bake_anim=False)


AXES = dict(axis_forward="-Z", axis_up="Y", apply_scale_options="FBX_SCALE_UNITS")
bpy.ops.wm.read_factory_settings(use_empty=True)
materials = []
for name, rgb in COLORS:
    m = bpy.data.materials.new(name)
    m.diffuse_color = (*rgb, 1)
    m.use_nodes = True
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (*rgb, 1)
    bsdf.inputs["Roughness"].default_value = .8
    materials.append(m)

panel = Shape()
rows = (-CELL, 0, CELL)
for i, x in enumerate(rows): panel.log(x, 11 + i)
for i, y in enumerate(ROPES): panel.rope(y, rows, 31 + i)
panel.build("log_panel")

single = Shape()
single.log(0, 17)
single.build("log_single")

# 문: 1m × 2m(묶음 벽 두 단). 통나무를 누르지 않고 가는 통나무 8개를 세워 엮는다(굵기 1/8m라 문 두께도 그만큼).
# 게임에서 경첩은 Blender의 +x 변, 위쪽은 -y(Unity가 x·y를 뒤집어 들여옴).
POLES = 8
THIN = 1 / POLES / 2
door = Shape()
rnd = random.Random(5)
xs = [(i + .5) / POLES - .5 for i in range(POLES)]
for i, x in enumerate(xs):
    # 위아래 끝을 조금씩 들쭉날쭉하게. 굵기는 옆 막대와 살짝 겹쳐 틈으로 빛이 새지 않게.
    door.pole((x, -1 + rnd.uniform(.004, .022), 0), (x, 1 - rnd.uniform(.004, .022), 0), THIN + .003, 71 + i)
BRACE = .034
for side in (-1, 1):
    z = side * (THIN + BRACE * .45)
    # 가로대 둘과, 경첩 쪽 아래에서 손잡이 쪽 위로 가는 버팀목.
    for k, y in enumerate((-.68, .68)): door.pole((-.47, y, z), (.47, y, z), BRACE, 81 + k, 6, 3)
    door.pole((.41, .60, z), (-.41, -.60, z), BRACE * .85, 85, 6, 1)
    # 손잡이는 경첩 반대쪽 가운데 높이.
    grip = side * (THIN + .045)
    door.pole((-.40, -.15, grip), (-.40, .15, grip), .017, 87, 6, 4)
    for y in (-.11, .11): door.pole((-.40, y - .014, side * THIN), (-.40, y + .014, side * (THIN + .04)), .015, 88, 4, 4)
for k, y in enumerate((-.735, -.625, .625, .735)): door.rope(y, xs, 91 + k, THIN + .003, (115, 65), 4)
door.build("log_door")
