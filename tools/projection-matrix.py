#!/usr/bin/env python3
"""Static GPU capture comparisons for dev3 projection safeguards (not a GPU benchmark)."""
import argparse
import csv
import json
import math
import os
from pathlib import Path
import subprocess
import sys
import tempfile

# Existing diagnostic PPM parser, SHA-256 and pixel metrics.
import importlib.util
_spec=importlib.util.spec_from_file_location("reference_matrix",Path(__file__).with_name("reference-matrix.py"))
_reference=importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(_reference)
compare,read_ppm,sha256=_reference.compare,_reference.read_ppm,_reference.sha256

ROOT=Path(__file__).resolve().parents[1]
LIMIT=2_097_152


def cases():
    # Isolate each change before testing combinations. Reject-256 is an observed
    # useful diagnostic, not verified ground truth. All limits are sigma, not radius.
    return [
        ('legacy',0,0,'reject',0,0),
        ('reject128',128,0,'reject',0,0),
        ('reject256',256,0,'reject',0,0),
        ('clamp128',128,0,'clamp',0,0),
        ('clamp256',256,0,'clamp',0,0),
        ('center12',0,0,'reject',1.2,0),
        ('eye1',0,0,'reject',0,1),
        ('clamp256-center12',256,0,'clamp',1.2,0),
        ('clamp256-eye1',256,0,'clamp',0,1),
        ('reject-relative20',0,.2,'reject',0,0),
        ('clamp-relative20',0,.2,'clamp',0,0),
    ]


def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('model',type=Path)
    p.add_argument('--cameras',type=Path,required=True)
    p.add_argument('--views',type=int,nargs='+',default=[0])
    p.add_argument('--max',type=int,default=300000)
    p.add_argument('--full',action='store_true',help='Use every SPLAT source record within renderer capacity')
    p.add_argument('--radius',type=float,default=3)
    p.add_argument('--sampling',choices=['uniform','opacity','prefix','importance'],default='uniform')
    p.add_argument('--cases',nargs='+',choices=[c[0] for c in cases()],help='Subset (legacy and reject256 always included for comparison)')
    a=p.parse_args()
    model=a.model.resolve(strict=True);cams=a.cameras.resolve(strict=True)
    if model.suffix.lower() not in ('.splat','.ply'):p.error('Expected SPLAT or PLY')
    if not math.isfinite(a.radius) or not 1<=a.radius<=3:p.error('Radius must be 1..3')
    source_count=None
    if model.suffix.lower()=='.splat':
        size=model.stat().st_size
        if not size or size%32:p.error('Invalid SPLAT length')
        source_count=size//32
    if a.full:
        if source_count is None or source_count>LIMIT:p.error('--full requires a SPLAT within renderer capacity')
        a.max=source_count
    if not 1<=a.max<=LIMIT:p.error('Invalid --max')
    cam=json.loads(cams.read_text())
    views=list(dict.fromkeys(a.views))
    if not isinstance(cam,list) or any(not 0<=v<len(cam) for v in views):p.error('Invalid camera indices')
    plan=[c for c in cases() if not a.cases or c[0] in set(a.cases)|{'legacy','reject256'}]
    logroot=ROOT/'test-logs';logroot.mkdir(exist_ok=True)
    dest=Path(tempfile.mkdtemp(prefix='projection-matrix-',dir=logroot))
    print('Output:',dest,flush=True)
    manifest=dict(model=str(model),model_sha256=sha256(model),cameras=str(cams),camera_sha256=sha256(cams),source_count=source_count,cap=a.max,sampling=a.sampling,radius=a.radius,views=views,cases=plan)
    (dest/'manifest.json').write_text(json.dumps(manifest,indent=2)+'\n')
    rows=[]
    for view in views:
        for name,px,fraction,mode,center,eye in plan:
            stem=f'view{view:02d}-{name}';image=dest/(stem+'.ppm');log=dest/(stem+'.log')
            cmd=[str(ROOT/'run.sh'),str(model),'--max',str(a.max),'--sampling',a.sampling,'--radius',str(a.radius),'--cameras',str(cams),'--camera-index',str(view),'--capture',str(image),'--oversize',mode,'--max-sigma-px',str(px),'--max-sigma-fraction',str(fraction),'--center-margin',str(center),'--near-sigma',str(eye)]
            print(stem,flush=True)
            with log.open('w') as f:
                result=subprocess.run(cmd,cwd=ROOT,stdout=f,stderr=subprocess.STDOUT,env={**os.environ,'LC_ALL':'C'})
            if result.returncode:raise RuntimeError(f'{stem}: exit {result.returncode}; see {log}')
            w,h,_=read_ppm(image)
            rows.append(dict(view=view,case=name,width=w,height=h,cap=a.max,sampling=a.sampling,radius=a.radius,sigma_px=px,sigma_fraction=fraction,mode=mode,center_margin=center,near_sigma=eye,image=image.name))
            with (dest/'captures.csv').open('w',newline='') as f:
                writer=csv.DictWriter(f,fieldnames=list(rows[0]));writer.writeheader();writer.writerows(rows)
        metrics=[]
        for row in rows:
            ref=dest/f"view{row['view']:02d}-reject256.ppm"
            if not ref.exists():continue
            metrics.append({**row,**compare(ref,dest/row['image'])})
        with (dest/'comparison-to-reject256.csv').open('w',newline='') as f:
            writer=csv.DictWriter(f,fieldnames=list(metrics[0]));writer.writeheader();writer.writerows(metrics)
    print('PASS: captures completed. Compare images visually; reject256 is NOT ground truth. No FPS measured.',dest)


if __name__=='__main__':
    try:main()
    except (OSError,ValueError,RuntimeError) as e:
        print('ERROR:',e,file=sys.stderr);sys.exit(1)
