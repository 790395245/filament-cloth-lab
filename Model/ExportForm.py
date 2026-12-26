"""Filament / Blender 5.3. Run on Filament.blend. Keep vertex order and topology.
Export is non-destructive. The optional path after -- replaces Model/Export.
"""
import sys
from pathlib import Path
import struct
import bpy
import numpy as np

if not bpy.data.filepath:
    raise RuntimeError("Open the supplied Filament.blend before running the exporter.")
root = Path(bpy.data.filepath).resolve().parent
resources = root.parent / "Filament/Assets/Filament/Resources"
dest = root / "Export"
if "--" in sys.argv and len(sys.argv) > sys.argv.index("--") + 1:
    dest = Path(sys.argv[sys.argv.index("--") + 1]).resolve()
if dest.resolve() in (resources, root, root.parent):
    raise ValueError("Use a separate export directory.")
objects = {o.name.split(" ")[0]: o for o in bpy.data.objects if o.get("source_mesh")}
if set(objects) != {"Skin", "Silk", "Satin"}:
    raise ValueError("Missing a source mesh. Keep the Skin, Silk and Satin names and source_mesh properties.")

def read_array(name, key, n):
    ob = objects[name]
    if ob.mode == 'EDIT':
        ob.update_from_editmode()
    me = ob.data
    me.update()
    if len(me.vertices) != n:
        raise ValueError(name + " vertex count changed. Sculpt or move vertices without remeshing.")
    xyz = np.empty(3*n, dtype=np.float32)
    me.vertices.foreach_get(key, xyz)
    arr = xyz.reshape(-1,3)[:,(0,2,1)].copy()
    arr[:,2] *= -1
    if not np.isfinite(arr).all():
        raise ValueError("Invalid coordinates in " + name)
    return arr

source = {name: (resources / (name+'.bytes')).read_bytes() for name in ("Form","Atelier")}
form, body = bytearray(source["Form"]), bytearray(source["Atelier"])
magic,c,r,_ = struct.unpack_from("<4i",form)
if magic != 0x324d4c46 or (c,r) != (96,241):
    raise ValueError("This exporter needs the supplied Form.bytes")
a = np.frombuffer(form, dtype="<f4", offset=16+4*r).reshape(r,c,7)
shell = read_array("Silk","co",c*r).reshape(r,c,3)
base = a[:,:,:3]
nrm = a[:,:,3:6]
offset = a[:,:,6:7]
# Keep the calibrated rest normals on an untouched shell. For new edits,
# recover the underlying contact surface without baking fold height twice.
err = np.linalg.norm(shell - base - nrm*offset, axis=2)
if err.max() > .0000003:
    base[:] = shell - nrm * offset
    ref = np.cross(np.roll(base,-1,axis=1)-np.roll(base,1,axis=1), np.gradient(base,axis=0))
    length = np.linalg.norm(ref,axis=2,keepdims=True)
    ref /= np.maximum(1e-12, length)
    valid = (np.sum(ref*nrm,axis=2) > .44)
    valid[-1] = False
    nrm[valid] = ref[valid]
    base[:] = shell - nrm * offset
    distances = np.linalg.norm(base[1:]-base[:-1],axis=2).mean(axis=1)
    np.frombuffer(form, dtype="<f4", offset=16, count=r)[1:] = np.cumsum(distances)
cursor=0
for name in ["Skin", "Satin"]:
    count,indices = struct.unpack_from("<2i",body,cursor)
    cursor += 8
    mesh = np.frombuffer(body, dtype="<f4",offset=cursor,count=count*8).reshape(count,8)
    positions = read_array(name,"co",count)
    if np.max(np.abs(mesh[:,:3]-positions)) > .0000003:
        mesh[:,:3] = positions
        mesh[:,3:6] = read_array(name,"normal",count)
    cursor += count*32 + 4*indices
if cursor != len(body):
    raise ValueError("Invalid Atelier.bytes")
dest.mkdir(parents=True,exist_ok=True)
(dest/"Form.bytes").write_bytes(form)
(dest/"Atelier.bytes").write_bytes(body)
print("Filament export", dest, "max change in mm", round(float(err.max())*1000,4))
