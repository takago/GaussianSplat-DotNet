#!/usr/bin/env python3
"""CPU-only checks for camera derivation, central metrics, commands and archive."""
import csv
import json
from pathlib import Path
import runpy
import subprocess
import sys
import tempfile
import numpy as np

D=runpy.run_path(str(Path(__file__).with_name('dev12-evaluate.py')))
M=D['M'];cam=dict(id=0,img_name='source',width=512,height=512,fx=256.,fy=256.,position=[0.,0.,0.],rotation=np.eye(3).tolist())
cams=D['yaw_cameras'](cam,[0,-45,45])
assert cams[0]['rotation']==cam['rotation'] and all(c['position']==cam['position'] for c in cams)
for c in cams:
    r=np.array(c['rotation']);assert np.allclose(r.T@r,np.eye(3)) and np.isclose(np.linalg.det(r),1)
assert np.isclose(cams[2]['rotation'][0][2],2**-.5)
assert D['dimensions'](cam)==(800,800)
rb=np.zeros((16,16,3));rw=rb.copy();cb=rb.copy();cw=rb.copy();cw[4:12,4:12]=1
metrics,_,_=M['metrics'](rb,rw,cb,cw)
assert metrics['center_gap_fraction']==1 and metrics['edge_gap_fraction']==0 and metrics['all_gap_fraction']==.25 and metrics['center_iou']==0 and metrics['center_psnr_black_db']=='inf'
with tempfile.TemporaryDirectory() as td:
    root=Path(td);cp=root/'camera.json';cp.write_text(json.dumps([cam]));models=[root/(n+'.splat') for n in ('test','real','train')]
    for p in models:p.write_bytes(b'0'*32)
    cmd=[sys.executable,str(Path(__file__).with_name('dev12-evaluate.py')),'--test-room',str(models[0]),'--real-room',str(models[1]),'--train',str(models[2]),'--test-room-cameras',str(cp),'--train-cameras',str(cp),'--out',str(root/'out'),'--plan','--live-modes','Weight2','CenterFirst75']
    plan=subprocess.check_output(cmd,text=True);plan=json.loads(plan[plan.index('{'):]);assert len(plan['static'])==3 and len(plan['live'])==4 and plan['real_room_guessed'] and not (root/'out').exists()
    assert '--scene-cameras' in plan['static'][0] and '--views' in plan['static'][1]
    plan=json.loads(subprocess.check_output(cmd+['--real-room-cameras',str(cp)],text=True));assert len(plan['live'])==6 and not plan['real_room_guessed']
    out=root/'result';d=out/'test-room';d.mkdir(parents=True)
    rows=[dict(subset='exact_budget',budget='50000',mode=mode,center_gap_fraction_mean=v,edge_gap_fraction_mean=v,center_iou_mean=1-v) for mode,v in [('LiveWeight2',.4),('LiveCenterFirst75',.2)]]
    with (d/'matched-scene-comparison.csv').open('w') as f:
        w=csv.DictWriter(f,fieldnames=rows[0]);w.writeheader();w.writerows(rows)
    res=D['collect'](out);assert len(res)==2 and abs(res[1]['delta_center_vs_weight2']+.2)<1e-9
print('PASS: dev12 camera derivation, central metrics, comparison deltas and plan (synthetic data)')
