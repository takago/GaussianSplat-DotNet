#!/usr/bin/env python3
"""Offline dev7 paired-control reporting and diagnostics validation."""
import csv
from pathlib import Path
import runpy
import tempfile

root=Path(__file__).parent
m=runpy.run_path(str(root/'dev7-evaluate.py'))
parser=runpy.run_path(str(root/'object-quality-matrix.py'))
with tempfile.TemporaryDirectory() as td:
    d=Path(td);rows=[]
    for mode in m['MODES']:
        rows.append(dict(model='fixture',budget=50,radius=2,guard='reject20',view='v1',mode=mode,N=50,eligible=100,selection_sha256='a'*64,
            ref_background_signal_pixels=10,candidate_background_signal_pixels=10,center_gap_fraction=.2,all_gap_fraction=.3,model_ms=2,
            scale_expanded=20,scale_guard_limited=0,scale_mean_scale=1.2,scale_max_scale=1.5,scale_area_ratio=1.4,scale_analysis_ms=1,scale_apply_ms=1))
    def write():
        with (d/'comparison.csv').open('w',newline='') as f:
            w=csv.DictWriter(f,fieldnames=list(rows[0]));w.writeheader();w.writerows(rows)
    write();assert m['compare'](d,m['MODES'])
    with (d/'scale-comparison.csv').open() as f:assert len(list(csv.DictReader(f)))==5
    rows[-1]['selection_sha256']='b'*64;write();assert not m['compare'](d,m['MODES'])
    rows[-1]['selection_sha256']='a'*64;rows[-1]['scale_mean_scale']='';write();assert not m['compare'](d,m['MODES'])
    rows[-1]['scale_mean_scale']=1.2;rows[-1]['candidate_background_signal_pixels']=0;write();assert m['compare'](d,m['MODES'])
    with (d/'scale-comparison.csv').open() as f:assert any(r['image_verified']=='False' and not r['delta_all_gap_fraction'] for r in csv.DictReader(f))
    log=d/'capture.log';base='''ObjectCapture mode=TileWeight2Adaptive yaw=0 source=100 valid=100 N=50 eligible=100 select_ms=1 model_ms=2 radius=2 guard=True background=black norm_center=<0, 0, 0> norm_scale=1 load_ms=3 pitch=0 distance_factor=1
ObjectCaptureSetup renderer_ms=4 data_upload_ms=5 managed_bytes=1234
Reference view: N=50 submitted=50 cull=0 ms sort=6 ms upload=7 ms
'''
    scale='SceneScale expanded=20 guard_limited=3 mean_scale=1.2 max_scale=1.5 area_ratio=1.4 analysis_ms=1 apply_ms=1\n'
    log.write_text(base+scale);assert parser['parse_log'](log)['scale_expanded']==20
    log.write_text(base+scale.replace('max_scale=1.5','max_scale=2.5'))
    try:parser['parse_log'](log)
    except ValueError:pass
    else:raise AssertionError('Accepted invalid scale')
print('PASS: dev7 pair comparison, missing stats, ID mismatch, unverified metric exclusion, scale log bounds')
