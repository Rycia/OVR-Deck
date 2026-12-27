"""Run with bpy 4.3 and numpy after --offline --models --paint-source.
Geometry is in metres. Pack each solid's caps and perimeter separately.
"""
from pathlib import Path
import numpy as np, bpy, math, sys
src=Path(__file__).resolve().parent
stage=src.parents[1]/'.build-work/stage'
out=src/'SkinPresets'
out.mkdir(exist_ok=True)
ranges=[(int(a),b) for a,b in (l.split() for l in (stage/'Parts.txt').read_text().splitlines())]
offset=0
parts={}
display_start={}
ao_only='--ao-only' in sys.argv
for level in ['Full','Low']:
    for name in ['Deck A','Mixer','Deck B','Table']:
        data=np.fromfile(stage/'Models'/name/(level+'.mesh'),dtype=[('p','3f'),('id','u4'),('n','3f')]+[('uv','u4')])
        if name in ['Deck A','Mixer']:
            module=name.split()[0]
            group=parts[module,level]=[]
            for (a,shape),(b,_) in zip(ranges,ranges[1:]):
                if not offset<=a<offset+len(data): continue
                x=data[a-offset:b-offset]
                if level=='Full' and x[0]['id']>>16==3:
                    display_start.setdefault(module,len(group))
                pos=x['p'].astype(float)*1000
                if module=='Deck': pos[:,0]+=290
                # Undo tilt for the monitor housing.
                q=pos.copy()
                if shape=='screen' or (np.ptp(q[:,1])>60 and x[0]['id']>>16==3) or (x[0]['id']>>16==3 and np.ptp(q[:,0])>30 and np.ptp(q[:,1])<4):
                    q[:,1:]=(q[:,1:]-[165,24])@np.array([[.5,-.8660254],[.8660254,.5]])
                center=(q.max(0)+q.min(0))/2
                key=(shape,*(np.round(center*4).astype(int)),int(x[0]['id']&255))
                if key==('box',0,0,-130,8):key=('box',0,0,-130,24)
                if shape=='disc':key=(shape,*np.round(q[0,:2]*4).astype(int),round(center[2]*4),int(x[0]['id']&255))
                group.append((key,pos,q-center,x['n'],int(x[0]['id']&255)))
            assert sum(len(p[1]) for p in group)==len(data)
        offset+=len(data)

def unwrap(shape,q):
    count=len(q)//3
    ids=np.arange(count)
    if shape=='screen':yield 0,ids,q[:,:2];return
    if shape=='rim':
        # Project onto the undeformed cone axis, so the concavities never fold.
        p=q.reshape(-1,3,3)
        t=p[:,:,2]*6-np.linalg.norm(p[:,:,:2],axis=2)*6.5
        a=np.unwrap(np.arctan2(p[:,:,1],p[:,:,0]).flatten()).reshape(-1,3)
        assert abs(np.ptp(a)-2*np.pi)<.001
        yield 0,ids,np.stack((72.5*a,t/np.hypot(6,6.5)),2).reshape(-1,2)
        return
    if shape=='disc':
        n=count//6
        bottom=ids[::6];top=ids[5::6]
        side=ids.reshape(n,6)[:,1:5].reshape(n,2,2)
    else:
        n=count//8
        bottom=ids[:n];top=ids[5*n+2::3]
        side=np.stack([ids[n:3*n].reshape(n,2),ids[3*n:5*n].reshape(n,2),ids[5*n:].reshape(n,3)[:,:2]],1)
    p=q.reshape(-1,3,3)
    for k,f in enumerate([top,bottom]):
        yield k,f,p[f,:,:2].reshape(-1,2)*[1,1 if not k else -1]
    # Shared edge lengths along the outside, including the bevel bands.
    layer=side[:,0 if shape=='disc' else 1,0]
    steps=np.linalg.norm(p[layer,1]-p[layer,0],axis=1)
    z=np.linalg.norm(p[side[:,:,1],2]-p[side[:,:,1],0],axis=2).mean(0)
    z=np.r_[0,z.cumsum()]
    for k,row in enumerate(np.array_split(np.arange(n),4 if shape=='box' else 1)):
        u=np.r_[0,steps[row].cumsum()]
        a=np.arange(len(row))[:,None,None]+[0,1,1,0,1,0]
        b=np.arange(len(z)-1)[None,:,None]+[0,0,1,0,1,1]
        yield 2+k,side[row].flatten(),np.stack(np.broadcast_arrays(u[a],z[b]),-1).reshape(-1,2)

def pack(sizes,width,gap):
    x=y=h=0;result={}
    for k,(w,d) in sorted(sizes.items(),key=lambda kv:-kv[1][1]):
        if x+w+2*gap>width:x=0;y+=h;h=0
        result[k]=np.array([x+gap,y+gap])
        x+=w+2*gap;h=max(h,d+2*gap)
    return result,y+h

bpy.ops.wm.read_factory_settings(use_empty=True)
for module in ['Deck','Mixer']:
    full=parts[module,'Full']
    keys=[p[0] for p in full]
    assert len(set(keys))==len(keys),[k for k in keys if keys.count(k)>1][:5]
    sizes={};unpacked={}
    for level in ['Full','Low']:
        for key,pos,q,n,mat in parts[module,level]:
            assert key in keys,key
            for k,f,xy in unwrap(key[0],q):
                xy=xy-xy.min(0)
                size=np.maximum(np.ptp(xy,axis=0),.001)
                if level=='Full':
                    # Reserve extra texels for front plates, labels and controls.
                    scale=1.65 if k==0 and mat in [5,13,16,20,21,22] else .55 if k==1 else 1
                    sizes[key,k]=np.maximum(size*scale,2)
                unpacked[level,key,k]=(f,xy/size)
    width=1024
    while True:
        loc,height=pack(sizes,width,1.9)
        if height<=width:break
        width+=16
    print(module,len(keys),width,flush=True)
    for level in ['Full','Low']:
        U=[]
        for key,pos,q,n,mat in parts[module,level]:
            uv=np.full((len(pos)//3,3,2),np.nan)
            for k in range(6):
                if (key,k) in sizes:
                    f,xy=unpacked[level,key,k]
                    uv[f]=((loc[key,k]+xy*sizes[key,k])/width).reshape(-1,3,2)
            assert np.isfinite(uv).all() and uv.min()>0 and uv.max()<1
            U.append(uv.reshape(-1,2))
        uv=np.concatenate(U)
        packed=np.rint(uv*[65535,-65535]+[0,65535]).astype('<u2')
        uv_path=src/(module+level+'.uv')
        if ao_only:assert packed.tobytes()==uv_path.read_bytes(), 'UV layout changed'
        else:packed.tofile(uv_path)
        if level=='Full':UV=uv
    layout,ht=pack({i:np.ptp(p[1],axis=0)[:2] for i,p in enumerate(full)},930,7)
    xyz=[];exploded=[];faces=[];normals=[];tex=[];start=0
    for i,(key,pos,q,n,mat) in enumerate(full):
        if i==display_start[module]:
            split_vertex,split_face=len(xyz),len(faces)
        # Weld within each solid only, keeping hard edges as split corner normals.
        pts,idx=np.unique(pos.round(4),axis=0,return_inverse=True)
        tri=idx.reshape(-1,3)
        a,b,c=pts[tri].transpose(1,0,2)
        good=np.linalg.norm(np.cross(b-a,c-a),axis=1)>1e-7
        faces.extend(tri[good]+len(xyz))
        xyz.extend(pts)
        exploded.extend(pts-pts.min(0)+[*layout[i],0]-[465,ht/2,0])
        normals.extend(n.reshape(-1,3,3)[good].reshape(-1,3))
        tex.extend(UV[start:start+len(pos)].reshape(-1,3,2)[good].reshape(-1,2))
        start+=len(pos)
    parts[module,'cut']=(split_vertex,split_face)
    mesh=bpy.data.meshes.new(module)
    mesh.from_pydata(np.array(xyz)*.001,[],np.array(faces).tolist())
    mesh.update()
    mesh.uv_layers.new(name='UVMap').data.foreach_set('uv',np.array(tex,'f').flatten())
    mesh.normals_split_custom_set(np.array(normals).tolist())
    mesh.materials.append(bpy.data.materials.new(module))
    obj=bpy.data.objects.new(module,mesh)
    bpy.context.collection.objects.link(obj)
    obj.location.x=(-1 if module=='Deck' else 1)*.16
    parts[module,'explode']=np.array(exploded,'f')*.001
# Use the exact runtime display flag to include every support, screw and bezel.
# One UV owner per surface, no overlapping front preview copies in AO.
variants=['AO'] if ao_only else ['Assembled','Bake','Exploded','AO']
for variant in variants:
    if variant=='AO':
        for obj in list(bpy.context.scene.objects):
            if obj.name.endswith(' Assembled'):
                bpy.data.objects.remove(obj,do_unlink=True)
                continue
            module=obj.name
            base=obj.data if ao_only else parts[module,'copy']
            cut,face=parts[module,'cut']
            vertices=np.array([v.co[:] for v in base.vertices])
            triangles=np.array([p.vertices[:] for p in base.polygons])
            uv=np.array([loop.uv[:] for loop in base.uv_layers.active.data])
            normals=np.array([c.vector[:] for c in base.corner_normals])
            assert triangles[:face].max()<cut<=triangles[face:].min()
            for screen in [False,True]:
                label=module+(' Screen' if screen else ' Body')
                mesh=bpy.data.meshes.new(label)
                span=slice(face*3,None) if screen else slice(None,face*3)
                mesh.from_pydata(vertices[cut:] if screen else vertices[:cut],[],
                    (triangles[face:]-cut if screen else triangles[:face]).tolist())
                mesh.update()
                mesh.uv_layers.new(name='UVMap').data.foreach_set('uv',uv[span].astype('f').flatten())
                mesh.normals_split_custom_set(normals[span].tolist())
                mesh.materials.append(base.materials[0])
                target=bpy.data.objects.new(label,mesh)
                bpy.context.collection.objects.link(target)
                target.location=((-1 if module=='Deck' else 1)*.26,0,.36 if screen else 0)
            bpy.data.objects.remove(obj,do_unlink=True)
    if variant=='Bake':
        for obj in list(bpy.context.scene.objects):
            parts[obj.name,'copy']=obj.data.copy()

            obj.data.vertices.foreach_set('co',parts[obj.name,'explode'].flatten())
            obj.data.update()
            obj.location.x*=3
    if variant=='Exploded':
        for obj in list(bpy.context.scene.objects):
            front=bpy.data.objects.new(obj.name+' Assembled',parts[obj.name,'copy'])
            bpy.context.collection.objects.link(front)
            obj.location.y=.32
            front.location=(obj.location.x,-.57,0)
    path=str(out/('OVR Deck '+variant+'.fbx'))
    bpy.ops.export_scene.fbx(filepath=path,object_types={'MESH'},bake_anim=False,add_leaf_bones=False)
for variant in variants:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(out/('OVR Deck '+variant+'.fbx')))
    expected={'Deck','Mixer'}
    if variant=='Exploded':expected.update(['Deck Assembled','Mixer Assembled'])
    if variant=='AO':
        expected={m+' '+p for m in expected for p in ['Body','Screen']}
        for module in ('Deck','Mixer'):
            body,display=[bpy.data.objects[module+' '+s] for s in ['Body','Screen']]
            gap=min((display.matrix_world@v.co).z for v in display.data.vertices)-max((body.matrix_world@v.co).z for v in body.data.vertices)
            assert gap>.32
            print(module,'clearance',gap)
    assert {o.name for o in bpy.context.scene.objects}==expected
    assert len(bpy.data.materials)==2
    for obj in bpy.context.scene.objects:
        assert len(obj.data.materials)==1 and obj.data.materials[0].name==obj.name.split()[0]
        assert len(obj.data.uv_layers)==1
        if ' Assembled' in obj.name:
            orig=bpy.data.objects[obj.name.split()[0]]
            assert obj.location.y<orig.location.y
            def read_uvs(mesh):
                a=np.empty(2*len(mesh.loops),'f')
                mesh.uv_layers.active.data.foreach_get('uv',a)
                return a
            assert np.array_equal(read_uvs(obj.data),read_uvs(orig.data))
        print(variant,obj.name,len(obj.data.polygons),obj.dimensions[:])
