#!/usr/bin/env python3
"""Compare matched black/white captures. Background sensitivity is a proxy, not exact alpha."""
import argparse
import json
import math
import runpy
from pathlib import Path
import numpy as np

read_ppm=runpy.run_path(str(Path(__file__).with_name('reference-matrix.py')))['read_ppm']
def read(path):
    w,h,data=read_ppm(path)
    return np.frombuffer(data,dtype=np.uint8).reshape(h,w,3).astype(np.float32)/255

def compare(rb,rw,cb,cw):
    if not (rb.shape==rw.shape==cb.shape==cw.shape):raise ValueError('Capture sizes differ')
    ref=np.clip((rw-rb).mean(axis=2),0,1)
    candidate=np.clip((cw-cb).mean(axis=2),0,1)
    mask=ref<=.10
    def psnr(a,b):
        mse=float(np.mean((a-b)**2));return 'inf' if mse==0 else -10*math.log10(mse)
    return dict(psnr_black_db=psnr(rb,cb),psnr_white_db=psnr(rw,cw),
                reference_opaque_proxy_pixels=int(mask.sum()),
                candidate_gap_proxy_fraction=float((candidate[mask]>=.50).mean()) if mask.any() else None,
                mean_background_sensitivity_in_reference_mask=float(candidate[mask].mean()) if mask.any() else None)

if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('captures',nargs=4,metavar='PPM',help='full black, full white, candidate black, candidate white')
    a=p.parse_args();print(json.dumps(compare(*(read(f) for f in a.captures)),indent=2))
