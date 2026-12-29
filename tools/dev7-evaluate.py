#!/usr/bin/env python3
"""Scene-only post-selection scale comparison on room and train, with ID parity."""
import csv
import math
from pathlib import Path
import runpy
import re
import sys

DEV6=runpy.run_path(str(Path(__file__).with_name('dev6-evaluate.py')))
DEV5=DEV6['DEV5']
PAIRS={'DynamicAdaptive':'Dynamic','TileFineAdaptive':'CenterTileCoverageFineFast',
       'TileWeight2Adaptive':'CenterTileCoverageFineWeight2',
       'TileWeight2Tangential':'CenterTileCoverageFineWeight2',
       'TileWeight2Structure':'CenterTileCoverageFineWeight2'}
MODES=list(dict.fromkeys([*PAIRS.values(),*PAIRS]))
KEYS=DEV6['KEYS']
METRICS=('center_gap_fraction','all_gap_fraction','tile_gap_gt_05_fraction','false_coverage_fraction','sensitivity_mae','psnr_black_db','psnr_white_db','select_ms','model_ms','peak_rss_kib')


def compare(dest,modes,pairs=None):
    with (dest/'comparison.csv').open() as f:rows=list(csv.DictReader(f))
    def key(r):return tuple(r[k] for k in KEYS)
    by_mode={m:{key(r):r for r in rows if r['mode']==m} for m in modes}
    output=[];ok=True
    for mode,base in (PAIRS if pairs is None else pairs).items():
        if mode not in modes:continue
        a=by_mode.get(base,{});b=by_mode[mode]
        if not a or not b:ok=False
        for k in sorted(a.keys()|b.keys()):
            x=a.get(k);y=b.get(k);status='missing_capture'
            if x and y:
                h=x.get('selection_sha256','');j=y.get('selection_sha256','')
                status='exact' if re.fullmatch('[0-9a-f]{64}',h) and h==j and x['N']==y['N'] and x['eligible']==y['eligible'] else 'id_mismatch'
                if status=='exact' and not all(y.get('scale_'+v) not in (None,'') for v in ('expanded','guard_limited','mean_scale','max_scale','area_ratio','analysis_ms','apply_ms')):status='missing_scale_stats'
            ok=ok and status=='exact'
            r=dict(zip(KEYS,k),mode=mode,base=base,status=status)
            # Unverified image pairs are not silently treated as zero gaps.
            verified=bool(x and y and all(float(z.get(v) or 0)>0 for z in (x,y) for v in ('ref_background_signal_pixels','candidate_background_signal_pixels')))
            r['image_verified']=verified
            for metric in METRICS:
                a1=x.get(metric) if x else None;b1=y.get(metric) if y else None
                r['delta_'+metric]=float(b1)-float(a1) if status=='exact' and (verified or metric in ('select_ms','model_ms','peak_rss_kib')) and all(v not in (None,'','inf') for v in (a1,b1)) else None
            if y:r.update({k:v for k,v in y.items() if k.startswith('scale_')})
            output.append(r)
    if output:
        with (dest/'scale-comparison.csv').open('w',newline='') as f:
            w=csv.DictWriter(f,fieldnames=list(dict.fromkeys(k for r in output for k in r)));w.writeheader();w.writerows(output)
    print(f'{dest.name}: {sum(r["status"]=="exact" for r in output)}/{len(output)} scale/control ID matches',flush=True)
    return ok and bool(output)


def finish(root,modes):
    ok=True
    try:
        for name in ('room','train'):
            dest=root/name
            if not (dest/'comparison.csv').is_file():ok=False;continue
            DEV5['regression'](dest)
            ok=compare(dest,modes) and ok
    finally:DEV6['archive'](root)
    return ok


if __name__=='__main__':
    try:sys.exit(DEV5['main'](MODES,finish))
    except (OSError,ValueError) as e:print('ERROR:',e,file=sys.stderr);sys.exit(1)
