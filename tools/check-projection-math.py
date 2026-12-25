#!/usr/bin/env python3
"""Double-precision mathematical check of the HLSL spectral projector formula.
Not shader execution; GPU/float32, rasterization and driver validation remain required.
"""
import math
import random


def eig(xx, xy, yy):
    gap=math.hypot(xx-yy,2*xy)
    return .5*(xx+yy+gap),.5*(xx+yy-gap)


def clamp(xx,xy,yy,cap):
    large,small=eig(xx,xy,yy)
    if large<=cap:return xx,xy,yy
    gap=math.hypot(xx-yy,2*xy)
    small=min(cap,max(0,small));diff=cap-small
    if gap<=1e-12:return small+diff*.5,0,small+diff*.5
    return (small+diff*.5*(1+(xx-yy)/gap),diff*xy/gap,small+diff*.5*(1-(xx-yy)/gap))


def rotated(large,small,angle):
    c,s=math.cos(angle),math.sin(angle)
    return large*c*c+small*s*s,(large-small)*c*s,large*s*s+small*c*c


rng=random.Random(42)
for i in range(10000):
    large=10**rng.uniform(-2,8);small=large*10**rng.uniform(-5,0)
    theta=rng.uniform(-math.pi,math.pi);cap=10**rng.uniform(-2,8)
    orig=rotated(large,small,theta);out=clamp(*orig,cap)
    expected=rotated(min(large,cap),min(small,cap),theta)
    tol=max(1e-7,max(expected[0],expected[2])*1e-7,large*1e-14)
    assert max(abs(a-b) for a,b in zip(out,expected))<=tol,(orig,out,expected)
    # C - C' remains PSD, so unguarded CPU bounding boxes stay conservative.
    delta=tuple(a-b for a,b in zip(orig,out))
    assert eig(*delta)[1]>=-max(1e-7,large*1e-12)
for orig in [(400,0,400),(900,0,1),(1,0,900),(250,240,250),(250,-240,250)]:
    out=clamp(*orig,100)
    assert eig(*out)[0]<=100+1e-8 and eig(*out)[1]>=-1e-8
print('PASS: 10,000 rotated covariance clamps and degenerate/axis-aligned cases (math only)')
