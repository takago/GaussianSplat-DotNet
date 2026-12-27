#!/usr/bin/env python3
import pathlib,struct,json,math
E='KHR_gaussian_splatting'
for p in sorted(pathlib.Path(__file__).resolve().parent.glob('*.glb')):
 b=p.read_bytes(); assert struct.unpack_from('<4sII',b)==(b'glTF',2,len(b)); n,k=struct.unpack_from('<I4s',b,12);assert k==b'JSON' and n%4==0;d=json.loads(b[20:20+n]);s,k=struct.unpack_from('<I4s',b,20+n);assert k==b'BIN\0' and s%4==0;raw=b[28+n:];assert len(raw)==s==d['buffers'][0]['byteLength']; vals=[]
 for a in d['accessors']:
  v=d['bufferViews'][a['bufferView']];ncomp={'SCALAR':1,'VEC3':3,'VEC4':4}[a['type']];off=v['byteOffset'];assert off%4==0 and off+v['byteLength']<=s and v['byteLength']==4*ncomp*a['count'];r=list(struct.iter_unpack('<'+'f'*ncomp,raw[off:off+v['byteLength']]));assert all(math.isfinite(x) for row in r for x in row);vals.append(r)
  if 'min' in a:assert [struct.unpack('<f',struct.pack('<f',x))[0] for x in a['min']]==[min(row[i] for row in r) for i in range(ncomp)] and [struct.unpack('<f',struct.pack('<f',x))[0] for x in a['max']]==[max(row[i] for row in r) for i in range(ncomp)]
 count=0
 for mesh in d['meshes']:
  for prim in mesh['primitives']:
   at=prim['attributes'];n=len(vals[at['POSITION']]);count+=n;assert prim['mode']==0 and prim['extensions'][E]['kernel']=='ellipse';assert all(len(vals[i])==n for i in at.values());assert all(abs(sum(x*x for x in q)-1)<1e-6 for q in vals[at[E+':ROTATION']]);assert all(x>0 for r in vals[at[E+':SCALE']] for x in r);assert all(0<=r[0]<=1 for r in vals[at[E+':OPACITY']]);assert all(abs(x*.2820947917738781+.5-y)<1e-6 for sh,c in zip(vals[at[E+':SH_DEGREE_0_COEF_0']],vals[at['COLOR_0']]) for x,y in zip(sh,c))
 channels=0
 for a in d.get('animations',[]):
  for c in a['channels']:
   channels+=1;sa=a['samplers'][c['sampler']];t=vals[sa['input']];r=vals[sa['output']];assert len(t)==len(r) and t[0][0]>=0 and all(x<y for x,y in zip(t,t[1:]));assert 0<=c['target']['node']<len(d['nodes']);
   if c['target']['path']=='rotation':assert all(abs(sum(x*x for x in q)-1)<1e-6 for q in r)
 print(f'{p.name}: PASS ({count} splats, {channels} animation channels, {len(b)} bytes)')
