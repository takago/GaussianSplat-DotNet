#!/usr/bin/env python3
"""Compare continuous structure confidence and caps, preserving common selection IDs."""
import csv
import math
from pathlib import Path
import runpy
import statistics
import sys

DEV7=runpy.run_path(str(Path(__file__).with_name('dev7-evaluate.py')))
DEV6=DEV7['DEV6'];DEV5=DEV7['DEV5']
BASE='CenterTileCoverageFineWeight2'
CAPS={'TileWeight2Adaptive':2,'TileWeight2Tangential':2,'TileWeight2Structure':1.5,
      'TileWeight2Soft125':1.25,'TileWeight2Soft150':1.5,'TileWeight2Soft175':1.75,'TileWeight2Relaxed150':1.5}
PAIRS={m:BASE for m in CAPS}
MODES=['Dynamic',BASE,*CAPS]


def summarize(dest,modes):
    ok=DEV7['compare'](dest,modes,PAIRS)
    path=dest/'scale-comparison.csv'
    if not path.is_file():return False
    with path.open() as f:rows=list(csv.DictReader(f))
    output=[]
    for mode,cap in CAPS.items():
        if mode not in modes:continue
        all_rows=[r for r in rows if r['mode']==mode]
        valid=[r for r in all_rows if r['image_verified']=='True' and r['status']=='exact']
        def numbers(key,rr):
            v=[]
            for r in rr:
                try:x=float(r.get(key,''))
                except (ValueError,TypeError):continue
                if math.isfinite(x):v.append(x)
            return v
        def mean(key,rr):
            v=numbers(key,rr);return statistics.mean(v) if v else None
        for r in all_rows:
            try:
                s=float(r['scale_max_scale']);area=float(r['scale_projected_area_ratio']);hit=int(r['scale_cache_hit'])
                if not (1<=s<=cap+1e-6 and 1-1e-6<=area<=cap*cap+1e-5 and hit==0):ok=False
            except (KeyError,ValueError,TypeError):ok=False
        # Only matched, background-verified views enter quality deltas.
        groups={}
        for r in all_rows:groups.setdefault((r['model'],r['budget'],r['radius'],r['guard']),[]).append(r)
        if not groups:ok=False
        for group,group_rows in groups.items():
            v=[r for r in valid if (r['model'],r['budget'],r['radius'],r['guard'])==group]
            o=dict(zip(('model','budget','radius','guard'),group),mode=mode,cap=cap,views=len(group_rows),matched_image_views=len(v))
            for k in DEV7['METRICS']:
                sample=v if k not in ('select_ms','model_ms','peak_rss_kib') else [r for r in group_rows if r['status']=='exact']
                o['mean_delta_'+k]=mean('delta_'+k,sample)
            for bg in ('black','white'):
                values=numbers('delta_psnr_'+bg+'_db',v)
                o['worst_delta_psnr_'+bg+'_db']=min(values) if values else None
                o['views_psnr_'+bg+'_loss_gt_0_1db']=sum(x<-.1 for x in values)
            for k in ('expanded','guard_limited','mean_scale','max_scale','area_ratio','projected_area_ratio','analysis_ms','apply_ms'):
                o['mean_scale_'+k]=mean('scale_'+k,group_rows)
            output.append(o)
    if output:
        with (dest/'structure-summary.csv').open('w',newline='') as f:
            w=csv.DictWriter(f,fieldnames=list(output[0]));w.writeheader();w.writerows(output)
    print(f'{dest.name}: {len(output)} structure summary rows; parity and diagnostic bounds={ok}',flush=True)
    return ok and bool(output)


def finish(root,modes):
    ok=True
    try:
        for name in ('room','train'):
            dest=root/name
            if not (dest/'comparison.csv').is_file():ok=False;continue
            DEV5['regression'](dest)
            ok=summarize(dest,modes) and ok
    finally:DEV6['archive'](root)
    return ok


if __name__=='__main__':
    try:sys.exit(DEV5['main'](MODES,finish))
    except (OSError,ValueError) as e:print('ERROR:',e,file=sys.stderr);sys.exit(1)
