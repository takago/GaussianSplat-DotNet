#!/usr/bin/env python3
"""No GPU: test dev6 report, exact parity failure detection and lite archive."""
import csv
from pathlib import Path
import runpy
import tarfile
import tempfile

m=runpy.run_path(str(Path(__file__).with_name('dev6-evaluate.py')))
with tempfile.TemporaryDirectory() as td:
    root=Path(td)/'dev6';root.mkdir();dest=root/'room';dest.mkdir()
    rows=[]
    for i in range(2):
        for mode in (m['REFERENCE'],m['FAST']):
            rows.append(dict(model='room',budget=50,radius=2,guard='reject20',view=str(i),mode=mode,N=50,eligible=100,
                             selection_sha256=str(i)*64,select_ms=10 if mode==m['REFERENCE'] else 5,select_ms_white=12 if mode==m['REFERENCE'] else 6))
    def write():
        with (dest/'comparison.csv').open('w',newline='') as f:
            w=csv.DictWriter(f,fieldnames=list(rows[0]));w.writeheader();w.writerows(rows)
    write();assert m['compare'](dest)
    rows[-1]['selection_sha256']='f'*64;write();assert not m['compare'](dest)
    rows[-1]['selection_sha256']='';write();assert not m['compare'](dest)
    rows.pop();write();assert not m['compare'](dest)
    (dest/'black.ppm').write_bytes(b'fake');(dest/'black.png').write_bytes(b'fake');(dest/'capture.log').write_text('test')
    (dest/'linked.log').symlink_to(dest/'capture.log')
    target=m['archive'](root)
    with tarfile.open(target) as t:
        names=t.getnames();assert all(Path(n).suffix in ('.csv','.json','.log','.txt') for n in names)
        assert 'dev6/room/capture.log' in names and 'dev6/room/linked.log' not in names
    assert m['archive'](root)==target
print('PASS: exact hash parity, mismatch/missing hash/missing capture, numeric-only atomic archive')
