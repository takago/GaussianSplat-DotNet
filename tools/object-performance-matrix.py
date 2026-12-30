#!/usr/bin/env python3
"""Sequential desktop fixed-Object sweeps using an existing quality matrix manifest.
Uses same model/budget/radius/guard/resolution; simulator frame intervals, not Quest timing.
"""
import argparse
import csv
import json
import math
from pathlib import Path
import runpy
import subprocess
import sys

M=runpy.run_path(str(Path(__file__).with_name('object-quality-matrix.py')))
ROOT=M['ROOT']; sha256=M['sha256']; dump=M['dump']; write_csv=M['write_csv']; run_process=M['run_process']
VIEWS={'side','oblique','face','side_yaw90','near_side','near_oblique','near_face','far_face','orbit','near_orbit','side_repeat'}


def validate(path, n, width=None, height=None, radius=None):
    with path.open() as f: rows=list(csv.DictReader(f))
    if len(rows)!=len(VIEWS) or {r['view'] for r in rows}!=VIEWS: raise ValueError('Incomplete sweep')
    for r in rows:
        if int(r['n'])!=n or int(r['frames'])<1 or r['async_sort']!='1' or r['no_draw']!='0': raise ValueError('Invalid sweep configuration')
        if width is not None and (int(r['requested_width'])!=width or int(r['requested_height'])!=height or not math.isclose(float(r['radius_sigma']),radius) or r['tight_bounds']!='1'): raise ValueError('Sweep settings differ')
        if any(not math.isfinite(float(r[k])) or float(r[k])<=0 for k in ('fps','frame_p95_ms','frame_p99_ms','seconds')): raise ValueError('Invalid sweep metrics')
    with Path(str(path)+'.frames.csv').open() as f:
        frames=list(csv.DictReader(f))
    if len(frames)!=sum(int(r['frames']) for r in rows): raise ValueError('Incomplete frame CSV')
    return rows


def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('quality_dir',type=Path);p.add_argument('--modes',nargs='+',choices=[m for m in M['MODES'] if m not in ('Dynamic','FixedScreenArea')]);p.add_argument('--timeout',type=int,default=300)
    a=p.parse_args();root=a.quality_dir.resolve();manifest=json.loads((root/'manifest.json').read_text());s=manifest['settings']; quality=json.loads((root/'summary.json').read_text())
    if quality['errors'] or quality['completed']!=quality['expected']: raise ValueError('Quality matrix not complete')
    binary=ROOT/'samples/StereoKit.Viewer/bin/Release/net10.0';files=[binary/'Viewer.dll',binary/'GaussianSplat.Core.dll',binary/'GaussianSplat.StereoKit.dll']+sorted((binary/'Assets').glob('gaussian*.sks'))
    if {f.name:sha256(f) for f in files}!={k:v for k,v in manifest['fingerprint'].items() if k!='matrix_script'}: raise ValueError('Build differs from quality matrix')
    if sha256(ROOT/'tools/object-quality-matrix.py')!=manifest['fingerprint']['matrix_script']: raise ValueError('Quality script differs from manifest')
    if any(sha256(Path(m['path']))!=m['sha256'] for m in s['models']): raise ValueError('Model hash differs')
    modes=a.modes or [m for m in s['modes'] if m not in ('Dynamic','FixedScreenArea')]
    modes=list(dict.fromkeys(modes))
    if not modes or not set(modes)<=set(s['modes']): raise ValueError('Modes must be in quality matrix')
    dest=root/'performance';dest.mkdir(exist_ok=True);rows=[];summary=[];errors=[]
    for mi,m in enumerate(s['models'],1):
        name=f'{mi:02d}-{Path(m["path"]).stem}'
        for radius in s['radii']:
            for guard in s['guards']:
                for n in s['counts']:
                    for mode in modes:
                        label=f'{name} {n} {mode} {radius:g} {guard}';d=dest/f'm{mi:02d}'/f'r{radius:g}-{guard}'/f'{n}-{mode}';d.mkdir(parents=True,exist_ok=True)
                        path=d/'sweep.csv';frame=Path(str(path)+'.frames.csv');log=d/'sweep.log';done=d/'done.json'
                        try:
                            with (root/'comparison.csv').open() as f:
                                counts={int(r['N']) for r in csv.DictReader(f) if r['model']==name and r['mode']==mode and int(r['budget'])==n and float(r['radius'])==radius and r['guard']==guard}
                            if len(counts)!=1: raise ValueError('No consistent quality count')
                            count=counts.pop();key=dict(settings=s,fingerprint=manifest['fingerprint'],script=sha256(Path(__file__)),mode=mode,count=count)
                            cached=False
                            if all(p.is_file() for p in (done,path,frame,log)):
                                try:
                                    cached=json.loads(done.read_text())==dict(key=key,files={p.name:sha256(p) for p in (path,frame,log)})
                                    if cached: data=validate(path,count,s['width'],s['height'],radius)
                                except (ValueError,OSError,KeyError):cached=False
                            if not cached:
                                for f in (path,frame,log,done):f.unlink(missing_ok=True)
                                print('Sweep:',label,flush=True)
                                run_process([str(ROOT/'run.sh'),'--object-sweep',m['path'],mode,str(n),str(radius),'0',str(path),'black',guard,'0','1',str(s['width']),str(s['height'])],log,a.timeout)
                                data=validate(path,count,s['width'],s['height'],radius)
                                dump(done,dict(key=key,files={p.name:sha256(p) for p in (path,frame,log)}))
                            prefix=dict(model=name,mode=mode,budget=n,radius=radius,guard=guard)
                            rows.extend(dict(prefix,**r) for r in data)
                            orbit=next(r for r in data if r['view']=='orbit');near=next(r for r in data if r['view']=='near_orbit')
                            summary.append(dict(prefix,n=count,orbit_fps=float(orbit['fps']),orbit_p95_ms=float(orbit['frame_p95_ms']),orbit_p99_ms=float(orbit['frame_p99_ms']),near_orbit_fps=float(near['fps']),near_orbit_p95_ms=float(near['frame_p95_ms']),near_orbit_p99_ms=float(near['frame_p99_ms']),worst_view_p95_ms=max(float(r['frame_p95_ms']) for r in data)))
                        except (ValueError,OSError,KeyError,RuntimeError,subprocess.TimeoutExpired) as e:errors.append(f'{label}: {e}')
                        write_csv(dest/'comparison.csv',rows);write_csv(dest/'summary.csv',summary);dump(dest/'summary.json',dict(groups=summary,errors=errors))
    print(f'Performance: {len(summary)} sweeps, {len(errors)} errors; {dest}/summary.csv',flush=True)
    return 1 if errors else 0

if __name__=='__main__':
    try:sys.exit(main())
    except (ValueError,OSError,KeyError,RuntimeError) as e:print('ERROR:',e,file=sys.stderr);sys.exit(1)
