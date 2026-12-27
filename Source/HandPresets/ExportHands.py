"""Blender 4.3+ background export. Usage: blender -b --factory-startup -P ExportHands.py -- MySkin/MySkin.fbx"""
import bpy, json, struct, sys
import numpy as np
from pathlib import Path

if not bpy.app.background:raise RuntimeError('Use Blender background mode to preserve the current scene')
source=Path(sys.argv[sys.argv.index('--')+1]).resolve()
if source.suffix.lower()!='.fbx': raise ValueError('Expected an FBX file')
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=str(source),use_image_search=False)
arm,=[o for o in bpy.context.scene.objects if o.type=='ARMATURE']
ref=json.loads(Path(__file__).with_name('Rig.json').read_text())
def head(b):return np.array((arm.matrix_world@arm.data.bones[b].head_local)[:])
for name,(parent,*point) in ref.items():
    bone=arm.data.bones.get(name)
    if not bone or (bone.parent.name if bone.parent else '')!=parent or np.linalg.norm(head(name)-point)>.0005:
        raise ValueError('Restore the original parent and rest position of '+name)
if len(arm.data.bones)!=len(ref):raise ValueError('Extra bones. Disable Add Leaf Bones.')
meshes=[o for o in bpy.context.scene.objects if o.type=='MESH']
if not meshes:raise ValueError('Add your rigged geometry first')
def unit(x):return x/np.linalg.norm(x)
def basis(axis,across):
    x=unit(axis);z=unit(np.cross(x,across));return np.stack((x,np.cross(z,x),z))
def pack(level):
    ids={};sides=[];rest=[bytearray(),bytearray()]
    for side,s in enumerate(['.L','.R']):
        wrist=head('Hand'+s)
        across=unit(head('Index.Proximal'+s)-head('Little.Proximal'+s))
        names=['Hand'+s]+[digit+'.'+part+s for digit in ['Thumb','Index','Middle','Ring','Little']
            for part in ['Metacarpal','Proximal','Intermediate','Distal']]
        for i,b in enumerate(names):
            ids[b]=(side,i)
            end='Middle.Proximal'+s if not i else names[i+1] if i%4 else b+'_end'
            direction=head(end)-head(b)
            mat=basis(direction,across)
            rest[side]+=struct.pack('<13f',*(head(b)-wrist),*mat.flatten(),np.linalg.norm(direction))
    verts=[{},{}];indices=[[],[]]
    for o in meshes:
        if o.find_armature()!=arm:raise ValueError('Bind '+o.name+' to the template armature')
        mesh=o.data
        if not mesh.uv_layers.active:raise ValueError('UV unwrap '+o.name)
        weights=[]
        for v in mesh.vertices:
            valid=[(g.weight,ids[o.vertex_groups[g.group].name]) for g in v.groups if g.weight>.00001 and o.vertex_groups[g.group].name in ids]
            if not valid:raise ValueError('Unweighted vertex in '+o.name)
            valid.sort(reverse=True)
            valid=valid[:4]
            side=valid[0][1][0]
            if any(a!=side for _,(a,_) in valid):raise ValueError('Weights cross hands')
            total=sum(w for w,_ in valid)
            weights.append((side,struct.pack('<4B4f',*([k for _,(_,k) in valid]+[0]*4)[:4],*([w/total for w,_ in valid]+[0]*4)[:4])))
        mesh.calc_loop_triangles()
        norm=o.matrix_world.to_3x3().inverted().transposed()
        uv=mesh.uv_layers.active.data
        origins=[head('Hand'+s) for s in ('.L','.R')]
        for tri in mesh.loop_triangles:
            which=None
            for j in tri.loops:
                idx=mesh.loops[j].vertex_index
                side,skin=weights[idx]
                if which is not None and which!=side:raise ValueError('Separate the two meshes')
                which=side
                p=np.array((o.matrix_world@mesh.vertices[idx].co)[:])-origins[side]
                normal=(norm@mesh.corner_normals[j].vector).normalized()
                u,v=uv[j].uv
                data=struct.pack('<6f2H',*p,*normal,*np.rint(np.clip([u,1-v],0,1)*65535).astype(int))+skin
                indices[side].append(verts[side].setdefault(data,len(verts[side])))
    for side in (0,1):
        v,t=verts[side],indices[side]
        print(level,side,len(v),'vertices',len(t)//3,'faces')
        if not 3<=len(v)<=24000 or not 3<=len(t)<=51000:raise ValueError('Maximum per hand is 24k split vertices and 17k triangles')
        yield struct.pack('<II',len(v),len(t))+rest[side]+b''.join(v)+np.array(t,'<u2').tobytes()
blob=b'OVRHAND1'+b''.join(pack('Full'))
for o in meshes:
    bpy.context.view_layer.objects.active=o
    mod=o.modifiers.new('Reduced','DECIMATE')
    mod.ratio=.44
    bpy.ops.object.modifier_move_up(modifier=mod.name)
    bpy.ops.object.modifier_apply(modifier=mod.name)
blob+=b''.join(pack('Low'))
source.with_suffix('.ovrh').write_bytes(blob)
print('Exported',source.with_suffix('.ovrh'))
