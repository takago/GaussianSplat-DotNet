#!/usr/bin/env python3
"""Deterministic synthetic 32-byte SPLAT torus for GPU load testing."""
import argparse, colorsys, math, pathlib, random, struct
p=argparse.ArgumentParser();p.add_argument('count',type=int);p.add_argument('output',type=pathlib.Path);a=p.parse_args()
if not 1<=a.count<=1048576: p.error('count must be 1..1048576')
a.output.parent.mkdir(parents=True,exist_ok=True)
rng=random.Random(42); record=struct.Struct('<6f8B');tmp=a.output.with_suffix(a.output.suffix+'.tmp')
# Shrink individual footprints as density grows, to avoid changing total opacity too much.
sigma=.009*math.sqrt(50000/a.count)
with tmp.open('wb') as f:
 for i in range(a.count):
  u=rng.random()*math.tau;v=rng.random()*math.tau;r=.32+.10*math.cos(v)
  rgb=tuple(round(x*255) for x in colorsys.hsv_to_rgb(u/math.tau,.75,.85))
  f.write(record.pack(r*math.cos(u),.10*math.sin(v),r*math.sin(u),sigma,sigma,sigma*1.5,*rgb,180,255,128,128,128))
assert tmp.stat().st_size==a.count*32
tmp.replace(a.output)
print(f'{a.output}: {a.count:,} Gaussians / {a.count*32:,} bytes')
