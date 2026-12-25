#!/usr/bin/env python3
"""Synthetic projection, exact subset, reference validation and resume checks; no GPU."""
import importlib.util, json, tempfile
from pathlib import Path
from types import SimpleNamespace
import numpy as np
spec=importlib.util.spec_from_file_location('view_selection',Path(__file__).with_name('view-selection.py'));v=importlib.util.module_from_spec(spec);spec.loader.exec_module(v)
cam=dict(width=640,height=480,fx=500,fy=500,position=[0,0,0],rotation=[[1,0,0],[0,1,0],[0,0,1]])
r=np.zeros(7,dtype=v.DT);r['p']=[[0,0,2],[0,0,4],[1,0,2],[0,0,-1],[0,0,2],[10,0,2],[0,0,2]];r['s']=.1;r['s'][4]=10;r['rgba']=255;r['rgba'][6,3]=0;r['q']=[255,128,128,128]
f=v.projected(r,cam,.2,3);assert np.array_equal(f[0],[0,1,2]);assert np.isclose(f[1][0],625);assert np.isclose(f[1][1],156.25)
for m in v.MODES:
    ids=v.select(f,2,m);assert len(ids)==2 and len(set(ids))==2 and np.all(ids[:-1]<ids[1:]);assert np.array_equal(ids,v.select(f,2,m))
# Camera rotation: +X forward, +Y down, -Z right. Equivalent geometry.
R=np.array([[0,0,1],[0,1,0],[-1,0,0]]);rr=r.copy();rr['p']=r['p']@R.T; ff=v.projected(rr,{**cam,'rotation':R.tolist()},.2,3);assert np.array_equal(f[0],ff[0]);assert np.allclose(f[1],ff[1])
# Non-isotropic rotated Gaussian: 90-degree z rotation swaps projected axes; determinant remains invariant at center.
rr=r[:1].copy();rr['s']=[.1,.2,.1];rr['q']=[219,128,128,219];assert np.isclose(v.projected(rr,cam,.2,3)[1][0],1250)
# Screen-balanced selection reserves at least one record from minority tile.
ids=np.arange(16);features=(ids,16-ids,16-ids,np.array([0]*15+[1]));assert 15 in v.select(features,8,'screen-balanced');assert 15 not in v.select(features,8,'screen-area')
with tempfile.TemporaryDirectory() as d:
    d=Path(d); plan=dict(width=2,height=1,cameras='fixture.json',camera_index=0,radius=3,fraction=.2,model_sha256='a',camera_sha256='b')
    calls=[]
    def mock(cmd,**kwargs):
        path=Path(cmd[-1]);path.write_bytes(b'P6\n2 1\n255\n'+bytes(6));kwargs['stdout'].write(f'Reference fixture: 2x1 N=2 submitted=2 cull=0.00 ms sort=0.12 ms upload=0.03 ms; {path}\n');calls.append(path);return SimpleNamespace(returncode=-11)
    v.subprocess.run=mock
    row=v.capture(d,'case',d/'fake.splat',2,'uniform',plan,True);assert row['exit_code']==-11
    assert v.capture(d,'case',d/'fake.splat',2,'uniform',plan,True)==row and len(calls)==1
    try:v.capture(d,'case',d/'fake.splat',2,'uniform',plan,False);raise AssertionError('Nonzero exit silently accepted')
    except ValueError:pass
    (d/'case.ppm').write_bytes(b'P6\n2 1\n255\n'+bytes([1]*6))
    try:v.capture(d,'case',d/'fake.splat',2,'uniform',plan,True);raise AssertionError('Changed image silently accepted')
    except ValueError:pass
    ref=d/'2-uniform.ppm';ref.write_bytes(b'P6\n2 1\n255\n'+bytes(6));(d/'2-uniform.txt').write_text(f'Reference fixture: 2x1 N=2 submitted=2 cull=0.00 ms sort=0.12 ms upload=0.03 ms; {ref}\n');(d/'manifest.json').write_text(json.dumps(dict(model_sha256='a',camera_sha256='b',camera_index=0,reference_cap=2,source_count=2,raw_colors=False,guard=dict(max_sigma_px=0,max_sigma_fraction=.2,oversize='reject',center_margin=0,near_sigma=0,radius=3))))
    assert v.verified_reference(d,plan,2)==ref
    try:v.verified_reference(d,{**plan,'camera_index':1},2);raise AssertionError('Mismatched reference accepted')
    except ValueError:pass
print('PASS: projection, deterministic selection, tile quota, reference validation, mock SIGSEGV and resume.')
