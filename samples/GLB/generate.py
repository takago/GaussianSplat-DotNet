#!/usr/bin/env python3
"""Generate uncompressed Khronos Gaussian splat GLB samples, stdlib only."""
import math as m, struct, json, colorsys, pathlib
P=pathlib.Path(__file__).resolve().parent
E='KHR_gaussian_splatting'
class GLB:
 def __init__(self):
  self.b=bytearray(); self.d=dict(asset=dict(version='2.0',generator='GaussianSplat sample generator'),extensionsUsed=[E],scene=0,scenes=[dict(nodes=[])],nodes=[],meshes=[],accessors=[],bufferViews=[])
 def acc(self,rows,typ,target=None,bounds=False):
  n={'SCALAR':1,'VEC3':3,'VEC4':4}[typ]; rows=[tuple(r) for r in rows]; assert all(len(r)==n for r in rows)
  off=len(self.b); self.b.extend(struct.pack('<'+'f'*(n*len(rows)),*(x for r in rows for x in r)))
  v=dict(buffer=0,byteOffset=off,byteLength=len(self.b)-off)
  if target:v['target']=target
  idx=len(self.d['bufferViews']);self.d['bufferViews'].append(v)
  a=dict(bufferView=idx,componentType=5126,count=len(rows),type=typ)
  if bounds:
   rr=list(struct.iter_unpack('<'+'f'*n,self.b[off:]));a.update(min=[min(r[i] for r in rr) for i in range(n)],max=[max(r[i] for r in rr) for i in range(n)])
  i=len(self.d['accessors']); self.d['accessors'].append(a);return i
 def mesh(self,name,points):
  p,q,s,o,c=zip(*points); sh=[tuple((x-.5)/.2820947917738781 for x in rgb) for rgb in c]
  attrs={'POSITION':self.acc(p,'VEC3',34962,True), E+':ROTATION':self.acc(q,'VEC4',34962),E+':SCALE':self.acc(s,'VEC3',34962),E+':OPACITY':self.acc([(a,) for a in o],'SCALAR',34962),E+':SH_DEGREE_0_COEF_0':self.acc(sh,'VEC3',34962),'COLOR_0':self.acc([(*rgb,a) for rgb,a in zip(c,o)],'VEC4',34962)}
  i=len(self.d['meshes']);self.d['meshes'].append(dict(name=name,primitives=[dict(attributes=attrs,mode=0,extensions={E:dict(kernel='ellipse',colorSpace='lin_rec709_display',projection='perspective',sortingMethod='cameraDistance')})]));return i
 def node(self,name,mesh=None,translation=None,parent=None):
  d=dict(name=name)
  if mesh is not None:d['mesh']=mesh
  if translation is not None:d['translation']=translation
  i=len(self.d['nodes']);self.d['nodes'].append(d)
  if parent is None:self.d['scenes'][0]['nodes'].append(i)
  else:self.d['nodes'][parent].setdefault('children',[]).append(i)
  return i
 def animate(self,name,tracks):
  a=dict(name=name,samplers=[],channels=[])
  for node,path,t,values in tracks:
   i=len(a['samplers']);a['samplers'].append(dict(input=self.acc([(x,) for x in t],'SCALAR',bounds=True),output=self.acc(values,'VEC4' if path=='rotation' else 'VEC3'),interpolation='LINEAR'));a['channels'].append(dict(sampler=i,target=dict(node=node,path=path)))
  self.d.setdefault('animations',[]).append(a)
 def write(self,name):
  self.d['buffers']=[dict(byteLength=len(self.b))];j=json.dumps(self.d,separators=(',',':')).encode();j+=b' '*(-len(j)%4);b=bytes(self.b)+b'\0'*(-len(self.b)%4); out=struct.pack('<4sII',b'glTF',2,28+len(j)+len(b))+struct.pack('<I4s',len(j),b'JSON')+j+struct.pack('<I4s',len(b),b'BIN\0')+b;(P/name).write_bytes(out)
def quat(axis,angle):return tuple(x*m.sin(angle/2) for x in axis)+(m.cos(angle/2),)
def torus():
 a=[]
 for i in range(100):
  u=2*m.pi*i/100
  for j in range(50):
   v=2*m.pi*j/50; r=.32+.10*m.cos(v); p=(r*m.cos(u),.10*m.sin(v),r*m.sin(u));a.append((p,quat((0,1,0),-u),( .009,.010,.016),.80,colorsys.hsv_to_rgb(i/100,.75,.85)))
 return a
def ellipsoid(center,radii,color,n):
 a=[]
 for i in range(n):
  y=1-2*(i+.5)/n;phi=i*m.pi*(3-m.sqrt(5)); r=m.sqrt(1-y*y);u=(r*m.cos(phi),y,r*m.sin(phi));p=tuple(c+s*v for c,s,v in zip(center,radii,u));size=max(radii)*2.2/m.sqrt(n);a.append((p,(0,0,0,1),(size,size,size),.85,color))
 return a
def make():
 for animated in [False,True]:
  g=GLB(); i=g.node('Torus',g.mesh('Torus',torus()))
  if animated:
   t=[0,1,2,3,4];g.animate('Spin and bob',[(i,'rotation',t,[quat((0,1,0),x*m.pi/2) for x in t]),(i,'translation',t,[(0,y,0) for y in [0,.15,0,.15,0]]),(i,'scale',t,[(s,s,s) for s in [1,1.15,1,1.15,1]])])
  g.write('torus-animated.glb' if animated else 'torus-static.glb')
 g=GLB();root=g.node('Robot');blue=(.10,.45,.85);gold=(.95,.55,.12);white=(.8,.9,1)
 def part(name,center,radii,color,n,parent,at):return g.node(name,g.mesh(name,ellipsoid(center,radii,color,n)),at,parent)
 body=part('Body',(0,0,0),(.18,.23,.12),blue,1600,root,[0,.53,0]);head=part('Head',(0,0,0),(.14,.14,.13),white,1000,body,[0,.32,0]); tracks=[];t=[0,.5,1,1.5,2]
 for side,sign in [('L',-1),('R',1)]:
  arm=part(side+'UpperArm',(0,-.105,0),(.065,.12,.065),gold,450,body,[sign*.23,.13,0]); fore=part(side+'Forearm',(0,-.095,0),(.055,.105,.055),blue,400,arm,[0,-.21,0]);leg=part(side+'Leg',(0,-.105,0),(.075,.13,.075),blue,550,body,[sign*.10,-.22,0]);part(side+'Foot',(0,-.02,.035),(.075,.055,.11),gold,300,leg,[0,-.22,0]); tracks.extend([(arm,'rotation',t,[quat((0,0,1),sign*x) for x in [0,.65,1.1,.65,0]]),(fore,'rotation',t,[quat((1,0,0),x) for x in [0,-.6,-1.2,-.6,0]])])
 tracks.append((head,'rotation',t,[quat((0,1,0),x) for x in [0,.35,0,-.35,0]]));g.animate('Joint wave',tracks);g.write('robot-animated.glb')
if __name__=='__main__':make()
