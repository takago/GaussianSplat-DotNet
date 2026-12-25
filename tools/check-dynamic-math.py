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
