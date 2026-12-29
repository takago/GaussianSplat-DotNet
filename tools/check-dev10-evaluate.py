#!/usr/bin/env python3
"""Independent numerical quadrature of projected alpha and report integrity tests."""
import csv
from pathlib import Path
import runpy
import tempfile
import numpy as np

D=runpy.run_path(str(Path(__file__).with_name('dev10-evaluate.py')))
M=runpy.run_path(str(Path(__file__).with_name('object-quality-matrix.py')))
rng=np.random.default_rng(10)
# Gauss-Hermite quadrature in the first Gaussian's coordinates: integrate
# alphaA*alphaB without duplicating the closed-form covariance calculation.
nodes,weights=np.polynomial.hermite.hermgauss(160)
x,y=np.meshgrid(nodes,nodes);ww=np.outer(weights,weights).ravel()
z=np.stack([x.ravel(),y.ravel()],axis=1)*np.sqrt(2)
for _ in range(200):
    a=rng.normal(size=(2,2));b=rng.normal(size=(2,2))
    p=a@a.T+np.eye(2)*.5;q=b@b.T+np.eye(2)*.5
    d=rng.normal(size=2);aa,ab=rng.uniform(.05,1,2)
    s=p+q;dp,dq,ds=map(np.linalg.det,(p,q,s))
    product=np.sqrt(dp/ds)*np.sqrt(dq)*np.exp(-.5*d@np.linalg.solve(s,d))
    pos=z@np.linalg.cholesky(p).T-d
    numeric=np.sqrt(dp)*np.sum(ww*np.exp(-.5*np.sum((pos@np.linalg.inv(q))*pos,axis=1)))/np.pi
    assert abs(product-numeric)<2e-4*max(1,product),(product,numeric)
    exact=aa*np.sqrt(dp)+ab*np.sqrt(dq)-aa*ab*product
    assert 0<exact<=aa*np.sqrt(dp)+ab*np.sqrt(dq)
print('PASS: 200 projected alpha overlap integrals vs independent quadrature (Python only)')

with tempfile.TemporaryDirectory() as t:
    p=Path(t);rows=[];modes=D['MODES']
    for i in range(2):
        for mode in modes:
            merge=mode.startswith('Merge');policy='Overlap' if 'Overlap' in mode else 'Wide' if 'Wide' in mode else 'Legacy';pct=50 if policy=='Wide' else 75
            r=dict(model='fixture',budget=50,radius=2,guard='reject20',view=str(i),mode=mode,N=pct if mode.endswith('Full') else 50,inside_bounds=True,reference_camera_index='',ref_background_signal_pixels=100,candidate_background_signal_pixels=100,select_ms=1,model_ms=2,peak_rss_kib=3)
            for k in D['METRICS']:r[k]=.1
            if merge:
                r.update(merge_input=100,merge_output=pct,merge_target=pct,merge_passes=2,merge_alpha_clamped=0,merge_ms=5,merge_sha256=f'{pct:064x}',merge_policy=policy,merge_probes=100-pct+10,merge_probe_limited=0,merge_early_stopped=0)
                r.update({'merge_reject_'+k:10 if k=='color' else 0 for k in D['REJECT']})
            rows.append(r)
    keys=list(dict.fromkeys(k for r in rows for k in r))
    def save():
        with (p/'comparison.csv').open('w',newline='') as f:
            w=csv.DictWriter(f,fieldnames=keys);w.writeheader();w.writerows(rows)
    save();assert D['summarize'](p,modes)
    with (p/'merge-rejections.csv').open() as f:rejections=list(csv.DictReader(f))
    assert len(rejections)==30 and all(float(r['fraction_of_rejected'])==1 for r in rejections if r['reason']=='color')
    rows[-1]['merge_probes']+=1;save();assert not D['summarize'](p,modes)
    rows[-1]['merge_probes']-=1;rows[-1]['merge_sha256']='a'*64;save();assert not D['summarize'](p,modes)
    archive=D['DEV6']['archive'](p);assert archive.is_file();archive.unlink()
print('PASS: policy reports, rejection counts, inconsistent hash/counter detection, lite archive')

with tempfile.TemporaryDirectory() as t:
    log=Path(t)/'capture.log'
    msg=("ObjectCapture mode=Merge75OverlapFull yaw=0 source=100 valid=100 N=75 eligible=75 select_ms=1 model_ms=2 radius=2 guard=True background=black norm_scale=1 load_ms=1 pitch=0 distance_factor=1\n"
         "ObjectCaptureSetup renderer_ms=2 data_upload_ms=3 managed_bytes=1000\n"
         "N=75 submitted=75 cull=0.0 ms sort=1.0 ms upload=2.0 ms\n"
         "SceneMerge input=100 output=75 target=75 passes=2 alpha_clamped=10 merge_ms=3.5 sha256="+'a'*64+' policy=Overlap probes=35 probe_limited=1 early_stopped=0'+''.join(f' reject_{k}={10 if k=="color" else 0}' for k in D['REJECT'])+'\n')
    log.write_text(msg);assert M['parse_log'](log)['merge_probes']==35
    for bad in (msg.replace('probes=35','probes=34'),msg.replace('early_stopped=0','early_stopped=1'),msg.replace('reject_color=10','reject_color=-1')):
        log.write_text(bad)
        try:M['parse_log'](log)
        except ValueError:pass
        else:raise AssertionError('Invalid diagnostics accepted')
print('PASS: log parsing and invalid diagnostic rejection')
