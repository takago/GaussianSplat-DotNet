#!/usr/bin/env python3
"""Compare central-priority Scene policies, using reference cameras where available."""
import argparse
import copy
import csv
import json
import math
import os
from pathlib import Path
import runpy
import subprocess
import sys

D=runpy.run_path(str(Path(__file__).with_name('dev11-evaluate.py')))
M=D['M'];ROOT=D['ROOT'];run=D['run'];write=D['write'];archive=D['ARCHIVE']
MODES=['Dynamic','LiveWeight2','LiveWeight4','LiveWeight8','LiveCenterFirst50','LiveCenterFirst75','LiveCenterFirst90','LiveRoundedRect','LiveAdaptiveRoundedRect']
LIVE=['ScreenArea','Weight2','Weight4','Weight8','CenterFirst50','CenterFirst75','CenterFirst90','RoundedRect','AdaptiveRoundedRect']

def read_cameras(path):
    path=path.resolve(strict=True)
    if path.stat().st_size>16*1024*1024:raise ValueError('Camera JSON too large')
    cams=json.loads(path.read_text())
    if not isinstance(cams,list) or not 0<len(cams)<=10000:raise ValueError('Expected 3DGS camera array')
    return cams


def yaw_cameras(camera,yaws):
    """Local rotation about camera down axis; keep source position/intrinsics."""
    import numpy as np
    rotation=np.asarray(camera['rotation'],dtype=float)
    if rotation.shape!=(3,3) or not np.allclose(rotation.T@rotation,np.eye(3),atol=.005) or np.linalg.det(rotation)<.99:raise ValueError('Invalid camera rotation')
    result=[]
    for i,yaw in enumerate(yaws):
        c=copy.deepcopy(camera);r=math.radians(yaw);co,si=math.cos(r),math.sin(r)
        c.update(id=i,img_name=f'source-yaw-{yaw:g}',rotation=(rotation@np.array([[co,0,si],[0,1,0],[-si,0,co]])).tolist())
        result.append(c)
    return result


def choose_indices(cams):return list(dict.fromkeys([0,len(cams)//2,len(cams)-1]))


def dimensions(c):
    # Preserve camera aspect ratio, use moderate capture resolution.
    w,h=int(c['width']),int(c['height'])
    if w<=0 or h<=0:raise ValueError('Invalid camera dimensions')
    scale=min(1024/w,800/h)
    return max(320,round(w*scale)),max(240,round(h*scale))


def collect(out):
    rows=[]
    for label in ('test-room','real-room','train'):
        path=out/label/'matched-scene-comparison.csv'
        if not path.is_file():continue
        with path.open() as f:rs=list(csv.DictReader(f))
        for row in rs:
            if row['subset']!='exact_budget':continue
            base=next((b for b in rs if b['subset']==row['subset'] and b['budget']==row['budget'] and b['mode']=='LiveWeight2'),None)
            if not base:continue
            def diff(k):return float(row[k])-float(base[k]) if row.get(k) and base.get(k) else None
            rows.append(dict(scene=label,**row,delta_center_vs_weight2=diff('center_gap_fraction_mean'),delta_edge_vs_weight2=diff('edge_gap_fraction_mean'),delta_center_iou_vs_weight2=diff('center_iou_mean')))
    write(out/'central-comparison.csv',rows)
    return rows


def main():
    p=argparse.ArgumentParser(description=__doc__)
    for key in ('test-room','real-room','train','test-room-cameras','out'):p.add_argument('--'+key,type=Path,required=True)
    p.add_argument('--real-room-cameras',type=Path);p.add_argument('--train-cameras',type=Path,default=ROOT/'samples/ViewCheck/train.cameras.json')
    p.add_argument('--real-room-views',nargs='+',default=['0,0,0,0,0','90,0,0,0,0','180,0,0,0,0','270,0,0,0,0'],help='Hypothetical source poses yaw,pitch,x,y,z; use real camera JSON if available')
    p.add_argument('--counts',nargs='+',type=int,default=[50000]);p.add_argument('--test-yaws',nargs='+',type=float,default=[0,-45,45]);p.add_argument('--modes',nargs='+',choices=MODES,default=MODES)
    p.add_argument('--live-modes',nargs='+',choices=LIVE,default=[],help='Optional live timing for selected modes, using first camera; no pixel capture')
    p.add_argument('--seconds',type=float,default=6);p.add_argument('--timeout',type=int,default=300)
    p.add_argument('--skip-static',action='store_true');p.add_argument('--no-build',action='store_true');p.add_argument('--plan',action='store_true')
    a=p.parse_args();out=a.out.resolve();counts=list(dict.fromkeys(a.counts));modes=list(dict.fromkeys(a.modes));live=list(dict.fromkeys(a.live_modes))
    if any(not 1<=n<=300000 for n in counts) or not 4<=a.seconds<=120 or a.timeout<1 or any(not math.isfinite(y) or abs(y)>180 for y in a.test_yaws):p.error('Invalid count, duration, yaw or timeout')
    if a.skip_static and not live:p.error('--skip-static requires --live-modes')
    if not a.skip_static and 'LiveWeight2' not in modes:p.error('Include LiveWeight2 for comparison')
    meta={label:M['model_meta'](path) for label,path in [('test-room',a.test_room),('real-room',a.real_room),('train',a.train)]}
    if len({m['path'] for m in meta.values()})!=3:p.error('Specify three different models')
    test=read_cameras(a.test_room_cameras);derived=yaw_cameras(test[0],list(dict.fromkeys(a.test_yaws)));train=read_cameras(a.train_cameras)
    real=read_cameras(a.real_room_cameras) if a.real_room_cameras else None
    if real is None:
        print('WARNING: real-room origin views are hypotheses. Inspect Full images; use --real-room-cameras for verified poses.',flush=True)
        for view in a.real_room_views:
            v=list(map(float,view.split(',')))
            if len(v)!=5 or not all(math.isfinite(x) for x in v) or abs(v[1])>80:raise ValueError('Invalid real-room view')
    configs=[('test-room',out/'test-room-derived.cameras.json',list(range(len(derived))),dimensions(derived[0])),('real-room',a.real_room_cameras.resolve() if real else None,choose_indices(real) if real else [],dimensions(real[0]) if real else (1024,640)),('train',a.train_cameras.resolve(),choose_indices(train),dimensions(train[0]))]
    static=[];cases=[]
    for label,cam,idx,(w,h) in configs:
        if not a.skip_static:
            cmd=[sys.executable,str(ROOT/'tools/object-quality-matrix.py'),meta[label]['path'],'--out',str(out/label),'--kind','scene','--counts',*map(str,counts),'--modes',*modes,'--radii','2','--guards','reject20','--width',str(w),'--height',str(h),'--timeout',str(a.timeout),'--no-build']
            cmd+=['--scene-cameras',str(cam),'--camera-indices',*map(str,idx)] if cam else ['--views',*a.real_room_views]
            static.append((label,cmd))
        for n in counts:
            for mode in live:
                if not cam:continue # do not time a guessed real-room camera
                path=out/'live'/f'{label}-{n}-{mode}.csv'
                cmd=[str(ROOT/'run.sh'),'--scene-live-sweep',meta[label]['path'],mode,str(n),str(path),str(w),str(h),str(a.seconds),'train' if label=='train' else 'room',str(cam),str(idx[0])]
                cases.append((label,n,mode,path,cmd))
    plan=dict(models=meta,source_camera=str(a.test_room_cameras.resolve()),source_camera_sha256=D['sha'](a.test_room_cameras),train_camera=str(a.train_cameras.resolve()),train_camera_sha256=D['sha'](a.train_cameras),real_room_camera=str(a.real_room_cameras.resolve()) if real else None,real_room_camera_sha256=D['sha'](a.real_room_cameras) if real else None,real_room_guessed=real is None,derived_cameras=derived,counts=counts,static=[c for _,c in static],live=[c[-1] for c in cases])
    if a.plan:print(json.dumps(plan,indent=2));return 0
    if out.exists():p.error('Output exists; use a new path')
    if not (os.environ.get('DISPLAY') or os.environ.get('WAYLAND_DISPLAY')):p.error('Graphical Linux session required')
    out.mkdir(parents=True);(out/'live').mkdir();(out/'test-room-derived.cameras.json').write_text(json.dumps(derived,indent=2)+'\n');(out/'environment.json').write_text(json.dumps(plan,indent=2)+'\n')
    errors=[];rows=[];completed=[]
    try:
        if not a.no_build:run(['make','build'],out/'build.log',1200)
        binary=ROOT/'samples/StereoKit.Viewer/bin/Release/net10.0';files=[binary/x for x in ('Viewer.dll','GaussianSplat.Core.dll','GaussianSplat.StereoKit.dll')]+sorted((binary/'Assets').glob('gaussian*.sks'))
        if len(files)<4:raise ValueError('Missing shader; make build')
        (out/'binary-fingerprint.json').write_text(json.dumps({f.name:D['sha'](f) for f in files},indent=2)+'\n')
        for label,cmd in static:
            print('Static:',label,flush=True)
            with (out/f'{label}-matrix.log').open('w') as f:rc=subprocess.call(cmd,cwd=ROOT,stdout=f,stderr=subprocess.STDOUT)
            if rc:errors.append(f'{label}: matrix exit {rc}')
            else:completed.append(label)
        collect(out)
        for label,n,mode,path,cmd in cases:
            print('Live:',path.stem,flush=True);log=path.with_suffix('.log')
            try:run(cmd,log,max(a.timeout,math.ceil(5*a.seconds+90)));rows.extend(D['summarize'](path,log,label,n,mode))
            except (OSError,ValueError,KeyError,RuntimeError,subprocess.TimeoutExpired) as e:errors.append(f'{path.stem}: {e}')
            write(out/'live-summary.csv',rows)
    except (OSError,ValueError,KeyError,RuntimeError,subprocess.TimeoutExpired) as e:errors.append(str(e))
    finally:
        (out/'run-status.json').write_text(json.dumps(dict(errors=errors,completed_static=completed,expected_static=len(static),expected_live=len(cases),completed_live=sum(r['phase']=='all' for r in rows),note='No ranking for unverified views; inspect Full images. Live timing has no temporal pixel metric.'),indent=2)+'\n')
        archive(out)
    return 1 if errors or len(completed)!=len(static) or sum(r['phase']=='all' for r in rows)!=len(cases) else 0

if __name__=='__main__':
    try:sys.exit(main())
    except (OSError,ValueError,KeyError) as e:print('ERROR:',e,file=sys.stderr);sys.exit(1)
