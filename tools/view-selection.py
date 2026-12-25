#!/usr/bin/env python3
"""Offline static SPLAT view-selection experiment; requires NumPy, no renderer changes."""
import argparse, csv, importlib.util, json, os, re, subprocess, sys, tempfile, time
from pathlib import Path
import numpy as np

ROOT=Path(__file__).resolve().parents[1]
_spec=importlib.util.spec_from_file_location('reference_matrix',Path(__file__).with_name('reference-matrix.py'))
_ref=importlib.util.module_from_spec(_spec); _spec.loader.exec_module(_ref)
DT=np.dtype([('p','<f4',3),('s','<f4',3),('rgba','u1',4),('q','u1',4)])
MODES=('screen-area','screen-detail','screen-balanced')
LIMIT=2097152


def projected(records, camera, fraction, radius):
    """Return source IDs, alpha-weighted screen area, detail scores and 8x8 tile IDs.
    Camera is OpenCV +Z forward, +Y down, rotation columns camera-to-world.
    Uses exact perspective Jacobian but approximate bounding-box overlap and no occlusion.
    """
    w,h=int(camera['width']),int(camera['height']); fx,fy=float(camera['fx']),float(camera['fy'])
    pos=np.asarray(camera['position'],dtype=np.float64); R=np.asarray(camera['rotation'],dtype=np.float64)
    if pos.shape!=(3,) or R.shape!=(3,3) or not np.isfinite(pos).all() or not np.isfinite(R).all() or not np.allclose(R.T@R,np.eye(3),atol=.01) or np.linalg.det(R)<.99 or min(w,h,fx,fy)<=0: raise ValueError('Invalid camera')
    R=R/np.linalg.norm(R,axis=0); cap=(fraction*min(w,h))**2
    parts=[]
    for start in range(0,len(records),65536):
        block=records[start:start+65536]; p=block['p'].astype(np.float64); s=block['s'].astype(np.float64); a=block['rgba'][:,3].astype(np.float64)/255
        if not np.isfinite(p).all() or not np.isfinite(s).all() or (s<=0).any(): raise ValueError('Invalid SPLAT position/scale')
        cam=(p-pos)@R; valid=(cam[:,2]>=.2)&(cam[:,2]<=200)&(a>=1/255)
        idx=np.flatnonzero(valid)
        if not len(idx):continue
        p=cam[idx]; s=s[idx]; a=a[idx]; q=(block['q'][idx].astype(np.float64)-128)/128
        norm=np.linalg.norm(q,axis=1); zero=norm**2<=1e-12; q[zero]=[1,0,0,0]; norm[zero]=1; q/=norm[:,None]
        qw,x,y,z=q.T
        axes=np.empty((len(idx),3,3)); axes[:,0,:]=np.stack([1-2*(y*y+z*z),2*(x*y-qw*z),2*(x*z+qw*y)],axis=1)
        axes[:,1,:]=np.stack([2*(x*y+qw*z),1-2*(x*x+z*z),2*(y*z-qw*x)],axis=1)
        axes[:,2,:]=np.stack([2*(x*z-qw*y),2*(y*z+qw*x),1-2*(x*x+y*y)],axis=1)
        axes=(R.T@axes)*s[:,None,:]
        depth=p[:,2]; rx=p[:,0]/depth; ry=p[:,1]/depth
        u=(axes[:,0,:]-rx[:,None]*axes[:,2,:])*(fx/depth)[:,None]
        v=(axes[:,1,:]-ry[:,None]*axes[:,2,:])*(fy/depth)[:,None]
        xx=np.sum(u*u,axis=1); yy=np.sum(v*v,axis=1); xy=np.sum(u*v,axis=1)
        largest=.5*(xx+yy+np.hypot(xx-yy,2*xy))
        cx=fx*rx+w/2; cy=fy*ry+h/2; ex=radius*np.sqrt(xx); ey=radius*np.sqrt(yy)
        ix=np.maximum(0,np.minimum(w,cx+ex)-np.maximum(0,cx-ex)); iy=np.maximum(0,np.minimum(h,cy+ey)-np.maximum(0,cy-ey))
        # AABB overlap is only an approximate visibility weight, not ellipse integration.
        overlap=(ix/np.maximum(2*ex,1e-20))*(iy/np.maximum(2*ey,1e-20))
        area=np.sqrt(np.maximum(0,xx*yy-xy*xy))*overlap
        keep=np.isfinite(largest)&(largest<=cap)&(area>0)
        tile=np.clip((cx/w*8).astype(np.int64),0,7)+8*np.clip((cy/h*8).astype(np.int64),0,7)
        parts.append((idx[keep]+start,(a*area)[keep],(a*np.sqrt(area))[keep],tile[keep]))
    if not parts or not sum(len(p[0]) for p in parts):raise ValueError('No eligible visible splats')
    return tuple(np.concatenate([p[i] for p in parts]) for i in range(4))


def select(features, count, mode):
    ids,area,detail,tiles=features; count=min(count,len(ids)); score=detail if mode=='screen-detail' else area
    order=np.lexsort((ids,-score)); chosen=order[:count]
    if mode=='screen-balanced':
        # Reserve 25% of the budget for equal quotas in occupied tiles; fill remaining globally.
        occupied=np.unique(tiles); quota=(count//4)//len(occupied)
        reserve=np.concatenate([order[tiles[order]==t][:quota] for t in occupied]); mask=np.zeros(len(ids),dtype=bool); mask[reserve]=True
        chosen=np.concatenate((reserve,order[~mask[order]][:count-len(reserve)]))
    return np.sort(ids[chosen])


def verified_reference(directory, plan, cap):
    m=json.loads((directory/'manifest.json').read_text())
    expected_guard=dict(max_sigma_px=0,max_sigma_fraction=plan['fraction'],oversize='reject',center_margin=0,near_sigma=0,radius=plan['radius'])
    expected=dict(model_sha256=plan['model_sha256'],camera_sha256=plan['camera_sha256'],camera_index=plan['camera_index'],reference_cap=cap,source_count=cap,raw_colors=False,guard=expected_guard)
    if any(m.get(k)!=v for k,v in expected.items()):raise ValueError('Reference manifest does not match model, camera or projection settings')
    image=directory/f'{cap}-uniform.ppm'; log=directory/f'{cap}-uniform.txt'
    capture_stats(image,log,plan['width'],plan['height'],cap)
    return image


def capture_stats(image,log,w,h,cap):
    if _ref.read_ppm(image)[:2]!=(w,h):raise ValueError('Unexpected capture dimensions')
    matches=re.findall(r'^Reference .*?: (\d+)x(\d+) N=(\d+) submitted=(\d+) cull=([\d.]+) ms sort=([\d.]+) ms upload=([\d.]+) ms; (.+)$',log.read_text(errors='replace'),re.M)
    if len(matches)!=1:raise ValueError('Missing unique capture completion log')
    x,y,n,submitted,cull,sort,upload,path=matches[0]
    if (int(x),int(y))!=(w,h) or not 0<int(n)<=cap or int(submitted)!=int(n) or Path(path).name!=image.name:raise ValueError('Capture log mismatch')
    return dict(loaded=int(n),sort_ms=float(sort),upload_ms=float(upload))


def atomic_json(path,value):
    tmp=path.with_suffix('.tmp');tmp.write_text(json.dumps(value,indent=2)+'\n');tmp.replace(path)


def capture(dest,name,model,cap,mode,plan,allow_segv):
    image=dest/(name+'.ppm'); log=dest/(name+'.txt'); status=dest/(name+'.json')
    if status.exists():
        row=json.loads(status.read_text());capture_stats(image,log,plan['width'],plan['height'],cap)
        if row['image_sha256']!=_ref.sha256(image):raise ValueError(f'{name}: cached image changed')
        if row['exit_code'] and not allow_segv:raise ValueError(f'{name}: cached capture had nonzero exit; use --allow-post-capture-segv to reuse')
        print(name,'cached',flush=True);return row
    # Preserve incomplete attempts rather than accidentally accepting stale image.
    for f in (image,log):
        if f.exists():f.rename(f.with_name(f.name+f'.old-{time.time_ns()}'))
    cmd=[str(ROOT/'run.sh'),str(model),'--max',str(cap),'--sampling',mode,'--cameras',plan['cameras'],'--camera-index',str(plan['camera_index']),'--radius',str(plan['radius']),'--max-sigma-fraction',str(plan['fraction']),'--oversize','reject','--capture',str(image)]
    print(name,flush=True)
    with log.open('w') as f:result=subprocess.run(cmd,cwd=ROOT,stdout=f,stderr=subprocess.STDOUT,env={**os.environ,'LC_ALL':'C'})
    rc=result.returncode
    if rc and not (rc==-11 and allow_segv):raise RuntimeError(f'{name}: exit {rc}; see {log}; resume with --resume {dest}')
    stats=capture_stats(image,log,plan['width'],plan['height'],cap)
    if rc:print(f'WARNING {name}: SIGSEGV after capture completion; image retained, process failure recorded',flush=True)
    row=dict(case=name,cap=cap,exit_code=rc,image_sha256=_ref.sha256(image),**stats);atomic_json(status,row);return row


def main():
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('model',type=Path);p.add_argument('--cameras',required=True,type=Path);p.add_argument('--camera-index',type=int,default=0);p.add_argument('--counts',nargs='+',type=int,default=[25000,50000]);p.add_argument('--fraction',type=float,default=.2);p.add_argument('--radius',type=float,default=3);p.add_argument('--reference-dir',type=Path,help='Matching full reference-matrix directory');p.add_argument('--resume',type=Path);p.add_argument('--allow-post-capture-segv',action='store_true');p.add_argument('--select-only',action='store_true',help='Export subsets without any renderer calls');a=p.parse_args()
    model=a.model.resolve(strict=True);cams=a.cameras.resolve(strict=True); size=model.stat().st_size
    if model.suffix.lower()!='.splat' or not size or size%32 or size//32>LIMIT:p.error('Expected nonempty 32-byte SPLAT within renderer capacity')
    n=size//32; counts=sorted(set(a.counts)); cameras=json.loads(cams.read_text())
    if not counts or min(counts)<1 or max(counts)>n or not 0<=a.camera_index<len(cameras) or not 0<a.fraction<=1 or not 1<=a.radius<=3:p.error('Invalid counts, camera or guard')
    camera=cameras[a.camera_index];plan=dict(model=str(model),model_sha256=_ref.sha256(model),cameras=str(cams),camera_sha256=_ref.sha256(cams),camera_index=a.camera_index,source_count=n,width=camera['width'],height=camera['height'],counts=counts,fraction=a.fraction,radius=a.radius,select_only=a.select_only,reference_dir=str(a.reference_dir.resolve()) if a.reference_dir else None,algorithm='view-selection-v1')
    logs=ROOT/'test-logs';logs.mkdir(exist_ok=True);dest=a.resume.resolve(strict=True) if a.resume else Path(tempfile.mkdtemp(prefix='view-selection-',dir=logs)); print('Output:',dest,flush=True)
    manifest=dest/'manifest.json'
    if a.resume:
        if json.loads(manifest.read_text())!=plan:raise ValueError('Resume manifest mismatch; repeat original arguments')
    else:atomic_json(manifest,plan)
    records=np.memmap(model,dtype=DT,mode='r');t=time.perf_counter();features=projected(records,camera,a.fraction,a.radius);print(f'Eligible {len(features[0]):,}/{n:,}; projection {time.perf_counter()-t:.3f}s',flush=True)
    rows=[];reference=None
    if not a.select_only:
        if a.reference_dir:
            reference=verified_reference(a.reference_dir.resolve(),plan,n)
            provenance=dict(path=str(reference),sha256=_ref.sha256(reference),provenance='existing full reference; process exit not independently verified')
            if (dest/'reference.json').exists() and json.loads((dest/'reference.json').read_text())!=provenance:raise ValueError('Reused reference changed since previous run')
            atomic_json(dest/'reference.json',provenance)
        else:
            capture(dest,'full-reference',model,n,'uniform',plan,a.allow_post_capture_segv);reference=dest/'full-reference.ppm'
    for count in counts:
        if not a.select_only:
            name=f'{count}-importance';row=capture(dest,name,model,count,'importance',plan,a.allow_post_capture_segv);rows.append({**row,**_ref.compare(reference,dest/(name+'.ppm'))})
        for mode in MODES:
            name=f'{count}-{mode}';t=time.perf_counter();ids=select(features,count,mode);out=dest/(name+'.splat');tmp=out.with_suffix('.tmp');records[ids].tofile(tmp);tmp.replace(out);print(f'{name}: selected {len(ids):,}; ranking/export {time.perf_counter()-t:.3f}s',flush=True)
            if not a.select_only:
                row=capture(dest,name,out,len(ids),'uniform',plan,a.allow_post_capture_segv);rows.append({**row,**_ref.compare(reference,dest/(name+'.ppm'))})
        if rows:
            with (dest/'comparison.csv').open('w',newline='') as f:
                writer=csv.DictWriter(f,fieldnames=list(rows[0]));writer.writeheader();writer.writerows(rows)
    print('Completed offline experiment; no FPS or live view-selection validation.',dest)

if __name__=='__main__':
    try:main()
    except (OSError,ValueError,RuntimeError) as e:print('ERROR:',e,file=sys.stderr);sys.exit(1)
