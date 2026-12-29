#!/usr/bin/env python3
"""Compare the same experimental Scene modes on room and train independently."""
import argparse
import csv
import json
from pathlib import Path
import subprocess
import sys

ROOT=Path(__file__).resolve().parents[1]
MATRIX=ROOT/'tools/object-quality-matrix.py'
MODES=['Dynamic','CostZero','CostHigh','CenterWeighted','TileCoverage','CenterTileCoverage','CenterTileCoverageFine']


def regression(dest):
    """Signed per-view deltas vs Dynamic; no quality/performance approval implied."""
    path=dest/'comparison.csv'
    if not path.is_file():return False
    with path.open() as f:rows=list(csv.DictReader(f))
    if not rows:return False
    keys=('model','budget','radius','guard','view')
    key=lambda r:tuple(r[k] for k in keys)
    baseline={key(r):r for r in rows if r['mode']=='Dynamic'}
    metrics=('center_gap_fraction','all_gap_fraction','tile_gap_gt_05_fraction','sensitivity_mae','false_coverage_fraction','psnr_black_db','psnr_white_db','select_ms','peak_rss_kib')
    results=[]
    for r in rows:
        if r['mode']=='Dynamic':continue
        b=baseline.get(key(r)); q={k:r.get(k) for k in (*keys,'mode','N','reference_camera_index')}
        q['baseline_N']=b['N'] if b else None
        q['status']='missing_baseline' if not b else 'unequal_count' if b['N']!=r['N'] else 'unverified' if any(not v.get(k) or float(v[k])==0 for v in (b,r) for k in ('ref_background_signal_pixels','candidate_background_signal_pixels')) or any(not v.get(k) for v in (b,r) for k in metrics[:3]) else 'matched'
        for k in metrics:
            q['delta_'+k]=float(r[k])-float(b[k]) if q['status']=='matched' and all(v.get(k) not in (None,'','inf') for v in (b,r)) else None
        results.append(q)
    if not results:return False
    with (dest/'regression-vs-dynamic.csv').open('w',newline='') as f:
        w=csv.DictWriter(f,fieldnames=list(results[0]));w.writeheader();w.writerows(results)
    return True


def commands(a):
    common=['--kind','scene','--profile','quick','--counts',*map(str,a.counts),'--radii','2.0','--guards','reject20','--modes',*getattr(a,'modes',MODES),'--no-build']
    room=[sys.executable,str(MATRIX),str(a.room.resolve()),'--out',str(a.out.resolve()/'room'),*common]
    train=[sys.executable,str(MATRIX),str(a.train.resolve()),'--out',str(a.out.resolve()/'train'),*common,'--scene-cameras',str(a.train_cameras.resolve()),'--width',str(a.train_width),'--height',str(a.train_height)]
    if a.train_indices is not None:train.extend(['--camera-indices',*map(str,a.train_indices)])
    for cmd in (room,train):
        dest=Path(cmd[cmd.index('--out')+1])
        if a.plan:cmd.append('--plan')
        elif a.resume and (dest/'manifest.json').is_file():cmd.append('--resume')
        elif dest.exists():raise ValueError(f'Output exists without resumable manifest: {dest}')
    return room,train


def main(default_modes=None,finish=None):
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('--room',type=Path,required=True);p.add_argument('--train',type=Path,required=True)
    p.add_argument('--train-cameras',type=Path,default=ROOT/'samples/ViewCheck/train.cameras.json')
    p.add_argument('--train-indices',type=int,nargs='+');p.add_argument('--counts',type=int,nargs='+',default=[50000])
    p.add_argument('--train-width',type=int,default=1280);p.add_argument('--train-height',type=int,default=712)
    p.add_argument('--out',type=Path,required=True);p.add_argument('--plan',action='store_true');p.add_argument('--resume',action='store_true');p.add_argument('--no-build',action='store_true')
    p.add_argument('--modes',nargs='+',default=default_modes or MODES)
    a=p.parse_args()
    if 'Dynamic' not in a.modes:p.error('Dynamic control is required')
    if a.room.resolve()==a.train.resolve():p.error('Room and train must be distinct models')
    if not a.plan and not a.resume and a.out.exists():p.error('Output exists; use --resume or a new directory')
    if a.resume and not a.plan and not a.out.is_dir():p.error('Resume requires an existing output directory')
    if a.resume and not a.no_build and not a.plan:p.error('Resume requires --no-build to keep identical binary fingerprints')
    cmds=commands(a)
    # Check both input paths, camera metadata and experiment settings before building or capturing.
    for cmd in cmds:
        check=[v for v in cmd if v!='--resume']
        if '--plan' not in check:check.append('--plan')
        rc=subprocess.call(check,cwd=ROOT)
        if rc:return rc
    if a.plan:return 0
    a.out.mkdir(parents=True,exist_ok=True)
    if not a.no_build:
        with (a.out/'build.log').open('w') as f:
            rc=subprocess.call(['make','build'],cwd=ROOT,stdout=f,stderr=subprocess.STDOUT)
        if rc:print('Build failed; see build.log',file=sys.stderr);return rc
    results={}
    for name,cmd in zip(('room','train'),cmds):
        print(f'=== {name} ===',flush=True)
        rc=subprocess.call(cmd,cwd=ROOT);results[name]=rc
        if name=='train':regression(a.out/'train')
    (a.out/'run-status.json').write_text(json.dumps(results,indent=2)+'\n')
    finish_ok=finish(a.out.resolve(),a.modes) if finish else True
    return 1 if any(results.values()) or not finish_ok else 0

if __name__=='__main__':
    try:sys.exit(main())
    except (OSError,ValueError) as e:print('ERROR:',e,file=sys.stderr);sys.exit(1)
