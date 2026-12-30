#!/usr/bin/env python3
"""dev11: production live Scene A/B/C/D plus existing static quality and Object sweeps."""
import argparse
import csv
import json
import math
import os
from pathlib import Path
import platform
import re
import runpy
import statistics
import subprocess
import sys

M=runpy.run_path(str(Path(__file__).with_name('object-quality-matrix.py')))
ROOT=M['ROOT'];run=M['run_process'];write=M['write_csv'];sha=M['sha256']
ARCHIVE=runpy.run_path(str(Path(__file__).with_name('dev6-evaluate.py')))['archive']
PHASES=('slow_yaw','fast_yaw','translation','reverse_stop','stationary')

def percentile(values,p):
    values=sorted(values);return values[max(0,math.ceil(len(values)*p)-1)]

def summarize(path,log,model,budget,mode):
    with path.open() as f: rows=list(csv.DictReader(f))
    if {r['phase'] for r in rows}!=set(PHASES):raise ValueError('Incomplete live sweep')
    text=log.read_text(errors='replace')
    selections=[dict(re.findall(r'(\w+)=([^\s]+)',line)) for line in text.splitlines() if line.startswith('PrefetchSelection ')]
    valid=[r for r in selections if r.get('current_version')=='True' or r.get('current_version')=='true']
    if not valid or not any(int(r['selected'])>0 for r in valid):raise ValueError('No completed nonempty selection')
    end=[dict(re.findall(r'(\w+)=([^\s]+)',line)) for line in text.splitlines() if line.startswith('LiveSweep ')]
    if len(end)!=1:raise ValueError('Missing live sweep completion')
    result=[]
    for phase in (*PHASES,'all'):
        rr=rows if phase=='all' else [r for r in rows if r['phase']==phase]
        def vals(k):
            v=[float(r[k]) for r in rr]
            if not all(math.isfinite(x) for x in v):raise ValueError('Nonfinite '+k)
            return v
        frames=vals('frame_ms');counts=vals('selected')
        if min(frames)<=0 or min(counts)<0 or max(counts)>budget:raise ValueError('Invalid frame/count')
        d=dict(model=model,budget=budget,mode=mode,phase=phase,frames=len(rr),fps=1000*len(frames)/sum(frames),p50_ms=percentile(frames,.5),p95_ms=percentile(frames,.95),p99_ms=percentile(frames,.99),max_ms=max(frames),min_selected=min(counts),zero_frames=sum(n==0 for n in counts),holding_frames=sum(vals('holding')),mean_keep=statistics.mean(vals('keep')),p95_view_error_deg=percentile(vals('view_error_deg'),.95),max_rss_bytes=max(vals('rss_bytes')),max_managed_bytes=max(vals('managed_bytes')))
        for k in ('updates','discarded','empty','gc0','gc1','gc2','allocated_bytes'):
            d[k+'_delta']=int(rr[-1][k])-int(rr[0][k])
        if phase=='all':
            ms=[float(r['select_ms']) for r in valid]
            d.update(requests=len(valid),select_median_ms=statistics.median(ms),select_p95_ms=percentile(ms,.95),prefetch_requests=sum(int(r['prefetched'])>0 for r in valid),peak_rss_bytes=int(end[0]['peak_rss_bytes']))
        result.append(d)
    return result

def comparisons(rows):
    groups={}
    for r in rows:groups.setdefault((r['model'],r['budget'],r['phase']),{})[r['mode']]=r
    out=[]
    for key,g in groups.items():
        if not {'A','D'}<=g.keys():continue
        a,d=g['A'],g['D'];r=dict(zip(('model','budget','phase'),key),fps_ratio=d['fps']/a['fps'],p95_ratio=d['p95_ms']/a['p95_ms'],p99_ratio=d['p99_ms']/a['p99_ms'],candidate_zero_frames=d['zero_frames'],candidate_holding_frames=d['holding_frames'],rss_delta_bytes=d['max_rss_bytes']-a['max_rss_bytes'])
        r['timing_target_met']=r['fps_ratio']>=.95 and r['p95_ratio']<=1.1 and r['p99_ratio']<=1.1
        if key[-1]=='all':
            r['select_median_ratio']=d['select_median_ms']/a['select_median_ms'] if a['select_median_ms']>0 else None
            r['candidate_prefetch_requests']=d['prefetch_requests']
        out.append(r)
    return out

def main():
    p=argparse.ArgumentParser(description=__doc__)
    for name in ('object','room','train','out'):p.add_argument('--'+name,type=Path,required=True)
    p.add_argument('--train-cameras',type=Path,default=ROOT/'samples/ViewCheck/train.cameras.json');p.add_argument('--train-indices',nargs='+',type=int)
    p.add_argument('--profile',choices=['quick','standard','full'],default='quick');p.add_argument('--counts',nargs='+',type=int)
    p.add_argument('--seconds',type=float,default=6);p.add_argument('--timeout',type=int,default=1200)
    p.add_argument('--plan',action='store_true');p.add_argument('--no-build',action='store_true');p.add_argument('--skip-static',action='store_true');p.add_argument('--skip-object-sweep',action='store_true')
    a=p.parse_args();out=a.out.resolve();counts=list(dict.fromkeys(a.counts or ([50000] if a.profile=='quick' else [30000,50000,75000,100000])))
    if not counts or any(not 1<=n<=300000 for n in counts) or not 4<=a.seconds<=120 or a.timeout<max(60,5*a.seconds+15):p.error('Invalid counts, duration or timeout')
    models={k:M['model_meta'](getattr(a,k)) for k in ('object','room','train')}
    if len({v['path'] for v in models.values()})!=3:p.error('Use three distinct models')
    cameras=a.train_cameras.resolve(strict=True);ncam=len(json.loads(cameras.read_text()))
    indices=list(dict.fromkeys(a.train_indices or ([0,ncam//2,ncam-1] if a.profile=='quick' else list(range(ncam)))))
    if not indices or any(not 0<=i<ncam for i in indices):p.error('Invalid train indices')
    commands=[];matrix=ROOT/'tools/object-quality-matrix.py';profile={'quick':'quick','standard':'standard','full':'extended'}[a.profile]
    if not a.skip_static:
        for kind in ('object','room','train'):
            modes=['SurfaceArea','LocalCoverageFineAdaptive'] if kind=='object' else ['Dynamic','LiveWeight2']
            cmd=[sys.executable,str(matrix),models[kind]['path'],'--out',str(out/kind),'--kind','object' if kind=='object' else 'scene','--profile',profile,'--counts',*map(str,counts),'--modes',*modes,'--radii','2','--guards','none' if kind=='object' else 'reject20','--no-build']
            if kind=='train':cmd+=['--scene-cameras',str(cameras),'--camera-indices',*map(str,indices),'--height','712']
            if kind=='object' and not a.skip_object_sweep:cmd+=['--performance']
            commands.append((kind,cmd))
    cases=[]
    # For quick, use first train camera for live; static regression covers all selected indices.
    for kind in ('room','train'):
        for n in counts:
            for mode in ('A','B','C','D'):
                for idx in ([None] if kind=='room' else indices if a.profile=='full' else indices[:1]):
                    label=f'{kind}-{n}-{mode}'+('' if idx is None else f'-cam{idx}')
                    path=out/'live'/f'{label}.csv'
                    cmd=[str(ROOT/'run.sh'),'--scene-live-sweep',models[kind]['path'],mode,str(n),str(path),'1280','712' if kind=='train' else '800',str(a.seconds),kind]
                    if idx is not None:cmd += [str(cameras),str(idx)]
                    cases.append((kind if idx is None else f'{kind}-cam{idx}',n,mode,path,cmd))
    for label,cmd in commands:
        rc=subprocess.call(cmd+['--plan'],cwd=ROOT)
        if rc:return rc
    if a.plan:
        print(json.dumps(dict(live=[c[-1] for c in cases]),indent=2));return 0
    if out.exists():p.error('Output exists; use a new directory')
    if not (os.environ.get('DISPLAY') or os.environ.get('WAYLAND_DISPLAY')):p.error('Run in graphical Linux session')
    out.mkdir(parents=True);(out/'live').mkdir()
    (out/'environment.json').write_text(json.dumps(dict(platform=platform.platform(),python=platform.python_version(),models=models,cameras=str(cameras),camera_sha256=sha(cameras),indices=indices,profile=a.profile,counts=counts,seconds=a.seconds,static_commands=[c for _,c in commands],live_commands=[c[-1] for c in cases]),indent=2)+'\n')
    errors=[];rows=[]
    try:
        if not a.no_build:run(['make','build'],out/'build.log',max(a.timeout,1200))
        binary=ROOT/'samples/StereoKit.Viewer/bin/Release/net10.0';files=[binary/x for x in ('Viewer.dll','GaussianSplat.Core.dll','GaussianSplat.StereoKit.dll')]+sorted((binary/'Assets').glob('gaussian*.sks'))
        if len(files)<4:raise ValueError('Missing built shader')
        (out/'binary-fingerprint.json').write_text(json.dumps({f.name:sha(f) for f in files},indent=2)+'\n')
        for kind,n,mode,path,cmd in cases:
            print('Live:',path.stem,flush=True);log=path.with_suffix('.log')
            try:run(cmd,log,a.timeout);rows.extend(summarize(path,log,kind,n,mode))
            except (OSError,ValueError,KeyError,RuntimeError,subprocess.TimeoutExpired) as e:errors.append(f'{path.stem}: {e}')
            write(out/'live-summary.csv',rows);write(out/'live-regression.csv',comparisons(rows))
        for label,cmd in commands:
            print('Static/Object:',label,flush=True)
            # Matrix applies its own per-capture timeouts; no outer timeout across all captures.
            with (out/f'{label}-matrix.log').open('w') as f:rc=subprocess.call(cmd,cwd=ROOT,stdout=f,stderr=subprocess.STDOUT)
            if rc:errors.append(f'{label} matrix exit {rc}')
    except (OSError,ValueError,KeyError,RuntimeError,subprocess.TimeoutExpired) as e:errors.append(str(e))
    finally:
        (out/'run-status.json').write_text(json.dumps(dict(errors=errors,expected_live=len(cases),complete_live=sum(r['phase']=='all' for r in rows),note='Static image quality is separate from live timing; temporal pixel quality is not measured.'),indent=2)+'\n')
        ARCHIVE(out)
    return 1 if errors or sum(r['phase']=='all' for r in rows)!=len(cases) else 0

if __name__=='__main__':
    try:sys.exit(main())
    except (OSError,ValueError,KeyError) as e:print('ERROR:',e,file=sys.stderr);sys.exit(1)
