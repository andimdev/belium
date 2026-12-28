import json,struct,sys,numpy as np
from PIL import Image,ImageDraw
from scipy.ndimage import distance_transform_edt as dt
D='/mnt/user-data/uploads/belium/Resources/Pokemon/3D/pm0445/pm0445_52/'
f=open(D+'pm0445_52.glb','rb').read();n=struct.unpack('<I',f[12:16])[0];j=json.loads(f[20:20+n]);B=f[28+n:]
def acc(i):
    a=j['accessors'][i];v=j['bufferViews'][a['bufferView']];c={'SCALAR':1,'VEC2':2,'VEC3':3}[a['type']];t={5126:'f4',5123:'u2',5125:'u4'}[a['componentType']]
    return np.frombuffer(B,t,a['count']*c,v.get('byteOffset',0)+a.get('byteOffset',0)).reshape(-1,c)
S=4
for grp in ('body_a','body_b'):
    m0=Image.open(D+f'textures/pm0445_52_00_{grp}_lym.png');w,h=m0.size
    im=Image.new('L',(w*S,h*S));dr=ImageDraw.Draw(im);tm=Image.new('L',(w*S,h*S));td=ImageDraw.Draw(tm)
    for m in j['meshes']:
        for p in m['primitives']:
            if not j['materials'][p['material']]['name'].startswith(grp): continue
            U=acc(p['attributes']['TEXCOORD_0']).astype(float);I=acc(p['indices']).reshape(-1,3)
            u=U[:,0]*2;u=np.abs(((u-1)*.5-np.floor((u-1)*.5))*2-1);v=U[:,1]%1.0
            T=np.stack([u*w*S,v*h*S],1)[I]
            for t in T: (td if 'teeth' in m['name'] else dr).polygon([tuple(x) for x in t],fill=255)
    body=np.array(im).reshape(h,S,w,S).mean((1,3))/255;tooth=np.array(tm).reshape(h,S,w,S).mean((1,3))/255
    cov=np.maximum(body,tooth);inside=body>0.5
    near=dt(tooth==0)<=1.5
    a=np.array(m0)
    _,(iy,ix)=dt(~inside,return_indices=True)
    o=a[iy,ix]; keep=(body>0)|near; o[keep]=a[keep]
    print(grp,'islas',inside.mean().round(3),'texeles cambiados',(o!=a).any(2).sum())
    Image.fromarray(o).save(f'/tmp/{grp}_lym_pad.png')
    q=np.concatenate([a[...,1],o[...,1],(cov*255).astype('uint8')],1);Image.fromarray(q).save(f'/tmp/{grp}_q.png')
