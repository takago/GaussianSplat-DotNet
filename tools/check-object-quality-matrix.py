#!/usr/bin/env python3
"""Offline metrics and automation regression; fake captures, no StereoKit/GPU."""
import importlib.util
from pathlib import Path
import sys
import tempfile
import os
import json
import numpy as np

path=Path(__file__).with_name('object-quality-matrix.py')
spec=importlib.util.spec_from_file_location('matrix',path);m=importlib.util.module_from_spec(spec);spec.loader.exec_module(m)

# Black/white synthetic object. Same gap count but central vs edge distribution.
h=w=64
mask=np.zeros((h,w),bool);mask[4:60,4:60]=True
rb=np.zeros((h,w,3),np.float32);rw=np.ones_like(rb);rw[mask]=0
for y,x,kind in [(26,26,'center'),(8,8,'edge')]:
    cw=rw.copy();cw[y:y+8,x:x+8]=1
    a,t,overlay=m.metrics(rb,rw,rb,cw)
    assert a['all_gap_pixels']==64 and a['all_ref_pixels']==56**2
    assert a[kind+'_gap_pixels']==64 and a['center_gap_pixels']==(64 if kind=='center' else 0)
    assert a['interior_gap_pixels']==64 and sum(z['gap_pixels'] for z in t)==64
    assert len(t)==64 and np.all(overlay[y,x]==([255,180,0] if kind=='center' else [255,45,35]))
a,_,_=m.metrics(rb,rw,rb,rw);assert a['all_gap_fraction']==0 and a['psnr_white_db']=='inf' and a['silhouette_proxy_iou']==1
expanded=rw.copy();expanded[:4]=0
a,_,_=m.metrics(rb,rw,rb,expanded);assert a['false_coverage_fraction']>0 and a['all_gap_fraction']==0
blank=np.ones_like(rb);a,_,_=m.metrics(rb,blank,rb,blank);assert a['all_gap_fraction'] is None

with tempfile.TemporaryDirectory() as td:
    root=Path(td);m.ROOT=root
    b=root/'samples/Viewer/bin/Release/net10.0';(b/'Assets').mkdir(parents=True)
    for name in ('Viewer.dll','GaussianSplat.Core.dll','GaussianSplat.StereoKit.dll','Assets/gaussian.sks'):(b/name).write_bytes(b'fake')
    # Fake runner writes diagnostic PPM/log with fixed 64 opaque reference pixels;
    # it is invoked as a real child process to exercise orchestration and resume.
    runner=root/'run.sh'
    runner.write_text('''#!/usr/bin/env python3
import sys,pathlib
_,model,mode,budget,radius,yaw,output,bg,guard,pitch,distance,w,h=sys.argv[1:]
w,h=int(w),int(h); n=100 if mode=='Full' else int(budget)
img=bytearray([255 if bg=='white' else 0])*(w*h*3)
for y in range(20,40):
 for x in range(20,40):
  if mode=='Full' or x<30: img[(y*w+x)*3:(y*w+x)*3+3]=b'\\0\\0\\0'
pathlib.Path(output).write_bytes(f'P6\\n{w} {h}\\n255\\n'.encode()+img)
print(f'ObjectCapture mode={mode} yaw={yaw} source=100 valid=100 N={n} eligible=100 select_ms=1.00 model_ms=2.00 radius={radius} guard={guard=="reject20"} background={bg} norm_center=<0, 0, 0> norm_scale=1 load_ms=3.00 pitch={pitch} distance_factor={distance}')
print('ObjectCaptureSetup renderer_ms=4.00 data_upload_ms=5.00 managed_bytes=1234')
print(f'Reference view: {w}x{h} N={n} submitted={n} cull=0.00 ms sort=6.00 ms upload=7.00 ms; {output}')
''');runner.chmod(0o755)
    model=root/'fixture.splat';model.write_bytes(b'0'*3200)
    dest=root/'output';os.environ['DISPLAY']=':fake'
    args=[str(path),str(model),'--out',str(dest),'--no-build','--views','0,0,1','--counts','50','--modes','SurfaceArea','--width','320','--height','240']
    sys.argv=args;assert m.main()==0
    result=json.loads((dest/'summary.json').read_text());assert result['completed']==1 and not result['errors']
    assert result['groups'][0]['all_gap_fraction_mean']==.5
    assert (dest/'index.html').exists() and len(list(dest.rglob('*.png')))==5
    first=next(dest.rglob('black.json'));stamp=first.stat().st_mtime_ns
    sys.argv=args+['--resume'];assert m.main()==0 and first.stat().st_mtime_ns==stamp
    # Tamper with a cached image: resume must rerender that capture.
    first.with_suffix('.ppm').write_bytes(b'bad');sys.argv=args+['--resume'];assert m.main()==0
    assert first.stat().st_mtime_ns!=stamp
    # Verify all dev2 candidate names flow through the actual matrix CLI/runner.
    dev2=root/'dev2';sys.argv=[str(path),str(model),'--out',str(dev2),'--no-build','--views','0,0,1','--counts','50','--modes','SurfaceArea','SpatialSurfaceArea','LocalCoverage','LocalCoverageFine','--width','320','--height','240']
    assert m.main()==0
    summary=json.loads((dev2/'summary.json').read_text());assert summary['completed']==4 and not summary['errors']
    assert {g['mode'] for g in summary['groups']}=={'SurfaceArea','SpatialSurfaceArea','LocalCoverage','LocalCoverageFine'}
    # dev3 names travel through the same capture and metrics pipeline.
    dev3=root/'dev3'; modes=m.MODES[-6:]
    sys.argv=[str(path),str(model),'--out',str(dev3),'--no-build','--views','0,0,1','--counts','50','--modes',*modes,'--width','320','--height','240']
    assert m.main()==0
    summary=json.loads((dev3/'summary.json').read_text());assert summary['completed']==6 and not summary['errors']
    assert {g['mode'] for g in summary['groups']}==set(modes)
    # Refuse resume if source content changes.
    sys.argv=args+['--resume']
    model.write_bytes(b'1'*3200)
    try:m.main()
    except ValueError as e:assert 'hash differ' in str(e)
    else:raise AssertionError('Resume accepted different input')
print('PASS: central/peripheral/interior metrics, tile counts, PNG/report, fake-process capture, resume and source hash rejection (not GPU).')
