"""Blender 5.2, run from project root with -b -P Tools/export-ashen-regent.py.
Build a single skinned draw from the original Colossus and rigid, bone-weighted regalia.
Coordinates are Blender world metres at bind. Front is -Y. Originals stay untouched.
"""
from math import cos, sin, pi, radians
from pathlib import Path
import bpy
import bmesh
import numpy as np
from mathutils import Vector

root = Path("Assets/Characters/Boss").resolve()
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=str(root / "Models/ColossusBoss.fbx"))
body = next(o for o in bpy.context.scene.objects if o.type == "MESH")
rig = body.find_armature()

# Reserve the top 1/16 of the atlas for enamel, trim and fabric.
colors = ["151424","303245","515569","8a492a","c1843e","f0ba61","ffe2a1","ff6722",
          "ffe68d","450f21","841932","be3440"]
src = bpy.data.images.load(str(root / "Textures/BossBaseColor.jpg"))
n = min(2048,src.size[0])
h = n*15//16
src.scale(n,h)
pixels = np.ones((n,n,4), np.float32)
src.pixels.foreach_get(pixels[:h].reshape(-1))
rgb = pixels[:h,:,:3]
ember = np.clip((rgb[:,:,0]-rgb[:,:,1])*6,0,1)
rgb *= [.57,.66,.85]
rgb += ember[:,:,None] * [1,.16,.012]
for i,c in enumerate(colors):
    pixels[h:,i*n//len(colors):(i+1)*n//len(colors),:3] = (np.array(list(bytes.fromhex(c)))/255)**2.2
atlas = bpy.data.images.new("Regent",n,n,alpha=False)
atlas.pixels.foreach_set(pixels.reshape(-1))
atlas.filepath_raw = str(root / "Textures/AshenRegent.png")
atlas.file_format = "PNG"
atlas.save()
uv = body.data.uv_layers.active
for loop in uv.data:
    loop.uv.y = (2 + (h-4)*loop.uv.y)/n

verts, faces, paint, weights = [], [], [], {}
def solid(bone, rings, bands):
    """Loft a series of closed, equal-sized contours with contrasting bevel bands."""
    base = len(verts)
    k = len(rings[0])
    for ring in rings:
        assert len(ring)==k
        verts.extend(ring)
    weights.setdefault(bone,[]).extend(range(base,len(verts)))
    faces.append(tuple(range(base,base+k)))
    paint.append(bands[0])
    for j,col in enumerate(bands):
        for i in range(k):
            a,b = base+j*k+i, base+j*k+(i+1)%k
            faces.append((a,b,b+k,a+k))
            paint.append(col if isinstance(col,int) else col[i%len(col)])
    faces.append(tuple(range(len(verts)-k,len(verts))))
    paint.append(bands[-1] if isinstance(bands[-1],int) else bands[-1][0])

def tube(bone, path, bands, k=8, axis=(0,1,0)):
    pts = [Vector(p[:3]) for p in path]
    rings=[]
    for i,(p,entry) in enumerate(zip(pts,path)):
        d = (pts[min(i+1,len(pts)-1)]-pts[max(i-1,0)]).normalized()
        a = d.cross(Vector(axis)).normalized()
        b = a.cross(d)
        rings.append([p+entry[3]*(cos(2*pi*j/k)*a+sin(2*pi*j/k)*b) for j in range(k)])
    solid(bone,rings,bands)

def gem(bone,x,y,z,w,h,depth,mat=7):
    solid(bone,[[(x+w*s,y+d,z),(x,y+d,z+h*s),(x-w*s,y+d,z),(x,y+d,z-h*s)]
                for d,s in [(0,1),(-.018,1),(-.03,.74),(-depth,.07)]],[3,5,mat])

# Split eclipse crest, carried by the upper back. Narrow gaps and rays read in silhouette.
for side in (-1,1):
    for lo,hi in [(6,45),(49,88),(93,141)]:
        for r,width,c in [(.644,.035,4),(.58,.012,5)]:
            path=[(side*r*sin(t),.294,2.18+r*cos(t),width)
                  for t in np.linspace(radians(lo),radians(hi),12)]
            tube("Spine2",path,[c]*11,6)
    for i in range(7):
        t=radians(11+13*i)
        tube("Spine2",[(side*r*sin(t),.294,2.18+r*cos(t),w)
             for r,w in [(.59,.012),(.647,.048),(.82-.033*(i%3),.003)]],[4,5],4)
gem("Spine2",0,.29,2.826,.065,.156,.054,8)

# Closed bascinet, gilt brow and paired swept horns.
solid("Head", [[(w*sin(t),y-d*cos(t),z-dip*max(0,cos(t))**4)
                for t in np.arange(12)*pi/6]
               for z,w,d,y,dip in [(2.09,.111,.174,-.093,.074),(2.23,.193,.31,-.051,.04),
                (2.265,.197,.313,-.051,.04),(2.29,.213,.324,-.05,.04),
                (2.326,.214,.317,-.05,.04),(2.45,.155,.217,-.032,0),(2.508,.043,.09,-.035,0)]],
      [1,8,0,5,(2,1,1,1,1,2),4])
gem("Head",0,-.382,2.302,.039,.106,.044,7)
for s in (-1,1):
    tube("Head",[(s*x,y,z,r) for x,y,z,r in [(.128,-.108,2.32,.082),(.208,-.114,2.373,.098),
         (.244,-.116,2.401,.084),(.32,-.128,2.5,.056),(.352,-.151,2.585,.043),
         (.353,-.175,2.61,.04),(.326,-.235,2.76,.002)]],[3,5,1,2,5,4],7)
    arm = ("Left" if s>0 else "Right")+"Arm"
    # Two interleaved shells with dark recesses and chased rims.
    for j in range(2):
        solid(arm,[[(s*(.68+.115*j+w*sin(t)), -d*cos(t), z-.115*j+.075*sin(t)-.072*cos(t)**6)
                    for t in np.arange(12)*pi/6]
                   for z,w,d in [(1.998,.34,.367),(2.025,.37,.39),(2.06,.37,.39),
                                 (2.20,.298,.308),(2.234,.238,.23),(2.271,.11,.133)]],
              [0,5,(1,2,1,1,1,2),4,1])
    gem(arm,s*.78,-.401,2.004,.062,.092,.045,7)
    for j in range(3):
        y=(j-1)*.16
        tube(arm,[(s*x,y,z-.074*abs(j-1),r) for x,z,r in
             [(.794,2.127,.10),(.86,2.207,.098),(.902,2.24,.077),(1.08,2.432,.002)]],[3,5,1],5)
    fore = ("Left" if s>0 else "Right")+"ForeArm"
    tube(fore,[(s*.991,y,z,r) for y,z,r in [(-.24,.926,.211),(-.225,.95,.236),
         (-.205,.98,.241),(-.174,1.036,.241),(-.156,1.064,.245),(-.14,1.09,.214)]],
         [3,5,1,4,3],12,axis=(1,0,0))
    # Ragged, folded hip streamers with contrasting woven border.
    for j in range(3):
        x=.098+.13*j
        end=[.49,.63,.755][j] + (.08 if s<0 else 0)
        rings=[]
        for t in [0,.13,.19,.74,.80,1]:
            z=1.4+(end-1.4)*t
            y=-.307-.15*t-.034*sin(t*pi)
            w=.082*(1-.22*t)
            rings.append([(s*(x+.09*t+dx*w),y+dy,z+dz*t*t)
                          for dx,dy,dz in [(-1,0,.10),(0,-.039,-.036),(1,0,.035),(0,.019,0)]])
        solid("Hips",rings,[9,4,(10,11),4,9])
    # Anchor the chain where it meets the collar, including between raised bosses.
    tube("Spine2",[(s*(.10+.472*t),-.493+.17*t*t,1.855+.24*t*t,.016)
                  for t in np.linspace(0,1,8)], [4]*7,6)
    for i in range(8):
        t=i/7
        r=.029+.005*(i%2)
        x=s*(.10+.472*t)
        y=-.493+.17*t*t
        z=1.855+.24*t*t
        tube("Spine2",[(x,y,z-r,.013),(x,y,z,r),(x,y,z+r,.01)],[4,5],6)

solid("Hips", [[(w*sin(t),-d*cos(t),z-.045*cos(t)**4) for t in np.arange(16)*pi/8]
               for z,w,d in [(1.282,.44,.34),(1.3,.472,.372),(1.326,.474,.378),
                             (1.408,.46,.37),(1.43,.45,.365),(1.445,.417,.33)]],
      [3,4,9,4,3])
gem("Spine2",0,-.478,1.844,.174,.242,.112,1)
gem("Spine2",0,-.572,1.844,.094,.158,.052,7)
gem("Spine2",0,-.617,1.844,.041,.089,.032,8)
gem("Hips",0,-.354,1.30,.117,.122,.065,1)

mesh=bpy.data.meshes.new("Regalia")
mesh.from_pydata(verts,[],faces)
tex=mesh.uv_layers.new(name=uv.name)
for poly,i in zip(mesh.polygons,paint):
    for idx in poly.loop_indices:
        tex.data[idx].uv=((i+.5)/len(colors),.97)
bm=bmesh.new()
bm.from_mesh(mesh)
bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
assert all(e.is_manifold for e in bm.edges)
bm.to_mesh(mesh)
bm.free()
armor=bpy.data.objects.new("Regalia",mesh)
bpy.context.collection.objects.link(armor)
for name,ids in weights.items():
    assert name in rig.data.bones
    armor.vertex_groups.new(name=name).add(ids,1,"REPLACE")
bpy.ops.object.select_all(action="DESELECT")
body.select_set(True)
armor.select_set(True)
bpy.context.view_layer.objects.active=body
bpy.ops.object.join()
body.data.materials.clear()
print("Regent:",len(body.data.vertices),"vertices",len(rig.data.bones),"bones")
bpy.ops.export_scene.fbx(filepath=str(root/"Models/AshenRegent.fbx"),apply_scale_options="FBX_SCALE_ALL",
    object_types={"ARMATURE","MESH"},use_mesh_modifiers=False,mesh_smooth_type="FACE",
    add_leaf_bones=False,bake_anim=False,axis_forward="-Z",axis_up="Y")
