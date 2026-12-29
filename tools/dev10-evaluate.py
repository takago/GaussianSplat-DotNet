#!/usr/bin/env python3
"""Compare legacy merge, overlap-corrected alpha and wider bounded search."""
import csv
import math
from pathlib import Path
import runpy
import statistics
import sys

D9=runpy.run_path(str(Path(__file__).with_name('dev9-evaluate.py')))
DEV5=D9['DEV5'];DEV6=D9['DEV6'];TILE=D9['TILE'];METRICS=D9['METRICS']
POLICIES={'Merge75':'Legacy','Merge75Overlap':'Overlap','Merge50Wide':'Wide'}
MODES=['Dynamic',TILE]+[p+m for p in POLICIES for m in ('Full','Dynamic','Tile')]
REJECT=('used','color','alpha','shape','orientation','depth','distance','covariance','growth','invalid')
COUNTERS=('merge_probes','merge_probe_limited','merge_early_stopped',*('merge_reject_'+k for k in REJECT))
INVARIANTS=('merge_input','merge_output','merge_target','merge_passes','merge_alpha_clamped','merge_sha256','merge_policy',*COUNTERS)

def summarize(dest,modes):
    with (dest/'comparison.csv').open() as f:rows=list(csv.DictReader(f))
    keys=('model','budget','radius','guard','view');groups={};ok=bool(rows)
    for r in rows:
        g=groups.setdefault(tuple(r[k] for k in keys),{})
        if r['mode'] in g:ok=False
        g[r['mode']]=r
    details=[];invariants={}
    def finite(v):return v not in (None,'') and math.isfinite(float(v))
    def valid(r):return (r.get('inside_bounds')=='True' or bool(r.get('reference_camera_index'))) and all(float(r.get(k) or 0)>0 for k in ('ref_background_signal_pixels','candidate_background_signal_pixels')) and all(finite(r.get(k)) for k in ('center_gap_fraction','all_gap_fraction'))
    for key,g in groups.items():
        if set(g)!=set(modes):ok=False;continue
        for mode,r in g.items():
            if not mode.startswith('Merge'):continue
            suffix=next((x for x in ('Full','Dynamic','Tile') if mode.endswith(x)),None)
            prefix=mode[:-len(suffix)] if suffix else ''
            if prefix not in POLICIES:ok=False;continue
            if any(r.get(k) in (None,'') for k in INVARIANTS):ok=False;continue
            if r['merge_policy']!=POLICIES[prefix]:ok=False
            sig=tuple(r[k] for k in INVARIANTS)
            if invariants.setdefault(prefix,sig)!=sig:ok=False
            count=int(r['merge_input'])-int(r['merge_output']);probes=int(r['merge_probes'])
            if probes!=count+sum(int(r[k]) for k in COUNTERS if k.startswith('merge_reject_')):ok=False
            baseline=g.get(TILE if suffix=='Tile' else 'Dynamic') if suffix!='Full' else None
            matched=bool(baseline and valid(r) and valid(baseline) and baseline['N']==r['N'])
            d=dict(zip(keys,key),mode=mode,image_verified=valid(r),matched_selection_count=matched,N=int(r['N']),baseline_N=int(baseline['N']) if baseline else None)
            for k in (*INVARIANTS,'merge_ms','select_ms','model_ms','peak_rss_kib'):d[k]=r.get(k)
            d['retained_fraction']=int(r['merge_output'])/int(r['merge_input'])
            d['clamp_fraction']=int(r['merge_alpha_clamped'])/count if count else None
            for metric in METRICS:
                v=r.get(metric);other=baseline.get(metric) if baseline else None
                d[metric]=float(v) if finite(v) and (valid(r) or metric.startswith('psnr')) else None
                d['delta_'+metric]=float(v)-float(other) if matched and finite(v) and finite(other) else None
            details.append(d)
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
        for k in ('N','retained_fraction','clamp_fraction','merge_input','merge_output','merge_target','merge_passes','merge_alpha_clamped','merge_ms','select_ms','model_ms','peak_rss_kib',*COUNTERS,*METRICS,*('delta_'+m for m in METRICS)):
            vals=[float(r[k]) for r in rr if finite(r.get(k))];d['mean_'+k]=statistics.mean(vals) if vals else None
        summary.append(d)
    write('merge-summary.csv',summary)
    rejects=[]
    for prefix in POLICIES:
        r=next((x for x in details if x['mode'].startswith(prefix) and x['merge_policy']==POLICIES[prefix]),None)
        if not r:continue
        rejected=sum(int(r['merge_reject_'+k]) for k in REJECT)
        for k in REJECT:
            n=int(r['merge_reject_'+k]);rejects.append(dict(policy=prefix,reason=k,count=n,fraction_of_rejected=n/rejected if rejected else None,probes=r['merge_probes'],probe_limited=r['merge_probe_limited'],early_stopped=r['merge_early_stopped']))
    write('merge-rejections.csv',rejects)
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
