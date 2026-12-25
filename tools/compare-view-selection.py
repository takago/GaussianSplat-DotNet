#!/usr/bin/env python3
"""Compare C# Screen Area with the unmodified Python oracle, without GPU calls."""
import argparse
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import time

import numpy as np

ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location('view_selection', ROOT / 'tools/view-selection.py')
v = importlib.util.module_from_spec(spec)
spec.loader.exec_module(v)


def fixture(directory):
    # Include behind/oversized/offscreen/transparent, zero quaternion, tie, and clipped splats.
    rng = np.random.default_rng(42)
    records = np.zeros(12008, dtype=v.DT)
    records['p'][:8] = [[0,0,2],[0,0,2],[0,0,-1],[0,0,2],[30,0,2],[0,0,2],[1.3,0,2],[0,0,4]]
    records['s'][:8] = .1
    records['s'][3] = 10
    records['rgba'][:8] = 255
    records['rgba'][5,3] = 0
    records['q'][:8] = [255,128,128,128]
    records['q'][7] = 128
    records['p'][8:] = rng.uniform([-5,-3,.3], [5,3,15], size=(12000,3))
    records['s'][8:] = np.exp(rng.uniform(-5,-.8,size=(12000,3)))
    records['rgba'][8:] = rng.integers(0,256,size=(12000,4),dtype=np.uint8)
    records['q'][8:] = rng.integers(0,256,size=(12000,4),dtype=np.uint8)
    cam = dict(width=640,height=480,fx=500,fy=510,position=[0,0,0],rotation=[[1,0,0],[0,1,0],[0,0,1]])
    angle = .21
    c,s = np.cos(angle),np.sin(angle)
    cam2 = dict(cam,position=[.6,-.1,.1],rotation=[[c,0,s],[0,1,0],[-s,0,c]])
    model = directory/'synthetic.splat'; records.tofile(model)
    cams = directory/'synthetic.json'; cams.write_text(json.dumps([cam,cam2]))
    return model,cams


def run_case(command, model, cams, index, count, radius, fraction, dest, minimum):
    records = np.memmap(model,dtype=v.DT,mode='r')
    camera = json.loads(cams.read_text())[index]
    t = time.perf_counter()
    features = v.projected(records,camera,fraction,radius)
    expected = v.select(features,count,'screen-area').astype('<i4')
    python_ms = (time.perf_counter()-t)*1000
    output = dest/f'{model.stem}-cam{index}-n{count}-r{radius}.splat'
    args = [*command,str(model),'--cameras',str(cams),'--camera-index',str(index),'--count',str(count),
            '--radius',str(radius),'--max-sigma-fraction',str(fraction),'--output',str(output),'--include-ids','true']
    proc = subprocess.run(args,capture_output=True,text=True)
    if proc.returncode:
        raise RuntimeError(f"C# selection failed ({proc.returncode}): {proc.stderr}")
    report = json.loads(proc.stdout)
    actual = np.asarray(report.pop('source_ids'),dtype='<i4')
    if len(actual) != min(count,report['eligible_count']) or len(actual) == 0 or np.any(actual < 0) or np.any(actual >= len(records)) or np.any(np.diff(actual)<=0):
        raise AssertionError('Invalid count or source ID ordering')
    if output.read_bytes() != records[actual].tobytes():
        raise AssertionError('C# export changed source record bytes')
    if hashlib.sha256(actual.tobytes()).hexdigest() != report['id_sha256']:
        raise AssertionError('ID digest mismatch')
    common = len(np.intersect1d(expected,actual,assume_unique=True))
    overlap = common / max(len(expected),len(actual))
    result = dict(**report,python_eligible=len(features[0]),python_selected=len(expected),python_ms=python_ms,
                  overlap=overlap,exact_ids=bool(np.array_equal(expected,actual)))
    print(json.dumps(result),flush=True)
    if overlap < minimum:
        raise AssertionError(f'Selection overlap {overlap:.6f} below {minimum:.6f}')
    # Refuse to overwrite existing outputs (and leave bytes untouched).
    before = hashlib.sha256(output.read_bytes()).digest()
    duplicate = subprocess.run(args,capture_output=True,text=True)
    if duplicate.returncode == 0 or hashlib.sha256(output.read_bytes()).digest()!=before:
        raise AssertionError('Existing output was overwritten')
    return result


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('model',nargs='?',type=Path)
    p.add_argument('--cameras',type=Path)
    p.add_argument('--camera-indices',nargs='+',type=int,default=[0])
    p.add_argument('--counts',nargs='+',type=int,default=[50000])
    p.add_argument('--radii',nargs='+',type=float,default=[2,3])
    p.add_argument('--fraction',type=float,default=.2)
    p.add_argument('--min-overlap',type=float,default=.999)
    a = p.parse_args()
    if bool(a.model)!=bool(a.cameras) or not 0<a.min_overlap<=1 or not 0<a.fraction<=1 or min(a.counts)<1 or max(a.counts)>v.LIMIT or min(a.camera_indices)<0 or any(not 1<=r<=3 for r in a.radii):
        p.error('Invalid arguments or missing --cameras')
    dotnet = os.environ.get('DOTNET','dotnet')
    if not shutil.which(dotnet): dotnet = str(Path.home()/'.dotnet/dotnet')
    if not shutil.which(dotnet): p.error('.NET 10 SDK not found; set DOTNET')
    project = ROOT/'tools/ViewSelect/ViewSelect.csproj'
    subprocess.run([dotnet,'build','-c','Release',str(project)],check=True)
    command = [dotnet,str(project.parent/'bin/Release/net10.0/ViewSelect.dll')]
    logs = ROOT/'test-logs'; logs.mkdir(exist_ok=True)
    dest = Path(tempfile.mkdtemp(prefix='csharp-view-selection-',dir=logs))
    print('Output:',dest,flush=True)
    model,cams = fixture(dest)
    results = []
    # Known tie must retain both identical IDs with full eligible budget; small cap and both views test ranking.
    for index in [0,1]:
        for count in [100,1000,len(np.memmap(model,dtype=v.DT,mode='r'))]:
            for radius in [2,3]:
                results.append(run_case(command,model,cams,index,count,radius,.2,dest,1.0))
    # Explicit tie at the selection boundary; lower original ID must win.
    tie = dest/'tie.splat'; np.memmap(model,dtype=v.DT,mode='r')[:2].tofile(tie)
    results.append(run_case(command,tie,cams,0,1,2,.2,dest,1.0))
    # No eligible, invalid scale even when transparent, truncated input: no output on failure.
    for name,records in [('invisible',np.memmap(model,dtype=v.DT,mode='r')[[2,5]]),
                         ('invalid',np.memmap(model,dtype=v.DT,mode='r')[[5]].copy())]:
        if name=='invalid': records['s'][0,0]=0
        bad=dest/f'{name}.splat'; records.tofile(bad)
        output=dest/f'{name}-out.splat'
        proc=subprocess.run([*command,str(bad),'--cameras',str(cams),'--output',str(output),'--count','1'],capture_output=True,text=True)
        if proc.returncode==0 or output.exists(): raise AssertionError(f'{name} input accepted')
    bad=dest/'truncated.splat'; bad.write_bytes(b'\0'*31)
    proc=subprocess.run([*command,str(bad),'--cameras',str(cams),'--output',str(dest/'truncated-out.splat'),'--count','1'],capture_output=True,text=True)
    if proc.returncode==0 or (dest/'truncated-out.splat').exists(): raise AssertionError('Truncated input accepted')
    if a.model:
        model,cams=a.model.resolve(strict=True),a.cameras.resolve(strict=True)
        real_dest=dest/"model"; real_dest.mkdir()
        for index in dict.fromkeys(a.camera_indices):
            for count in dict.fromkeys(a.counts):
                for radius in dict.fromkeys(a.radii):
                    results.append(run_case(command,model,cams,index,count,radius,a.fraction,real_dest,a.min_overlap))
    (dest/'comparison.json').write_text(json.dumps(results,indent=2)+'\n')
    print(f'PASS: {len(results)} selection comparisons; no renderer/FPS tests. {dest}')

if __name__=='__main__': main()
