#!/usr/bin/env python3
"""Compare merge-only Full renders and bounded selections against the unchanged Full reference."""
import csv
import math
from pathlib import Path
import runpy
import statistics
import sys

DEV6=runpy.run_path(str(Path(__file__).with_name('dev6-evaluate.py')))
DEV5=DEV6['DEV5']
TILE='CenterTileCoverageFineWeight2'
MODES=['Dynamic',TILE]+[f'Merge{p}{m}' for p in (75,50,25) for m in ('Full','Dynamic','Tile')]
METRICS=('center_gap_fraction','all_gap_fraction','false_coverage_fraction','sensitivity_mae','psnr_black_db','psnr_white_db')


def summarize(dest,modes):
    with (dest/'comparison.csv').open() as f:rows=list(csv.DictReader(f))
    key=lambda r:tuple(r[k] for k in ('model','budget','radius','guard','view'))
    groups={}
    for r in rows:groups.setdefault(key(r),{})[r['mode']]=r
    ok=bool(groups);details=[]
    for k,g in groups.items():
        if set(g)!=set(modes):ok=False;continue
        for p in (75,50,25):
            members=[g[m] for m in modes if m.startswith(f'Merge{p}')]
            if not members:continue
            # Independent subprocesses and view changes must produce identical reduced counts.
            for name in ('merge_input','merge_output','merge_target','merge_passes','merge_alpha_clamped','merge_sha256'):
                if len({r.get(name) for r in members})!=1 or not members[0].get(name):ok=False
        for mode,r in g.items():
            if not mode.startswith('Merge'):continue
            baseline=g.get(TILE if mode.endswith('Tile') else 'Dynamic') if not mode.endswith('Full') else None
            valid=(r.get('inside_bounds')=='True' or bool(r.get('reference_camera_index'))) and all(float(r.get(x) or 0)>0 for x in ('ref_background_signal_pixels','candidate_background_signal_pixels')) and bool(r.get('center_gap_fraction')) and bool(r.get('all_gap_fraction'))
            matched=bool(valid and baseline and baseline['N']==r['N'] and all(float(baseline.get(x) or 0)>0 for x in ('ref_background_signal_pixels','candidate_background_signal_pixels')) and bool(baseline.get('center_gap_fraction')) and bool(baseline.get('all_gap_fraction')))
            d=dict(zip(('model','budget','radius','guard','view'),k),mode=mode,image_verified=valid,matched_selection_count=matched,N=int(r['N']),baseline_N=int(baseline['N']) if baseline else None)
            for name in ('merge_input','merge_output','merge_target','merge_passes','merge_alpha_clamped','merge_sha256','merge_ms','select_ms','model_ms','peak_rss_kib'):
                d[name]=r.get(name)
            d['retained_fraction']=int(r['merge_output'])/int(r['merge_input'])
            for metric in METRICS:
                value=r.get(metric);other=baseline.get(metric) if baseline else None
                # PSNR is still informative without background signal; gap metrics are not.
                def finite(v):return v not in (None,'') and math.isfinite(float(v))
                d[metric]=float(value) if finite(value) and (valid or metric.startswith('psnr')) else None
                d['delta_'+metric]=float(value)-float(other) if matched and finite(value) and finite(other) else None
            details.append(d)
    # Verify counts are viewpoint independent and target nesting is monotone (same deterministic passes).
    for p in (75,50,25):
        selected=[r for r in details if r['mode'].startswith(f'Merge{p}')]
        for name in ('merge_input','merge_output','merge_target','merge_passes','merge_alpha_clamped','merge_sha256'):
            if selected and len({r[name] for r in selected})!=1:ok=False
    sizes=[int(next(r['merge_output'] for r in details if r['mode'].startswith(f'Merge{p}'))) for p in (75,50,25) if any(r['mode'].startswith(f'Merge{p}') for r in details)]
    if any(a<b for a,b in zip(sizes,sizes[1:])):ok=False
    def write(name,data):
        if data:
            with (dest/name).open('w',newline='') as f:
                w=csv.DictWriter(f,fieldnames=list(data[0]));w.writeheader();w.writerows(data)
    write('merge-comparison.csv',details)
    summary=[]
    for mode in modes:
        rr=[r for r in details if r['mode']==mode]
        if not rr:continue
        d=dict(mode=mode,views=len(rr),image_verified_views=sum(r['image_verified'] for r in rr),matched_selection_views=sum(r['matched_selection_count'] for r in rr))
        for name in ('N','retained_fraction','merge_input','merge_output','merge_target','merge_passes','merge_alpha_clamped','merge_ms','select_ms','model_ms','peak_rss_kib',*METRICS,*('delta_'+m for m in METRICS)):
            vals=[float(r[name]) for r in rr if r.get(name) not in (None,'') and math.isfinite(float(r[name]))]
            d['mean_'+name]=statistics.mean(vals) if vals else None
        summary.append(d)
    write('merge-summary.csv',summary)
    print(f'{dest.name}: merge diagnostics consistent={ok}; {len(details)} comparisons',flush=True)
    return ok and bool(details)


def finish(root,modes):
    ok=True
    try:
        for name in ('room','train'):
            dest=root/name
            if not (dest/'comparison.csv').is_file():ok=False;continue
            ok=summarize(dest,modes) and ok
    finally:DEV6['archive'](root)
    return ok


if __name__=='__main__':
    try:sys.exit(DEV5['main'](MODES,finish))
    except (OSError,ValueError,KeyError) as e:print('ERROR:',e,file=sys.stderr);sys.exit(1)
