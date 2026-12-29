#!/usr/bin/env python3
"""CPU-only report validation and independent projected-area/scale math checks."""
import csv
from pathlib import Path
import runpy
import tempfile
import numpy as np

root=Path(__file__).parent
m=runpy.run_path(str(root/'dev8-evaluate.py'))
parser=runpy.run_path(str(root/'object-quality-matrix.py'))
with tempfile.TemporaryDirectory() as td:
    d=Path(td);rows=[]
    for budget in (30,50):
        for mode in m['MODES']:
            rows.append(dict(model='fixture',budget=budget,radius=2,guard='reject20',view='v1',mode=mode,N=budget,eligible=100,selection_sha256='a'*64,
                ref_background_signal_pixels=10,candidate_background_signal_pixels=10,center_gap_fraction=.2,all_gap_fraction=.3,psnr_black_db=20,psnr_white_db=21,
                scale_expanded=20,scale_guard_limited=0,scale_mean_scale=1.1,scale_max_scale=1.2,scale_area_ratio=1.3,scale_analysis_ms=1,scale_apply_ms=1,
                scale_projected_area_ratio=1.4,scale_cache_hit=0))
    def write():
        with (d/'comparison.csv').open('w',newline='') as f:
            w=csv.DictWriter(f,fieldnames=list(rows[0]));w.writeheader();w.writerows(rows)
    write();assert m['summarize'](d,m['MODES'])
    with (d/'structure-summary.csv').open() as f:assert len(list(csv.DictReader(f)))==14
    rows[-1]['scale_max_scale']=1.7;write();assert not m['summarize'](d,m['MODES'])
    rows[-1]['scale_max_scale']=1.2;rows[-1]['scale_projected_area_ratio']='';write();assert not m['summarize'](d,m['MODES'])
    rows[-1]['scale_projected_area_ratio']=1.4;rows[-1]['scale_cache_hit']=1;write();assert not m['summarize'](d,m['MODES'])
    rows[-1]['scale_cache_hit']=0;rows[-1]['candidate_background_signal_pixels']=0;write();assert m['summarize'](d,m['MODES'])
    with (d/'structure-summary.csv').open() as f:assert any(r['matched_image_views']=='0' and not r['mean_delta_all_gap_fraction'] for r in csv.DictReader(f))
    rows[-1]['selection_sha256']='b'*64;write();assert not m['summarize'](d,m['MODES'])
    log=d/'capture.log';base='''ObjectCapture mode=TileWeight2Soft125 yaw=0 source=100 valid=100 N=50 eligible=100 select_ms=1 model_ms=2 radius=2 guard=True background=black norm_center=<0, 0, 0> norm_scale=1 load_ms=3 pitch=0 distance_factor=1
ObjectCaptureSetup renderer_ms=4 data_upload_ms=5 managed_bytes=1234
Reference view: N=50 submitted=50 cull=0 ms sort=6 ms upload=7 ms
'''
    scale='SceneScale expanded=20 guard_limited=3 mean_scale=1.1 max_scale=1.25 area_ratio=1.4 analysis_ms=1 apply_ms=1 cache_hit=0 projected_area_ratio=1.3\n'
    log.write_text(base+scale);assert parser['parse_log'](log)['scale_projected_area_ratio']==1.3
    log.write_text(base+scale.replace('projected_area_ratio=1.3','projected_area_ratio=nan'))
    try:parser['parse_log'](log)
    except ValueError:pass
    else:raise AssertionError('Accepted invalid projected area')
print('PASS: dev8 paired reporting, multi-budget grouping, cap/diagnostics/ID validation, unverified views')

# Independent NumPy oracle: Cauchy-Binet for projected ellipse area.
rng=np.random.default_rng(823)
a=rng.normal(size=(20000,2,3));s=rng.uniform(1,1.75,size=(len(a),1));scales=np.repeat(s,3,axis=1)
scales[np.arange(len(a)),rng.integers(0,3,len(a))]=1
b=a*scales[:,None,:]
def cross_area(q):
    return np.sqrt(sum((q[:,0,i]*q[:,1,j]-q[:,0,j]*q[:,1,i])**2 for i,j in ((0,1),(0,2),(1,2))))
old,new=cross_area(a),cross_area(b)
np.testing.assert_allclose(new,np.sqrt(np.linalg.det(b@b.transpose(0,2,1))),rtol=1e-9,atol=1e-9)
assert np.all(new>=old-1e-10) and np.all(new<=old*s[:,0]**2+1e-10)
def fade(x,lo,hi):
    t=np.clip((hi-x)/(hi-lo),0,1);return t*t*(3-2*t)
x=np.linspace(0,1,10001)
for lo,hi in ((.005,.035),(.005,.065),(.025,.12),(.025,.20),(.10,.40),(.10,.55)):
    f=fade(x,lo,hi);assert np.all((f>=0)&(f<=1)) and np.all(np.diff(f)<=1e-12)
assert np.all(fade(x,.005,.065)>=fade(x,.005,.035)-1e-12)
print('PASS: 20,000 projected-area cases and bounded monotonic confidence (NumPy oracle, not C# execution)')
