"""멧돼지(FieldBoar) 모델: 도형을 이어 붙인 저폴리 몸체 + 뼈 + 제자리 애니메이션 4개(Idle, Walk, Gallop, Paw).
쥐(forest_rat.py)와 같은 축과 FBX 설정: 머리는 Blender -Y(Unity +Z), 위는 +Z(Unity +Y), 미터 단위.
실행: blender -b -P field_boar.py -- <출력 폴더>   (또는 pip bpy: python field_boar.py -- <출력 폴더>)"""
import bpy, sys, math
import numpy as np
from mathutils import Vector, Quaternion
from pathlib import Path

out = Path(sys.argv[sys.argv.index('--') + 1])
bpy.ops.wm.read_factory_settings(use_empty=True)

COAT = (.24, .18, .13); DARK = (.13, .10, .08); BELLY = (.31, .25, .19); SNOUT = (.45, .33, .30)
TUSK = (.93, .89, .77); HOOF = (.06, .05, .04); EYE = (.02, .02, .02); MANE = (.10, .08, .06)

# ---- 뼈: 이름, 머리, 꼬리, 부모 (Body는 엉덩이→어깨, 쥐와 같은 방향)
BONES = [('Body', (0, .36, .60), (0, -.26, .64), None),
         ('Neck', (0, -.26, .64), (0, -.44, .60), 'Body'),
         ('Head', (0, -.44, .60), (0, -.86, .44), 'Neck'),
         ('Tail', (0, .42, .62), (0, .50, .42), 'Body')]
for side, s in (('L', 1), ('R', -1)):
    x = .12 * s
    BONES += [('ForeUpper' + side, (x, -.24, .56), (x, -.21, .32), 'Body'),
              ('ForeLower' + side, (x, -.21, .32), (x, -.24, .09), 'ForeUpper' + side),
              ('ForeFoot' + side, (x, -.24, .09), (x, -.29, 0), 'ForeLower' + side),
              ('HindUpper' + side, (x, .30, .58), (x, .20, .36), 'Body'),
              ('HindLower' + side, (x, .20, .36), (x, .31, .12), 'HindUpper' + side),
              ('HindFoot' + side, (x, .31, .12), (x, .27, 0), 'HindLower' + side)]
SEG = {n: (np.array(h, float), np.array(t, float)) for n, h, t, _ in BONES}

verts, faces, colors, cands = [], [], [], []

def add(vs, fs, color, bones):
    base = len(verts)
    verts.extend(map(tuple, vs))
    faces.extend([tuple(base + i for i in f) for f in fs])
    colors.extend([color] * len(fs))
    cands.extend([bones] * len(vs))

def ellipsoid(c, r, color, bones, segs=16, rings=10):
    vs = [(c[0], c[1], c[2] - r[2])]
    for i in range(1, rings):
        th = math.pi * i / rings
        for j in range(segs):
            ph = 2 * math.pi * j / segs
            vs.append((c[0] + r[0] * math.sin(th) * math.cos(ph), c[1] + r[1] * math.sin(th) * math.sin(ph), c[2] - r[2] * math.cos(th)))
    vs.append((c[0], c[1], c[2] + r[2]))
    top = len(vs) - 1
    fs = [(0, 1 + (j + 1) % segs, 1 + j) for j in range(segs)]
    for i in range(rings - 2):
        a, b = 1 + i * segs, 1 + (i + 1) * segs
        fs += [(a + j, a + (j + 1) % segs, b + (j + 1) % segs, b + j) for j in range(segs)]
    a = 1 + (rings - 2) * segs
    fs += [(a + j, a + (j + 1) % segs, top) for j in range(segs)]
    add(vs, fs, color, bones)

def frame(p0, p1):
    d = np.array(p1, float) - np.array(p0, float)
    d /= np.linalg.norm(d)
    u = np.cross(d, (1, 0, 0) if abs(d[0]) < .9 else (0, 1, 0)); u /= np.linalg.norm(u)
    return d, u, np.cross(d, u)

def tube(p0, p1, r0, r1, color, bones, segs=10, rings=4, squash=1.0):
    d, u, v = frame(p0, p1)
    p0 = np.array(p0, float); p1 = np.array(p1, float)
    vs = [tuple(p0)]
    for i in range(rings + 1):
        t = i / rings; c = p0 + (p1 - p0) * t; r = r0 + (r1 - r0) * t
        for j in range(segs):
            a = 2 * math.pi * j / segs
            vs.append(tuple(c + r * (math.cos(a) * u + squash * math.sin(a) * v)))
    vs.append(tuple(p1))
    fs = [(0, 1 + (j + 1) % segs, 1 + j) for j in range(segs)]
    for i in range(rings):
        a, b = 1 + i * segs, 1 + (i + 1) * segs
        fs += [(a + j, a + (j + 1) % segs, b + (j + 1) % segs, b + j) for j in range(segs)]
    a = 1 + rings * segs; top = len(vs) - 1
    fs += [(a + j, a + (j + 1) % segs, top) for j in range(segs)]
    add(vs, fs, color, bones)

def cone(base, tip, r, color, bones, segs=8, squash=1.0):
    d, u, v = frame(base, tip)
    base = np.array(base, float)
    vs = [tuple(base)] + [tuple(base + r * (math.cos(2 * math.pi * j / segs) * u + squash * math.sin(2 * math.pi * j / segs) * v)) for j in range(segs)] + [tuple(tip)]
    fs = [(0, 1 + (j + 1) % segs, 1 + j) for j in range(segs)] + [(1 + j, 1 + (j + 1) % segs, segs + 1) for j in range(segs)]
    add(vs, fs, color, bones)

# ---- 몸통
ellipsoid((0, .06, .62), (.22, .46, .23), COAT, ['Body', 'Neck', 'Tail'], 20, 12)
ellipsoid((0, -.17, .67), (.24, .26, .25), COAT, ['Body', 'Neck'], 18, 12)
ellipsoid((0, .30, .61), (.20, .19, .21), COAT, ['Body', 'Tail'])
ellipsoid((0, .02, .48), (.18, .36, .12), BELLY, ['Body'])
ellipsoid((0, -.40, .61), (.19, .16, .19), COAT, ['Neck', 'Body', 'Head'])
# ---- 머리
ellipsoid((0, -.56, .57), (.15, .20, .16), COAT, ['Head', 'Neck'])
tube((0, -.60, .53), (0, -.86, .455), .11, .065, COAT, ['Head'], 12)
tube((0, -.855, .455), (0, -.893, .45), .072, .07, SNOUT, ['Head'], 12, 1, squash=.85)
ellipsoid((0, -.66, .46), (.09, .17, .065), DARK, ['Head'])
for s in (1, -1):
    ellipsoid((s * .026, -.894, .452), (.012, .006, .016), EYE, ['Head'], 8, 5)
    cone((s * .062, -.775, .43), (s * .105, -.80, .535), .018, TUSK, ['Head'], 6)
    cone((s * .085, -.47, .70), (s * .14, -.42, .83), .045, DARK, ['Head'], 8, squash=.45)
    ellipsoid((s * .112, -.60, .615), (.014, .02, .018), EYE, ['Head'], 8, 5)
# ---- 등갈기: 등 꼭대기를 따라 가시 다발
def ridge(y):
    best = .0
    for c, r in (((0, .06, .62), (.22, .46, .23)), ((0, -.17, .67), (.24, .26, .25)), ((0, -.40, .61), (.19, .16, .19)), ((0, .30, .61), (.20, .19, .21))):
        k = 1 - ((y - c[1]) / r[1]) ** 2
        if k > 0: best = max(best, c[2] + r[2] * math.sqrt(k))
    return best
for i, y in enumerate(np.linspace(-.46, .22, 15)):
    z = ridge(y) - .02
    h = .09 if -.3 < y < -.05 else .06
    cone((0, y, z), (0, y + .05, z + h), .035, MANE, ['Body', 'Neck'], 6, squash=.6)
# ---- 다리 (어깨·허벅지 덩어리 + 마디 관)
for side, s in (('L', 1), ('R', -1)):
    x = .12 * s
    ellipsoid((x * .92, -.22, .50), (.09, .12, .15), COAT, ['ForeUpper' + side, 'Body'])
    ellipsoid((x * .92, .27, .49), (.10, .15, .17), COAT, ['HindUpper' + side, 'Body'])
    for part, r0, r1, col in (('ForeUpper', .07, .048, COAT), ('ForeLower', .045, .034, DARK), ('ForeFoot', .034, .03, DARK),
                              ('HindUpper', .075, .052, COAT), ('HindLower', .048, .034, DARK), ('HindFoot', .034, .03, DARK)):
        n = part + side
        parent = next(b[3] for b in BONES if b[0] == n)
        child = [b[0] for b in BONES if b[3] == n]
        h, t = SEG[n]
        tube(h, t, r0, r1, col, [n, parent] + child, 10, 4)
    tube((x, -.285, .05), (x, -.30, 0), .037, .045, HOOF, ['ForeFoot' + side], 8, 1)
    tube((x, .275, .05), (x, .265, 0), .037, .045, HOOF, ['HindFoot' + side], 8, 1)
# ---- 꼬리
tube(SEG['Tail'][0], SEG['Tail'][1], .022, .012, COAT, ['Tail', 'Body'], 8, 3)
ellipsoid(tuple(SEG['Tail'][1] + (0, .005, -.02)), (.025, .02, .04), MANE, ['Tail'], 8, 5)

# ---- 메시와 색
mesh = bpy.data.meshes.new('Boar')
mesh.from_pydata(verts, [], faces)
mesh.update()
layer = mesh.color_attributes.new(name='GameColor', type='BYTE_COLOR', domain='CORNER')
for p in mesh.polygons:
    for li in p.loop_indices: layer.data[li].color = (*colors[p.index], 1)
mesh.materials.append(bpy.data.materials.new('Boar coat'))
for p in mesh.polygons: p.use_smooth = True
body = bpy.data.objects.new('BoarBody', mesh)
bpy.context.collection.objects.link(body)

# ---- 뼈대
skeleton = bpy.data.armatures.new('Boar rig')
arm = bpy.data.objects.new('BoarRig', skeleton)
bpy.context.collection.objects.link(arm)
bpy.context.view_layer.objects.active = arm
arm.select_set(True)
bpy.ops.object.mode_set(mode='EDIT')
for n, h, t, p in BONES:
    b = skeleton.edit_bones.new(n); b.head = h; b.tail = t
    if p: b.parent = skeleton.edit_bones[p]; b.use_connect = tuple(skeleton.edit_bones[p].tail) == tuple(h)
bpy.ops.object.mode_set(mode='OBJECT')

# ---- 가중치: 도형마다 정해 둔 뼈 후보 중 가까운 뼈일수록 크게 (거리 4제곱 반비례)
groups = {n: body.vertex_groups.new(name=n) for n, *_ in BONES}
def seg_dist(p, a, b):
    ab = b - a; t = np.clip(np.dot(p - a, ab) / np.dot(ab, ab), 0, 1)
    return np.linalg.norm(p - (a + ab * t))
for i, (v, cs) in enumerate(zip(verts, cands)):
    p = np.array(v)
    ws = {n: 1 / (seg_dist(p, *SEG[n]) ** 4 + 1e-6) for n in cs}
    top = sorted(ws.items(), key=lambda kv: -kv[1])[:3]
    total = sum(w for _, w in top)
    for n, w in top:
        if w / total > .02: groups[n].add([i], w / total, 'REPLACE')
body.parent = arm
mod = body.modifiers.new('Skin', 'ARMATURE'); mod.object = arm

# ---- 애니메이션: 모두 제자리. Walk/Gallop은 한 주기 = 한 걸음 주기(FieldMotion이 위상 0..1로 맞춤)
arm.animation_data_create()
def pose(name, ax, deg, frame):
    b = arm.pose.bones[name]; b.rotation_mode = 'QUATERNION'
    axis = b.bone.matrix_local.to_quaternion().inverted() @ Vector(ax)
    b.rotation_quaternion = Quaternion(axis, math.radians(deg))
    b.keyframe_insert('rotation_quaternion', frame=frame)
def lift(b, l): b.location = (0, 0, 0)
LEGS = [(s, side) for side, s in (('L', 1), ('R', -1))]
def legs(frame, t, phases, swing, bend, fore_bend=None):
    for key, ph in phases.items():
        a = t + ph * 2 * math.pi
        up = max(0, -math.sin(a))  # 앞으로 나가는 동안 발을 든다
        fore = key.startswith('Fore')
        pose(key[:-1].replace('Fore', 'ForeUpper').replace('Hind', 'HindUpper') + key[-1], (1, 0, 0), swing * math.cos(a), frame)
        if fore:
            pose('ForeLower' + key[-1], (1, 0, 0), (fore_bend or bend) * up, frame)
            pose('ForeFoot' + key[-1], (1, 0, 0), .8 * (fore_bend or bend) * up, frame)
        else:
            pose('HindLower' + key[-1], (1, 0, 0), -bend * up, frame)
            pose('HindFoot' + key[-1], (1, 0, 0), .6 * bend * up, frame)

def clip(name, period, fn):
    act = bpy.data.actions.new(name); act.use_fake_user = True
    arm.animation_data.action = act
    for frame in range(1, period + 2):
        fn(frame, (frame - 1) * 2 * math.pi / period, (frame - 1) / period)

def idle(f, t, u):
    pose('Body', (1, 0, 0), .8 * math.sin(t), f)
    pose('Neck', (1, 0, 0), 4 + 3 * math.sin(t), f)
    pose('Head', (1, 0, 0), 6 * math.sin(2 * t) ** 2, f)
    pose('Tail', (0, 0, 1), 18 * math.sin(3 * t), f)
    legs(f, 0, {'ForeL': .25, 'ForeR': .25, 'HindL': .25, 'HindR': .25}, 0, 0)
clip('Idle', 60, idle)

def walk(f, t, u):
    pose('Body', (0, 0, 1), 2 * math.sin(t), f)
    pose('Neck', (1, 0, 0), 3 + 2 * math.sin(2 * t), f)
    pose('Head', (1, 0, 0), 2 * math.sin(2 * t + 1), f)
    pose('Tail', (0, 0, 1), 12 * math.sin(t), f)
    legs(f, t, {'HindL': 0, 'ForeL': .25, 'HindR': .5, 'ForeR': .75}, 18, 30)
clip('Walk', 32, walk)

def gallop(f, t, u):
    pose('Body', (1, 0, 0), 4 * math.sin(t), f)
    pose('Neck', (1, 0, 0), 10 - 6 * math.sin(t + .6), f)
    pose('Head', (1, 0, 0), 6, f)
    pose('Tail', (1, 0, 0), -25 + 8 * math.sin(t), f)
    legs(f, t, {'HindL': 0, 'HindR': .1, 'ForeL': .5, 'ForeR': .6}, 34, 55, 70)
clip('Gallop', 16, gallop)

def paw(f, t, u):
    # 머리를 숙이고 오른 앞발로 땅을 두 번 긁는다. 경계(0.8초) 동안 한 번 재생.
    low = math.sin(math.pi * min(1, u * 2.2)) if u < .45 else 1
    pose('Body', (1, 0, 0), 4 * low, f)
    pose('Neck', (1, 0, 0), 22 * low, f)
    pose('Head', (1, 0, 0), 12 * low, f)
    pose('Tail', (0, 0, 1), 25 * math.sin(6 * t), f)
    scrape = math.sin(2 * t) if u > .1 else 0
    pose('ForeUpperR', (1, 0, 0), -20 * max(0, -scrape) + 25 * max(0, scrape), f)
    pose('ForeLowerR', (1, 0, 0), 45 * max(0, -scrape), f)
    pose('ForeFootR', (1, 0, 0), 30 * max(0, -scrape), f)
    for n in ('ForeUpperL', 'ForeLowerL', 'ForeFootL', 'HindUpperL', 'HindLowerL', 'HindFootL', 'HindUpperR', 'HindLowerR', 'HindFootR'):
        pose(n, (1, 0, 0), 0, f)
clip('Paw', 24, paw)

arm.animation_data.action = None
out.mkdir(parents=True, exist_ok=True)
bpy.ops.object.select_all(action='DESELECT'); arm.select_set(True); body.select_set(True)
bpy.ops.export_scene.fbx(filepath=str(out / 'FieldBoar.fbx'), use_selection=True, axis_forward='-Z', axis_up='Y',
                         add_leaf_bones=False, bake_anim=True, bake_anim_use_nla_strips=False, bake_anim_use_all_actions=True,
                         bake_anim_simplify_factor=0, colors_type='SRGB')
bpy.ops.wm.save_as_mainfile(filepath=str(out / 'FieldBoar.blend'))
print('BOAR bones', len(skeleton.bones), 'tris', sum(len(p.vertices) - 2 for p in mesh.polygons), flush=True)
