import json,math,pathlib
root=pathlib.Path(__file__).parent
types=['knuckles','oculus_touch','addcon_oculus_touch','vive_controller','holographic_controller','vive_cosmos_controller','hand_tracking']
actions=[]
for side in ['left','right']:
    for name in ['bones','grip','thumb','index','pull','reset']:
        a=dict(name='/actions/deck/in/'+side+name,type='boolean',requirement='optional')
        if name=='bones':a.update(type='skeleton',skeleton='/skeleton/hand/'+side)
        actions.append(a)
def write(name,data):
    (root/name).write_text(json.dumps(data,indent=2)+'\n')
write('actions.json',dict(action_sets=[dict(name='/actions/deck',usage='leftright')],actions=actions,
    default_bindings=[dict(controller_type=t,binding_url=t+'.json') for t in types]))
for t in types:
    sources=[];sk=[]
    for side in ['left','right']:
        p='/user/hand/'+side+'/input/'
        a='/actions/deck/in/'+side
        sk.append(dict(path=p+'skeleton/'+side,output=a+'bones'))
        def bind(path,mode,**kw):
            sources.append(dict(path=p+path,mode=mode,inputs={k:dict(output=a+v) for k,v in kw.items()}))
        if t in ('vive_controller','vive_cosmos_controller','holographic_controller'):
            bind('grip','button',click='grip')
        if 'oculus_touch' in t or t=='knuckles':
            bind('trigger','trigger',touch='index',click='pull')
            bind('grip','button',click='grip')
            bind('joystick','joystick',touch='thumb')
            primary,secondary=('a','b') if side=='right' or t=='knuckles' else ('x','y')
            bind(primary,'button',touch='thumb',click='reset')
            bind(secondary,'button',touch='thumb')
            if t!='knuckles':bind('thumbrest','button',touch='thumb')
    write(t+'.json',dict(controller_type=t,name='Deck hands',bindings={'/actions/deck':dict(skeleton=sk,sources=sources)}))
# Metres, +Z out of the panel. Group names drive moving parts and shading.
lines=[];count=0
def vertex(x,y,z):
    global count
    lines.append('v %.7f %.7f %.7f'%(x,y,z));count+=1;return count
def face(*v):lines.append('f '+' '.join(map(str,v)))
def turn(name,profile):
    lines.append('g '+name)
    prev=None
    for r,z in profile:
        ring=[vertex(r*math.cos(i*math.pi/32),r*math.sin(i*math.pi/32),z) for i in range(64)]
        if prev:
            for i in range(64):
                j=(i+1)%64
                face(prev[i],prev[j],ring[j]);face(prev[i],ring[j],ring[i])
        prev=ring
turn('housing',[(0,-.024),(.086,-.024),(.091,-.019),(.091,-.006),(.088,-.002),(.078,-.002),(.076,-.008),(0,-.008)])
turn('light',[(.087,-.0019),(.083,-.0019)])
turn('cap',[(0,-.007),(.075,-.007),(.075,.008),(.073,.012),(.069,.014),(0,.014)])
for shape in [[(-33,-27),(5,0),(-33,27)],[(12,-24),(21,-24),(21,24),(12,24)],[(29,-24),(38,-24),(38,24),(29,24)]]:
    lines.append('g icon')
    v=[vertex(x*.001,y*.001,.0143) for x,y in shape]
    for i in range(2,len(v)):face(v[0],v[i-1],v[i])
(root/'Button.obj').write_text('\n'.join(lines)+'\n')
