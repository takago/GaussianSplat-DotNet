#!/usr/bin/env python3
import csv
from pathlib import Path
import runpy
import tarfile
import tempfile
D=runpy.run_path(str(Path(__file__).with_name('dev11-evaluate.py')))
with tempfile.TemporaryDirectory() as td:
    root=Path(td)/'report';root.mkdir();path=root/'frames.csv';log=root/'live.log'
    rows=[]
    for phase in D['PHASES']:
        for i in range(3):
            row=dict(phase=phase,frame_ms=10+i,selected=10,holding=0,keep=.9,view_error_deg=1,rss_bytes=100,managed_bytes=50)
            row.update({k:i for k in ('updates','discarded','empty','gc0','gc1','gc2','allocated_bytes')});rows.append(row)
    with path.open('w') as f:
        w=csv.DictWriter(f,fieldnames=list(rows[0]));w.writeheader();w.writerows(rows)
    log.write_text('PrefetchSelection current_version=True selected=10 select_ms=5 prefetched=1\nLiveSweep peak_rss_bytes=120\n')
    a=D['summarize'](path,log,'room',10,'A');d=D['summarize'](path,log,'room',10,'D')
    assert len(a)==6 and a[-1]['requests']==1 and a[-1]['prefetch_requests']==1
    assert all(r['timing_target_met'] and r['fps_ratio']==1 for r in D['comparisons'](a+d))
    (root/'image.ppm').write_bytes(b'not included');(root/'model.spz').write_bytes(b'not included')
    tar=D['ARCHIVE'](root)
    with tarfile.open(tar) as f:assert {Path(n).suffix for n in f.getnames()}=={'.csv','.log'}
    path.write_text('phase\nslow_yaw\n')
    try:D['summarize'](path,log,'room',10,'A')
    except ValueError:pass
    else:raise AssertionError('Incomplete run accepted')
print('PASS: dev11 summary, regression, incomplete run detection and archive allowlist (synthetic data)')
