#!/usr/bin/env python3
"""Independent finite-difference oracle for the perspective quotient Jacobian.
This checks the mathematical formulation, not execution of the C# implementation."""
import random, math
rng=random.Random(20261226)
for i in range(5000):
    l,r,d,u=-rng.uniform(.2,2),rng.uniform(.2,2),-rng.uniform(.2,2),rng.uniform(.2,2)
    w,h=1920,1080
    x,y,z=rng.uniform(-2,2),rng.uniform(-2,2),-rng.uniform(.1,100)
    a,b,c=[rng.uniform(-.1,.1) for _ in range(3)]
    def proj(x,y,z):
        return ((x/(-z)-l)/(r-l)*w,(y/(-z)-d)/(u-d)*h)
    # clip x = 2*x/(r-l) + (r+l)*z/(r-l), w = -z; likewise y
    cx=2*x/(r-l)+(r+l)*z/(r-l);cy=2*y/(u-d)+(u+d)*z/(u-d);cw=-z
    dx=2*a/(r-l)+(r+l)*c/(r-l);dy=2*b/(u-d)+(u+d)*c/(u-d);dw=-c
    du=(dx-cx/cw*dw)/cw*w/2;dv=(dy-cy/cw*dw)/cw*h/2
    eps=1e-5;p=proj(x+eps*a,y+eps*b,z+eps*c);m=proj(x-eps*a,y-eps*b,z-eps*c)
    assert math.isclose(du,(p[0]-m[0])/(2*eps),rel_tol=1e-5,abs_tol=1e-5)
    assert math.isclose(dv,(p[1]-m[1])/(2*eps),rel_tol=1e-5,abs_tol=1e-5)
print('PASS: 5000 asymmetric perspective Jacobian finite differences (Python oracle)')
