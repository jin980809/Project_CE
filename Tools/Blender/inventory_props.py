"""인벤토리 소품 5종과 투명 아이콘 생성. 프로젝트 루트에서 Blender -b -P 로 실행."""
import bpy, math
from pathlib import Path
from mathutils import Vector
from math import sin, cos, pi

root = Path(__file__).resolve().parents[2] / "Assets/_Project/Features/Inventory/Art"
names = dict(stone_spear="Spear", fishing_rod="FishingRod", fish="Fish", roast_fish="RoastFish", ladder_kit="LadderKit")

def material(name, rgb):
    m = bpy.data.materials.new(name)
    m.diffuse_color = (*rgb, 1)
    m.use_nodes = True
    m.node_tree.nodes.get("Principled BSDF").inputs["Base Color"].default_value = (*rgb, 1)
    return m

def mesh(name, pts, faces, mats, ids=None):
    m = bpy.data.meshes.new(name)
    m.from_pydata(pts, [], faces)
    m.update()
    obj = bpy.data.objects.new(name, m)
    bpy.context.collection.objects.link(obj)
    for mat in mats: m.materials.append(mat)
    if ids:
        for f, i in zip(m.polygons,ids): f.material_index=i
    return obj

def rod(a,b,r,s,mat,n=10):
    a,b=Vector(a),Vector(b)
    bpy.ops.mesh.primitive_cone_add(vertices=n,radius1=r,radius2=s,depth=(b-a).length,location=(a+b)/2)
    o=bpy.context.object
    o.rotation_euler=(b-a).to_track_quat('Z','Y').to_euler()
    o.data.materials.append(mat)

def bead(p, size, mat):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=14,ring_count=8,location=p)
    o=bpy.context.object
    o.scale=size
    o.data.materials.append(mat)

def wrap(x,y,z,r,count,pitch):
    pts=[(x+r*cos(i*pi/8),y+r*sin(i*pi/8),z+i*pitch/16) for i in range(count*16+1)]
    c=bpy.data.curves.new("Lashing","CURVE")
    c.dimensions="3D"
    c.bevel_depth=pitch*.48
    c.bevel_resolution=1
    s=c.splines.new("POLY")
    s.points.add(len(pts)-1)
    for pt,co in zip(s.points,pts): pt.co=(*co,1)
    o=bpy.data.objects.new("Lashing",c)
    bpy.context.collection.objects.link(o)
    o.data.materials.append(fiber)
    bpy.ops.object.select_all(action='DESELECT')
    o.select_set(True)
    bpy.context.view_layer.objects.active=o
    bpy.ops.object.convert(target="MESH")

def spear():
    rod((0,0,-.68),(0,0,.70),.019,.016,wood)
    wrap(0,0,-.055,.020,9,.011)
    # 비대칭 윤곽과 양면 능선으로 돌촉의 면이 빛을 받게 한다.
    outline=[(-.019,.63),(-.054,.72),(-.046,.78),(-.030,.816),(.008,.91),(.037,.802),(.051,.752),(.043,.706),(.019,.63)]
    pts=[(x,0,z) for x,z in outline]+[(0,-.020,.746),(.002,.018,.757)]
    n=len(outline)
    mesh("Flint",pts,[(i,(i+1)%n,n) for i in range(n)]+[((i+1)%n,i,n+1) for i in range(n)], [slate,edge],[int(i in (1,4,7)) for i in range(n)]*2)
    wrap(0,0,.635,.024,5,.009)

def fishing():
    path=[(0,0,-.13),(0,0,.20),(.025,0,.49),(.09,0,.78),(.19,0,1.02),(.33,0,1.21),(.46,0,1.32)]
    rs=[.022,.019,.016,.013,.010,.007,.004]
    for a,b,r,s in zip(path,path[1:],rs,rs[1:]): rod(a,b,r,s,wood)
    wrap(0,0,-.09,.023,12,.012)
    pts=[path[-1],(.477,0,1.01),(.474,0,.77),(.46,0,.53),(.46,0,.41)]
    for a,b in zip(pts,pts[1:]): rod(a,b,.0025,.0025,cord,6)
    bead((.46,0,.54),(.017,.017,.033),ochre)
    hook=[(.46,0,.415),(.46,0,.397),(.469,0,.388),(.481,0,.390),(.487,0,.407)]
    for a,b in zip(hook,hook[1:]): rod(a,b,.003,.002,slate,7)

def fin(points,mat):
    n=len(points)
    pts=[(x,y+d,z) for d in [-.0015,.0015] for x,y,z in points]
    mesh("Fin",pts,[tuple(range(n)),tuple(reversed(range(n,2*n)))]+[(i,n+i,n+(i+1)%n,(i+1)%n) for i in range(n)],[mat])

def fish(cooked):
    top,side,belly,fins=(char,bronze,gold,bronze) if cooked else (teal,silver,pearl,teal)
    rings=[(-.149,.005,.014),(-.115,.012,.022),(-.068,.027,.047),(-.010,.037,.061),(.047,.035,.055),(.091,.028,.043),(.128,.017,.026),(.15,.003,.007)]
    pts=[]; faces=[]; ids=[]; n=16
    for x,w,h in rings:
        for j in range(n): pts.append((x,w*cos(2*pi*j/n),h*sin(2*pi*j/n)))
    for i in range(len(rings)-1):
        for j in range(n):
            k=i*n+j; l=i*n+(j+1)%n
            faces.append((k,l,l+n,k+n))
            v=sin(2*pi*(j+.5)/n)
            ids.append(0 if v>.57 else 2 if v<-.48 else 1)
    faces.extend([tuple(reversed(range(n))),tuple(range(len(pts)-n,len(pts)))])
    mesh("Body",pts,faces,[top,side,belly],ids+[1,1])
    fin([(-.14,0,.012),(-.193,0,.051),(-.177,0,.004),(-.196,0,-.037),(-.14,0,-.012)],fins)
    fin([(-.078,0,.040),(-.062,0,.086),(-.041,0,.080),(.016,0,.054)],fins)
    for d in (-1,1):
        fin([(.046,d*.034,.002),(.010,d*.048,-.034),(.023,d*.04,-.002)],fins)
        bead((.102,d*.023,.016),(.011,.004,.011),gold)
        bead((.104,d*.026,.016),(.006,.003,.006),char)
        for i in range(3):
            x=-.064+.033*i
            if cooked:
                rod((x,d*(.022+i*.003),.029),(x+.014,d*(.030+i*.003),-.002),.0038,.002,char,7)
            else:
                bead((x,d*(.025+i*.005),.014),(.006,.003,.003),pearl)

def ladder():
    for y,shift in ((0,0),(.074,.07)):
        for x in (-.13,.13): rod((x,y,-.34+shift),(x+.005,y,.34+shift),.019,.015,wood)
        for z in (-.235,0,.235):
            rod((-.147,y+.011,z+shift),(.153,y+.011,z+shift+.005),.015,.014,lightwood)
            for x in (-.13,.13): wrap(x,y,z+shift-.019,.022,3,.009)
    for x in (-.13,.13):
        for z in (-.18,.17):
            for k in range(3):
                rod((x-.019,0,z+k*.008),(x-.019,.074,z+k*.008),.004,.004,fiber)
                rod((x+.019,0,z+k*.008),(x+.019,.074,z+k*.008),.004,.004,fiber)

for key,label in names.items():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    wood,lightwood,fiber,cord,slate,edge,ochre,teal,silver,pearl,char,bronze,gold=[material(n,c) for n,c in [
        ("Heartwood",(.24,.105,.038)),("Sapwood",(.40,.21,.087)),("Hemp",(.59,.40,.19)),("Twine",(.22,.17,.095)),("Flint",(.19,.23,.25)),("Flake",(.32,.37,.38)),("Float",(.68,.17,.042)),("RiverTeal",(.060,.22,.22)),("SilverScale",(.32,.55,.54)),("Pearl",(.71,.78,.63)),("Ember",(.085,.042,.022)),("SmokedSkin",(.47,.205,.060)),("Amber",(.82,.49,.15))]]
    {"fish":lambda:fish(False),"roast_fish":lambda:fish(True),"stone_spear":spear,"fishing_rod":fishing,"ladder_kit":ladder}[key]()
    bpy.ops.object.select_all(action="SELECT")
    bpy.context.view_layer.objects.active=bpy.context.selected_objects[0]
    bpy.ops.object.join()
    o=bpy.context.object
    bpy.ops.object.transform_apply(location=True,rotation=True,scale=True)
    o.name=o.data.name=key
    bpy.ops.export_scene.fbx(filepath=str(root/"HeldItems/Models"/(key+".fbx")),use_selection=True,axis_forward="-Z",axis_up="Y",bake_space_transform=True,add_leaf_bones=False,bake_anim=False)
    # 아이콘에는 비스듬한 정투영과 투명 배경을 사용한다.
    sc=bpy.context.scene
    sc.render.engine="CYCLES"
    sc.cycles.samples=12
    sc.world=bpy.data.worlds.new("Sky")
    sc.world.color=(.45,.45,.45)
    verts=[v.co for v in o.data.vertices]
    center=Vector([(max(p[i] for p in verts)+min(p[i] for p in verts))*.5 for i in range(3)])
    direction=Vector((.27,-1,.26)).normalized()
    bpy.ops.object.camera_add(location=center+direction*4)
    cam=bpy.context.object
    cam.rotation_euler=(-direction).to_track_quat("-Z","Y").to_euler()
    cam.rotation_euler.rotate_axis("Z", math.radians(15 if "fish" in key and key!="fishing_rod" else -33))
    cam.data.type="ORTHO"
    q=cam.rotation_euler.to_quaternion().inverted()
    proj=[q@(v-center) for v in verts]
    cam.data.ortho_scale=max(max(v[i] for v in proj)-min(v[i] for v in proj) for i in (0,1))*1.14
    cam.location+=cam.rotation_euler.to_quaternion()@Vector([(max(v[i] for v in proj)+min(v[i] for v in proj))*.5 if i<2 else 0 for i in range(3)])
    sc.camera=cam
    for delta,power,size in [((-2,-3,4),460,3),((2,2,2),320,2)]:
        bpy.ops.object.light_add(type="AREA",location=center+Vector(delta))
        lamp=bpy.context.object
        lamp.rotation_euler=(center-lamp.location).to_track_quat("-Z","Y").to_euler()
        lamp.data.energy=power
        lamp.data.shape="DISK"
        lamp.data.size=size
    sc.render.resolution_x=sc.render.resolution_y=512
    sc.render.resolution_percentage=100
    sc.render.film_transparent=True
    sc.render.filepath=str(root/"Resources/InventoryIcons"/(label+".png"))
    bpy.ops.render.render(write_still=True)
