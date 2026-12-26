#!/usr/bin/env python3
"""Fresh-process CPU full-load benchmark. Supply matching PLY/SPLAT/SPZ files."""
import argparse
import csv
import json
import os
from pathlib import Path
import shutil
import statistics
import subprocess

root = Path(__file__).resolve().parents[1]
p = argparse.ArgumentParser(description=__doc__)
p.add_argument('models', nargs='+', type=Path)
p.add_argument('--repeat', type=int, default=3)
p.add_argument('--output', type=Path, default=root/'test-logs/spz-bench.csv')
a = p.parse_args()
if not 1 <= a.repeat <= 20:
    p.error('--repeat must be 1..20')
models = [m.resolve(strict=True) for m in a.models]
for model in models:
    if not model.is_file() or model.suffix.lower() not in ('.ply', '.splat', '.spz'):
        p.error(f'Not a supported benchmark file: {model}')
dotnet = os.environ.get('DOTNET') or shutil.which('dotnet') or str(Path.home()/'.dotnet/dotnet')
project = root/'tests/SpzSmoke/SpzSmoke.csproj'
subprocess.run([dotnet, 'build', '-c', 'Release', str(project)], cwd=root, check=True)
dll = project.parent/'bin/Release/net10.0/SpzSmoke.dll'
a.output.parent.mkdir(parents=True, exist_ok=True)
rows = []
with a.output.open('w', newline='') as out:
    writer = None
    # Interleave formats per round to reduce systematic cache/temperature bias.
    for round_no in range(1, a.repeat+1):
        for model in models:
            result = subprocess.run([dotnet, str(dll), '--bench', str(model)], cwd=root, text=True, capture_output=True)
            if result.returncode:
                raise RuntimeError(f'Load failed: {model}\n{result.stdout}\n{result.stderr}')
            row = dict(round=round_no, **json.loads(result.stdout.strip()))
            if writer is None:
                writer = csv.DictWriter(out, fieldnames=list(row)); writer.writeheader()
            writer.writerow(row); out.flush(); rows.append(row)
            print(f'{model.name}: {row["decode_ms"]:.2f} ms, peak RSS {row["peak_process_rss_bytes"]/1048576:.1f} MiB, retained {row["retained_count"]}/{row["source_count"]}', flush=True)
for model in dict.fromkeys(models):
    r = [x for x in rows if x['path'] == str(model)]
    print(f'Median {model.name}: {statistics.median(x["decode_ms"] for x in r):.2f} ms; {r[0]["file_bytes"]} bytes; peak RSS {statistics.median(x["peak_process_rss_bytes"] for x in r)/1048576:.1f} MiB')
if len({(x['source_count'],x['retained_count']) for x in rows})>1:
    print('WARNING: source/retained counts differ; not a controlled like-for-like comparison.')
print(f'CSV: {a.output}; OS file cache not flushed, peak RSS includes runtime, no GPU measurements.')
