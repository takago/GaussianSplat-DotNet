#!/usr/bin/env python3
"""Scene dev6: compare exact heap parity, central weighting and tile budgets.
Creates a lightweight archive of numeric data/logs, leaving all images on disk.
"""
import csv
import json
from pathlib import Path
import re
import runpy
import statistics
import sys
import tarfile

DEV5=runpy.run_path(str(Path(__file__).with_name('dev5-evaluate.py')))
MODES=['Dynamic','CenterWeighted','CenterWeighted2','CenterWeighted3',
       'CenterTileCoverageFine','CenterTileCoverageFineFast','CenterTileCoverageFine25',
       'CenterTileCoverageFine50','CenterTileCoverageFineWeight2']
REFERENCE='CenterTileCoverageFine'
FAST='CenterTileCoverageFineFast'
KEYS=('model','budget','radius','guard','view')


def compare(dest):
    """Exact ID parity, independent of background metric validity. Timing is CPU capture timing."""
    path=dest/'comparison.csv'
    if not path.is_file():return False
    with path.open() as f: rows=list(csv.DictReader(f))
    keyed={m:{tuple(r[k] for k in KEYS):r for r in rows if r['mode']==m} for m in (REFERENCE,FAST)}
    output=[]
    for key in sorted(set(keyed[REFERENCE])|set(keyed[FAST])):
        a=keyed[REFERENCE].get(key);b=keyed[FAST].get(key)
        status='missing_capture'; old_ms=fast_ms=ratio=None
        if a and b:
            ah=a.get('selection_sha256','');bh=b.get('selection_sha256','')
            if not (re.fullmatch('[0-9a-f]{64}',ah) and re.fullmatch('[0-9a-f]{64}',bh)):status='missing_hash'
            elif ah!=bh or a['N']!=b['N'] or a['eligible']!=b['eligible']:status='mismatch'
            else:status='exact'
            old_ms=statistics.mean(float(a[k]) for k in ('select_ms','select_ms_white'))
            fast_ms=statistics.mean(float(b[k]) for k in ('select_ms','select_ms_white'))
            ratio=old_ms/fast_ms if fast_ms>0 else None
        output.append(dict(zip(KEYS,key),status=status,reference_hash=a.get('selection_sha256') if a else None,
                           fast_hash=b.get('selection_sha256') if b else None,reference_ms=old_ms,fast_ms=fast_ms,speedup=ratio))
    if output:
        with (dest/'tile-parity.csv').open('w',newline='') as f:
            w=csv.DictWriter(f,fieldnames=list(output[0]));w.writeheader();w.writerows(output)
    exact=[r for r in output if r['status']=='exact'];ratios=[r['speedup'] for r in exact if r['speedup'] is not None]
    summary=dict(compared=len(output),exact=len(exact),median_speedup=statistics.median(ratios) if ratios else None)
    (dest/'tile-parity.json').write_text(json.dumps(summary,indent=2)+'\n')
    print(f'{dest.name}: {len(exact)}/{len(output)} exact tile ID comparisons, median speedup={summary["median_speedup"]}',flush=True)
    return bool(output) and len(exact)==len(output)


def archive(root):
    root=root.resolve();target=root.with_name(root.name+'-lite.tar.gz');tmp=target.with_name(target.name+'.tmp')
    # Never include source models, images, binaries or symlinks. Resume may atomically replace the report.
    with tarfile.open(tmp,'w:gz') as out:
        for path in sorted(root.rglob('*')):
            if not path.is_symlink() and path.is_file() and path.suffix in ('.csv','.json','.log','.txt'):
                if not path.resolve().is_relative_to(root):continue
                out.add(path,arcname=str(Path(root.name)/path.relative_to(root)),recursive=False)
    tmp.replace(target)
    print(f'Lightweight result: {target} ({target.stat().st_size:,} bytes)',flush=True)
    return target


def finish(root,modes):
    ok=True
    for name in ('room','train'):
        dest=root/name
        if not dest.is_dir():ok=False;continue
        DEV5['regression'](dest)
        if REFERENCE in modes and FAST in modes:
            ok=compare(dest) and ok
    archive(root)
    return ok


if __name__=='__main__':
    try:sys.exit(DEV5['main'](MODES,finish))
    except (OSError,ValueError) as e:print('ERROR:',e,file=sys.stderr);sys.exit(1)
