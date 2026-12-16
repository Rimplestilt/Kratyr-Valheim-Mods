"""blender --background --factory-startup --python export_tack.py -- path/to/Kratyr_Tack_v1/Unity"""
import bpy
from pathlib import Path
import shutil
import struct
import sys

source = Path(sys.argv[-1]).resolve()
destination = Path(__file__).resolve().parent


def export(name, triangles, size, stream):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(source / (name + ".fbx")), use_anim=False, use_image_search=False)
    obj, = (o for o in bpy.context.scene.objects if o.type == "MESH")
    mesh = obj.data
    mesh.calc_loop_triangles()
    assert len(mesh.loop_triangles) == triangles and len(mesh.uv_layers) == 1
    # Convert Blender world (+Y nose, Z up) to Unity (+Z nose, Y up).
    # Leave both pivots at the same authored origin.
    world = obj.matrix_world
    normals = world.to_3x3().inverted().transposed()
    assert world.to_3x3().determinant() > 0
    points = [(p.x, p.z, p.y) for p in (world @ v.co for v in mesh.vertices)]
    bounds = [(min(axis), max(axis)) for axis in zip(*points)]
    print(name, bounds, flush=True)
    assert all(abs(hi-lo-dimension) < .002 for (lo, hi), dimension in zip(bounds, size))
    if name == "KT_Saddlebags":
        assert sum(bounds[2]) < 0
    vertices = {}
    indices = []
    for triangle in mesh.loop_triangles:
        for index in reversed(triangle.loops):
            position = points[mesh.loops[index].vertex_index]
            n = (normals @ mesh.corner_normals[index].vector).normalized()
            uv = mesh.uv_layers.active.data[index].uv
            packed = struct.pack("<8f", *position, n.x, n.z, n.y, *uv)
            indices.append(vertices.setdefault(packed, len(vertices)))
    stream.write(struct.pack("<HH", len(vertices), len(indices)))
    stream.writelines(vertices)
    stream.write(struct.pack("<%dH" % len(indices), *indices))


with (destination / "Tack.meshes").open("wb") as stream:
    export("KT_MakeshiftSaddle", 1464, (.695, .585, .770), stream)
    export("KT_Saddlebags", 1192, (1.024, .396, .382), stream)
for texture in ("KT_Hide.png", "KT_MakeshiftSaddle_Icon.png", "KT_Saddlebags_Icon.png"):
    shutil.copyfile(source / texture, destination / texture)
