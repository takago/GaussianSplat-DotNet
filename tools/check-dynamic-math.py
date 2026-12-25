#!/usr/bin/env python3
"""Independent scale and intrinsics oracle, not an execution of C#."""
import math, random
r=random.Random(20261226)
for _ in range(5000):
    scale=10**r.uniform(-4,4) # world metres per source unit
    fov=r.uniform(20,120); w=r.randint(320,3840); h=r.randint(240,2160)
    focal=h/(2*math.tan(math.radians(fov)/2))
    x,y,z=r.uniform(-2,2),r.uniform(-2,2),10**r.uniform(-3,3)
    X,Y,Z=x*scale,y*scale,z*scale
    assert math.isclose(w/2+focal*x/z,w/2+focal*X/Z,rel_tol=1e-10,abs_tol=1e-8)
    assert math.isclose(h/2+focal*y/z,h/2+focal*Y/Z,rel_tol=1e-10,abs_tol=1e-8)
    assert (.05<=Z<=200)==(.05/scale<=z<=200/scale)
    assert math.isclose(.05/scale*scale,.05,rel_tol=1e-12)
print('PASS: 5000 scale/intrinsics/clip cases (Python oracle)')

# Independent row-vector basis oracle: reference position and up stay fixed
# as head pitch and roll vary. Uses actual captured train camera axes.
import json
from pathlib import Path
import numpy as np
refs=json.loads((Path(__file__).resolve().parents[1]/'samples/ViewCheck/train.cameras.json').read_text())
unit=lambda v: v/np.linalg.norm(v)
up=unit(sum(-np.array(c['rotation'])[:,1] for c in refs))
def basis(f,right,u):
    h=f-u*np.dot(f,u)
    if np.dot(h,h)<.01: h=np.cross(u,right)
    h=unit(h)
    return np.stack((unit(np.cross(h,u)),u,-h))
Y=np.array([0.,1.,0.])
for c in refs:
    a=np.array(c['rotation']); source=basis(a[:,2],a[:,0],up)
    for _ in range(100):
        yaw,pitch,roll=r.uniform(-math.pi,math.pi),r.uniform(-1.4,1.4),r.uniform(-math.pi,math.pi)
        f=np.array([-math.sin(yaw)*math.cos(pitch),math.sin(pitch),-math.cos(yaw)*math.cos(pitch)])
        right0=np.array([math.cos(yaw),0,-math.sin(yaw)])
        right=right0*math.cos(roll)+np.cross(f,right0)*math.sin(roll)
        target=basis(f,right,Y); rotation=source.T@target
        flat=basis(np.array([-math.sin(yaw),0,-math.cos(yaw)]),right0,Y)
        assert np.allclose(rotation,source.T@flat,atol=1e-9)
        assert np.allclose(up@rotation,Y,atol=1e-9)
        assert np.isclose(np.linalg.det(rotation),1)
        cam=np.array(c['position']); eye=np.array([.4,1.6,-.3]); center=np.array([2,3,-4])
        position=eye-(cam-center)@rotation
        assert np.allclose((cam-center)@rotation+position,eye)
    for f in (Y,-Y):
        target=basis(f,np.array([1.,0,0]),Y)
        assert np.allclose(up@(source.T@target),Y)
print(f'PASS: {len(refs)*102} reference level placement cases (Python oracle)')
