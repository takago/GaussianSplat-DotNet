#!/usr/bin/env python3
"""CPU-only report and independent covariance-eigenvector oracle checks."""
import csv
import math
from pathlib import Path
import runpy
import tempfile
import numpy as np

D=runpy.run_path(str(Path(__file__).with_name('dev9-evaluate.py')))
M=runpy.run_path(str(Path(__file__).with_name('object-quality-matrix.py')))

def oracle(a):
    m=a.copy();e=np.eye(3)
    for _ in range(24):
        p,q=max(((0,1),(0,2),(1,2)),key=lambda pq:abs(m[pq]))
        off,pp,qq=m[p,q],m[p,p],m[q,q]
        if abs(off)<=1e-13*max(np.trace(m),1e-30):break
        theta=.5*math.atan2(2*off,qq-pp);c,s=math.cos(theta),math.sin(theta)
        for k in range(3):
            if k in (p,q):continue
            x,y=m[k,p],m[k,q];m[k,p]=m[p,k]=c*x-s*y;m[k,q]=m[q,k]=s*x+c*y
        m[p,p]=c*c*pp-2*c*s*off+s*s*qq;m[q,q]=s*s*pp+2*c*s*off+c*c*qq;m[p,q]=m[q,p]=0
        x,y=e[:,p].copy(),e[:,q].copy();e[:,p]=c*x-s*y;e[:,q]=s*x+c*y
    return e@np.diag(np.diag(m))@e.T

rng=np.random.default_rng(9)
for i in range(5000):
    a,b=rng.normal(size=(2,3,3));d=rng.normal(size=3);w=rng.uniform(.001,.999)
    c=w*a@a.T+(1-w)*b@b.T+w*(1-w)*np.outer(d,d)
    assert np.linalg.norm(oracle(c)-c)<=1e-10*np.linalg.norm(c)
print('PASS: 5000 covariance reconstruction cases (Python translation, not C#)')

with tempfile.TemporaryDirectory() as t:
    p=Path(t);modes=D['MODES'];rows=[]
    for i in range(2):
        for mode in modes:
            merge=mode.startswith('Merge');pct=int(mode[5:7]) if merge else 100
            r=dict(model='fixture',budget=50,radius=2,guard='reject20',view=str(i),mode=mode,N=pct if mode.endswith('Full') else min(50,pct),inside_bounds=True,reference_camera_index='',ref_background_signal_pixels=100,candidate_background_signal_pixels=100,select_ms=1,model_ms=2,peak_rss_kib=3)
            for k in D['METRICS']:r[k]=.1
            if merge:r.update(merge_input=100,merge_output=pct,merge_target=pct,merge_passes=1,merge_alpha_clamped=0,merge_ms=5,merge_sha256=f'{pct:064x}')
            rows.append(r)
    keys=list(dict.fromkeys(k for r in rows for k in r))
    def save():
        with (p/'comparison.csv').open('w',newline='') as f:
            w=csv.DictWriter(f,fieldnames=keys);w.writeheader();w.writerows(rows)
    save();assert D['summarize'](p,modes)
    with (p/'merge-comparison.csv').open() as f:r=list(csv.DictReader(f))
    assert len(r)==18 and all(x['matched_selection_count']=='False' for x in r if x['mode'].endswith('Full'))
    assert all(x['matched_selection_count']=='False' for x in r if x['mode'].startswith('Merge25'))
    rows[-1]['merge_sha256']='a'*64;save();assert not D['summarize'](p,modes)
    print('PASS: full vs bounded comparison, unequal-count exclusion, inconsistent merge hash detection')
    archive=D['DEV6']['archive'](p);assert archive.is_file();archive.unlink()

with tempfile.TemporaryDirectory() as t:
    log=Path(t)/'capture.log'
    msg=("ObjectCapture mode=Merge75Full yaw=0 source=100 valid=100 N=75 eligible=75 select_ms=1 model_ms=2 radius=2 guard=True background=black norm_scale=1 load_ms=1 pitch=0 distance_factor=1\n"
         "ObjectCaptureSetup renderer_ms=2 data_upload_ms=3 managed_bytes=1000\n"
         "N=75 submitted=75 cull=0.0 ms sort=1.0 ms upload=2.0 ms\n"
         "SceneMerge input=100 output=75 target=75 passes=2 alpha_clamped=10 merge_ms=3.5 sha256="+'a'*64+'\n')
    log.write_text(msg);assert M['parse_log'](log)['merge_output']==75
    log.write_text(msg.replace('alpha_clamped=10','alpha_clamped=26'))
    try:M['parse_log'](log)
    except ValueError:pass
    else:raise AssertionError('Invalid clamping count accepted')
    print('PASS: merge capture log and invalid count rejection')
