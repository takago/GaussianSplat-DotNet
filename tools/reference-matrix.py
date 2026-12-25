#!/usr/bin/env python3
"""Capture a static reference view and compare sampling/culling (no third-party Python packages)."""
import argparse
import csv
import hashlib
import json
import math
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile

ROOT = Path(__file__).resolve().parents[1]
LIMIT = 2_097_152


def read_ppm(path):
    with Path(path).open('rb') as f:
        if f.readline().strip() != b'P6':
            raise ValueError(f'Not a diagnostic P6 PPM: {path}')
        w, h = map(int, f.readline().split())
        if f.readline().strip() != b'255' or not (0 < w <= 7680 and 0 < h <= 4320):
            raise ValueError(f'Invalid PPM header: {path}')
        data = f.read(w*h*3 + 1)
        if len(data) != w*h*3:
            raise ValueError(f'Incorrect PPM payload: {path}')
    return w, h, data


def compare(reference, candidate):
    w, h, a = read_ppm(reference)
    w2, h2, b = read_ppm(candidate)
    if (w, h) != (w2, h2):
        raise ValueError('Different capture sizes')
    delta = [0]*256
    changed = 0
    for i in range(0, len(a), 3):
        d0, d1, d2 = abs(a[i]-b[i]), abs(a[i+1]-b[i+1]), abs(a[i+2]-b[i+2])
        delta[d0] += 1; delta[d1] += 1; delta[d2] += 1
        changed += bool(d0 or d1 or d2)
    mae = sum(i*n for i,n in enumerate(delta))/len(a)
    mse = sum(i*i*n for i,n in enumerate(delta))/len(a)
    return dict(mae=round(mae, 6), psnr_db='inf' if mse==0 else round(10*math.log10(255**2/mse), 4), changed_pixels=changed, total_pixels=w*h, max_channel_delta=max(i for i,n in enumerate(delta) if n))


def sha256(path):
    h = hashlib.sha256()
    with path.open('rb') as f:
        for block in iter(lambda: f.read(1024*1024), b''):
            h.update(block)
    return h.hexdigest()


def fixture(dest):
    import struct
    dest.mkdir(parents=True, exist_ok=False)
    # +Z forward, +Y down. Red at image-left/top, green right/bottom.
    # Blue splat fully offscreen; white splat center outside but ellipse intersects.
    rows = [(-.5,-.3,2,.08,.08,.08,255,0,0),(.5,.3,2,.08,.08,.08,0,255,0),(20,0,2,.05,.05,.05,0,0,255),(1.4,0,2,.18,.12,.12,255,255,255)]
    with (dest/'orientation.splat').open('wb') as f:
        for x,y,z,sx,sy,sz,r,g,b in rows:
            f.write(struct.pack('<6f8B', x,y,z,sx,sy,sz,r,g,b,255,255,128,128,128))
    (dest/'orientation.cameras.json').write_text(json.dumps([dict(img_name='orientation',width=640,height=480,fx=500,fy=500,position=[0,0,0],rotation=[[1,0,0],[0,1,0],[0,0,1]])],indent=2)+'\n')
    print(f'Fixture: {dest}\nExpected red top-left, green bottom-right, no blue, white near right edge.')


def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('model',nargs='?',type=Path)
    p.add_argument('--cameras',type=Path)
    p.add_argument('--camera-index',type=int,default=0)
    p.add_argument('--counts',type=int,nargs='+',default=[50000,300000])
    p.add_argument('--full',action='store_true',help='Explicitly add full-count reference; potentially high memory')
    p.add_argument('--raw-colors',action='store_true')
    limits=p.add_mutually_exclusive_group()
    limits.add_argument('--max-sigma-px',type=float,default=0)
    limits.add_argument('--max-sigma-fraction',type=float,default=0)
    p.add_argument('--oversize',choices=['reject','clamp'],default='reject')
    p.add_argument('--center-margin',type=float,default=0)
    p.add_argument('--near-sigma',type=float,default=0)
    p.add_argument('--radius',type=float,default=3)
    p.add_argument('--fixture',type=Path,help='Generate asymmetric orientation/culling fixture and exit')
    p.add_argument('--compare',type=Path,nargs=2,help='Compare existing diagnostic PPMs and exit')
    a=p.parse_args()
    if a.fixture is not None:
        fixture(a.fixture.resolve());return
    if a.compare is not None:
        print(json.dumps(compare(*a.compare),indent=2));return
    if not a.model or not a.cameras:p.error('model and --cameras required')
    model=a.model.resolve(strict=True);cameras=a.cameras.resolve(strict=True)
    if model.suffix.lower() not in ('.splat','.ply'):p.error('Expected static SPLAT or PLY')
    if any(n<1 or n>LIMIT for n in a.counts):p.error(f'Counts must be 1..{LIMIT}')
    cam=json.loads(cameras.read_text())
    if not isinstance(cam,list) or not 0<=a.camera_index<len(cam):p.error('Invalid camera index')
    # For SPLAT we can know the exact count without loading; never silently label a cap as full.
    source_n=None
    if model.suffix.lower()=='.splat':
        size=model.stat().st_size
        if not size or size%32:raise ValueError('Invalid 32-byte SPLAT length')
        source_n=size//32
    if a.full and (source_n is None or source_n>LIMIT):p.error('--full requires a SPLAT within the renderer cap; for PLY use explicit --counts')
    counts=sorted(set(min(n,source_n) if source_n else n for n in a.counts))
    reference_n=source_n if a.full else counts[-1]
    logs=ROOT/'test-logs';logs.mkdir(exist_ok=True)
    dest=Path(tempfile.mkdtemp(prefix='reference-matrix-',dir=logs))
    print('Output:',dest,flush=True)
    manifest=dict(model=str(model),model_sha256=sha256(model),source_count=source_n,cameras=str(cameras),camera_sha256=sha256(cameras),camera_index=a.camera_index,reference_cap=reference_n,raw_colors=a.raw_colors,counts=counts,guard=dict(max_sigma_px=a.max_sigma_px,max_sigma_fraction=a.max_sigma_fraction,oversize=a.oversize,center_margin=a.center_margin,near_sigma=a.near_sigma,radius=a.radius))
    (dest/'manifest.json').write_text(json.dumps(manifest,indent=2)+'\n')
    cases=[(reference_n,'uniform',False),(reference_n,'uniform',True)]
    cases += [(n,m,c) for n in counts for m,c in [('uniform',False),('uniform',True),('opacity',False),('prefix',False),('importance',False)]]
    cases=list(dict.fromkeys(cases)); rows=[]; reference=None
    for n,mode,cull in cases:
        name=f'{n}-{mode}'+('-cull' if cull else '')
        image=dest/(name+'.ppm');log=dest/(name+'.txt')
        cmd=[str(ROOT/'run.sh'),str(model),'--max',str(n),'--cameras',str(cameras),'--camera-index',str(a.camera_index),'--sampling',mode,'--radius',str(a.radius),'--max-sigma-px',str(a.max_sigma_px),'--max-sigma-fraction',str(a.max_sigma_fraction),'--oversize',a.oversize,'--center-margin',str(a.center_margin),'--near-sigma',str(a.near_sigma),'--capture',str(image)]
        if cull:cmd.append('--cpu-cull')
        if a.raw_colors:cmd.append('--raw-colors')
        print(name,flush=True)
        env=os.environ.copy();env['LC_ALL']='C'
        with log.open('w') as f:
            result=subprocess.run(cmd,cwd=ROOT,stdout=f,stderr=subprocess.STDOUT,env=env)
        if result.returncode:raise RuntimeError(f'{name}: failed ({result.returncode}), see {log}')
        stats=re.findall(r'N=(\d+) submitted=(\d+) cull=([\d.]+) ms sort=([\d.]+) ms upload=([\d.]+) ms',log.read_text(errors='replace'))
        if len(stats)!=1:raise ValueError(f'{name}: missing capture statistics')
        loaded,submitted,cm,sm,um=stats[0]
        if reference is None:reference=image
        # Always compare cull-on with the matching uncull image as well as global baseline.
        pair=dest/(f'{n}-{mode}.ppm') if cull else image
        metrics=compare(reference,image);pairmetrics=compare(pair,image)
        rows.append(dict(case=name,cap=n,sampling=mode,cpu_cull=int(cull),loaded=int(loaded),submitted=int(submitted),cull_ms=float(cm),sort_ms=float(sm),upload_ms=float(um),**metrics,paired_max_delta=pairmetrics['max_channel_delta'],paired_changed_pixels=pairmetrics['changed_pixels']))
        with (dest/'comparison.csv').open('w',newline='') as f:
            writer=csv.DictWriter(f,fieldnames=list(rows[0]));writer.writeheader();writer.writerows(rows)
    print('PASS: captures completed (not a visual or performance validation).',dest/'comparison.csv')


if __name__=='__main__':
    try:main()
    except (OSError,ValueError,RuntimeError) as e:
        print('ERROR:',e,file=sys.stderr);sys.exit(1)
