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
command,model,mode,budget,radius,yaw,output,bg,guard,pitch,distance,w,h,*extra=sys.argv[1:]
w,h=int(w),int(h); n=100 if mode=='Full' else int(budget)
img=bytearray([255 if bg=='white' else 0])*(w*h*3)
for y in range(20,40):
 for x in range(20,40):
  if mode=='Full' or x<30: img[(y*w+x)*3:(y*w+x)*3+3]=b'\\0\\0\\0'
pathlib.Path(output).write_bytes(f'P6\\n{w} {h}\\n255\\n'.encode()+img)
print(f'ObjectCapture mode={mode} yaw={yaw} source=100 valid=100 N={n} eligible=100 select_ms=1.00 model_ms=2.00 radius={radius} guard={guard=="reject20"} background={bg} norm_center=<0, 0, 0> norm_scale=1 load_ms=3.00 pitch={pitch} distance_factor={distance}')
if command=='--scene-capture':
 x,y,z,size=extra
 print(f'SceneCapture source_x={x} source_y={y} source_z={z} scene_size={size} near=.05 far=200 inside_bounds=True')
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
    # Scene captures must carry explicit source coordinates; no orbit or Object sweep.
    scene=root/'scene';sys.argv=[str(path),str(model),'--kind','scene','--out',str(scene),'--no-build','--views','90,0,0.5,0,0','--counts','50','--modes','Dynamic','--width','320','--height','240']
    assert m.main()==0
    manifest=json.loads((scene/'manifest.json').read_text());assert manifest['settings']['kind']=='scene' and manifest['settings']['guards']==['reject20']
    import csv
    with (scene/'comparison.csv').open() as f:row=next(csv.DictReader(f))
    assert float(row['source_x'])==.5 and row['inside_bounds']=='True' and row['distance_factor']==''
    assert 'Scene interior quality matrix' in (scene/'index.html').read_text()
    # Object rank must not favor center holes over whole-reference coverage.
    rankdir=root/'rank';rankdir.mkdir()
    m.dump(rankdir/'manifest.json',dict(settings=dict(kind='object',views=[[0,0,1]],modes=['SurfaceArea','LocalCoverageFine'])))
    ref=dict(model='fixture',budget=50000,radius=2,guard='none',N=50000,valid=100000,ref_background_signal_pixels=100,candidate_background_signal_pixels=100,interior_gap_fraction=.1,tile_gap_gt_05_fraction=.2,silhouette_proxy_iou=.9,false_coverage_fraction=.01,sensitivity_mae=.1,select_ms=1,model_ms=1,peak_rss_kib=1,psnr_black_db=30,psnr_white_db=30,view='v',ref_png='',candidate_png='',white_png='',overlay_png='',tiles_png='')
    rows=[dict(ref,mode='SurfaceArea',all_gap_fraction=.2,center_gap_fraction=.01),dict(ref,mode='LocalCoverageFine',all_gap_fraction=.1,center_gap_fraction=.3)]
    m.report(rankdir,rows,[],2)
    groups=json.loads((rankdir/'summary.json').read_text())['groups'];assert {g['mode']:g['quality_rank'] for g in groups}=={'SurfaceArea':2,'LocalCoverageFine':1}
    # A lower-count mode can be compared against actual SurfaceArea 100k, with signed deltas.
    crossdir=root/'cross';crossdir.mkdir();m.dump(crossdir/'manifest.json',dict(settings=dict(kind='object',views=[[0,0,1]],modes=['SurfaceArea','LocalCoverageFine'])))
    m.report(crossdir,[dict(rows[0],budget=100000,N=100000),rows[1]],[],2)
    with (crossdir/'budget-comparison.csv').open() as f:cross=list(csv.DictReader(f))
    candidate=next(v for v in cross if v['mode']=='LocalCoverageFine')
    assert int(candidate['reference_budget'])==100000 and abs(float(candidate['delta_vs_surface100k_all_gap_fraction_mean'])+.1)<1e-9
    # Refuse resume if source content changes.
    sys.argv=args+['--resume']
    model.write_bytes(b'1'*3200)
    try:m.main()
    except ValueError as e:assert 'hash differ' in str(e)
    else:raise AssertionError('Resume accepted different input')
print('PASS: central/peripheral/interior metrics, tile counts, PNG/report, fake-process capture, resume and source hash rejection (not GPU).')
