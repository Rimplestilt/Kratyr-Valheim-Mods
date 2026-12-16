import bpy, pathlib,struct
import sys, shutil
root=pathlib.Path(sys.argv[-1]).resolve()
bpy.ops.wm.read_factory_settings(use_empty=True)
for f in (root/'Unity').glob('*.fbx'):
 bpy.ops.import_scene.fbx(filepath=str(f),use_anim=False,use_image_search=False)

out=pathlib.Path(__file__).resolve().parent
names=['KT_TroughBody']+['KT_Feed_'+n for n in 'Meat RedBerry BlueBerry Root Fish Mushroom Mixed'.split()]
with (out/'Trough.meshes').open('wb') as dest:
 for name in names:
  mesh=bpy.data.objects[name].data
  mesh.calc_loop_triangles()
  assert abs(min(v.co.y for v in mesh.vertices))<.0001
  if name==names[0]:
   size=[max(v.co[i] for v in mesh.vertices)-min(v.co[i] for v in mesh.vertices) for i in range(3)]
   assert all(abs(v-ref)<.001 for v,ref in zip(size,(2.022,.557,1.022)))
  vertices={}
  indices=[]
  # FBX local space already has Y up. Mirror Z and reverse winding for Unity.
  for tri in mesh.loop_triangles:
   for idx in reversed(tri.loops):
    loop=mesh.loops[idx]
    x,y,z=mesh.vertices[loop.vertex_index].co
    a,b,c=mesh.corner_normals[idx].vector
    uv=mesh.uv_layers.active.data[idx].uv
    vertex=struct.pack('<8f',x,y,-z,a,b,-c,*uv)
    indices.append(vertices.setdefault(vertex,len(vertices)))
  print(name,len(vertices),len(indices)//3)
  dest.write(struct.pack('<HH',len(vertices),len(indices)))
  dest.writelines(vertices)
  dest.write(struct.pack('<%dH'%len(indices),*indices))
shutil.copyfile(root/'Unity/KT_Atlas.png',out/'KT_Atlas.png')
shutil.copyfile(root/'KT_Icon.png',out/'KT_Icon.png')
