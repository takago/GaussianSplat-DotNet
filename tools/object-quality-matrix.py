#!/usr/bin/env python3
"""Automated Linux Object / Scene interior quality captures using the existing renderer."""
import argparse
import csv
import hashlib
import html
import json
import math
import os
from pathlib import Path
import re
import runpy
import signal
import struct
import subprocess
import sys
import time
import zlib

import numpy as np

ROOT = Path(__file__).resolve().parents[1]
LIMIT = 2_097_152
BASELINE_MODES = ['Uniform', 'Importance', 'ImportanceArea', 'SurfaceArea', 'FixedScreenArea', 'Dynamic']
MODES = BASELINE_MODES + ['SpatialSurfaceArea', 'LocalCoverage', 'LocalCoverageFine', 'LocalCoverageUltraFine', 'LocalCoverageFineScale125', 'LocalCoverageFineScale150', 'LocalCoverageFineScale200', 'LocalCoverageFineAdaptive', 'LocalCoverageFineTangential']
SCENE_MODES = ['Dynamic', 'CostZero', 'CostHigh', 'CenterWeighted', 'TileCoverage', 'CenterTileCoverage', 'CenterTileCoverageFine', 'CenterWeighted2', 'CenterWeighted3', 'CenterTileCoverageFineFast', 'CenterTileCoverageFine25', 'CenterTileCoverageFine50', 'CenterTileCoverageFineWeight2', 'DynamicAdaptive', 'TileFineAdaptive', 'TileWeight2Adaptive', 'TileWeight2Tangential', 'TileWeight2Structure', 'TileWeight2Soft125', 'TileWeight2Soft150', 'TileWeight2Soft175', 'TileWeight2Relaxed150', 'LiveWeight2', 'LiveWeight4', 'LiveWeight8', 'LiveCenterFirst50', 'LiveCenterFirst75', 'LiveCenterFirst90', 'LiveRoundedRect', 'LiveAdaptiveRoundedRect']
MERGE_MODES = [f'Merge{p}{m}' for p in (75,50,25) for m in ('Full','Dynamic','Tile')]
MERGE_MODES += [f'Merge{p}{policy}{m}' for p,policy in ((75,'Overlap'),(50,'Wide')) for m in ('Full','Dynamic','Tile')]
MERGE_DIAGNOSTICS=('policy','probes','probe_limited','early_stopped',*('reject_'+k for k in ('used','color','alpha','shape','orientation','depth','distance','covariance','growth','invalid')))
SCENE_MODES += MERGE_MODES
read_ppm = runpy.run_path(str(ROOT/'tools/reference-matrix.py'))['read_ppm']
sha256 = runpy.run_path(str(ROOT/'tools/reference-matrix.py'))['sha256']


def dump(path, obj):
    tmp = path.with_suffix(path.suffix+'.tmp')
    tmp.write_text(json.dumps(obj, indent=2, allow_nan=False)+'\n', encoding='utf-8')
    tmp.replace(path)


def image(path):
    w,h,b = read_ppm(path)
    return np.frombuffer(b, np.uint8).reshape(h,w,3).astype(np.float32)/255


def png(path, rgb):
    a = np.ascontiguousarray(rgb, dtype=np.uint8)
    h,w,c = a.shape
    if c != 3: raise ValueError('Expected RGB')
    def chunk(t,d):
        return struct.pack('>I',len(d))+t+d+struct.pack('>I',zlib.crc32(t+d)&0xffffffff)
    data = b'\x89PNG\r\n\x1a\n'+chunk(b'IHDR',struct.pack('>IIBBBBB',w,h,8,2,0,0,0))
    data += chunk(b'IDAT',zlib.compress(b''.join(b'\0'+row.tobytes() for row in a),6))+chunk(b'IEND',b'')
    path.write_bytes(data)


def rgb8(a): return np.rint(np.clip(a,0,1)*255).astype(np.uint8)


def frac(n,d): return float(n/d) if d else None


def psnr(a,b):
    mse=float(np.mean((a-b)**2)); return 'inf' if mse==0 else -10*math.log10(mse)


def metrics(rb,rw,cb,cw):
    if not rb.shape==rw.shape==cb.shape==cw.shape: raise ValueError('Capture sizes differ')
    h,w,_=rb.shape
    dr=(rw-rb).mean(axis=2); dc=(cw-cb).mean(axis=2)
    r=np.clip(dr,0,1); c=np.clip(dc,0,1)
    mask=r<=.10; gap=mask&(c>=.50)
    # Central 50% of image width/height, not a perceptual model of the viewer.
    center=np.zeros((h,w),bool); center[h//4:h-h//4,w//4:w-w//4]=True
    # Interior of the opaque reference: remove an edge band of 4 pixels (L-infinity).
    interior=mask.copy()
    pad=np.pad(mask,4,constant_values=False)
    for dy in range(9):
        for dx in range(9): interior &= pad[dy:dy+h,dx:dx+w]
    out={}
    for name,region in [('all',np.ones_like(mask)),('center',center),('edge',~center),('interior',interior)]:
        den=int(np.count_nonzero(mask&region)); num=int(np.count_nonzero(gap&region))
        out.update({name+'_ref_pixels':den,name+'_gap_pixels':num,name+'_gap_fraction':frac(num,den)})
    tiles=[]
    for iy,ys in enumerate(np.array_split(np.arange(h),8)):
        for ix,xs in enumerate(np.array_split(np.arange(w),8)):
            sel=np.ix_(ys,xs); den=int(mask[sel].sum()); num=int(gap[sel].sum())
            tiles.append(dict(x=ix,y=iy,ref_pixels=den,gap_pixels=num,gap_fraction=frac(num,den)))
    ratios=[t['gap_fraction'] for t in tiles if t['ref_pixels']>=16]
    # Background sensitivity is NOT calibrated linear alpha. Negative differences flag capture problems.
    rs=r<.50; cs=c<.50
    out.update(opaque_tiles=len(ratios),tile_gap_gt_05_fraction=frac(sum(x>.05 for x in ratios),len(ratios)),
        tile_gap_gt_20_fraction=frac(sum(x>.20 for x in ratios),len(ratios)),
        tile_gap_p95=float(np.percentile(ratios,95)) if ratios else None,
        silhouette_proxy_iou=frac(int((rs&cs).sum()),int((rs|cs).sum())),
        center_iou=frac(int((rs&cs&center).sum()),int(((rs|cs)&center).sum())),
        center_psnr_black_db=psnr(rb[center],cb[center]),center_psnr_white_db=psnr(rw[center],cw[center]),
        false_coverage_fraction=frac(int(((r>=.9)&(c<.5)).sum()),int((r>=.9).sum())),
        sensitivity_mae=float(np.mean(abs(r-c))),psnr_black_db=psnr(rb,cb),psnr_white_db=psnr(rw,cw),
        ref_background_signal_pixels=int((r>.75).sum()),candidate_background_signal_pixels=int((c>.75).sum()),
        ref_negative_fraction=float((dr<-.05).mean()),candidate_negative_fraction=float((dc<-.05).mean()))
    overlay=rgb8(cb*.65); overlay[gap]=[255,45,35]; overlay[gap&center]=[255,180,0]
    # Orange = central missing region; red = peripheral missing region.
    return out,tiles,overlay


def plan(a):
    if a.kind=='scene':
        if getattr(a,'scene_cameras',None):
            if a.views: raise ValueError('Use --camera-indices, not --views, with reference cameras')
            a.scene_cameras=a.scene_cameras.resolve(strict=True)
            if a.scene_cameras.stat().st_size>16*1024*1024:raise ValueError('Camera JSON exceeds 16 MiB')
            cameras=json.loads(a.scene_cameras.read_text())
            if not isinstance(cameras,list) or not 0<len(cameras)<=10000:raise ValueError('Expected nonempty original cameras.json array')
            indices=list(dict.fromkeys(a.camera_indices if a.camera_indices is not None else range(len(cameras))))
            if any(not 0<=i<len(cameras) for i in indices):raise ValueError('Reference camera index out of range')
            a.reference_cameras={}
            for i in indices:
                c=cameras[i];pos=c['position'];w,h=c['width'],c['height'];fx,fy=c['fx'],c['fy']
                if len(pos)!=3 or not all(math.isfinite(x) for x in pos) or not all(math.isfinite(x) and x>0 for x in (w,h,fx,fy)):raise ValueError('Invalid reference camera')
                a.reference_cameras[i]=c
            return [(0,0,*a.reference_cameras[i]['position'],i) for i in indices]
        # Positions are decoded source coordinates, not bounds-relative orbit views.
        # Origin and a short horizontal offset are hypotheses, not recovered capture poses.
        views=[(y,0,x,0,0) for x in (0,.5) for y in (0,90,180,270)]
        if a.profile!='quick': views += [(y,p,0,0,0) for y in (0,90,180,270) for p in (-25,25)]
        if a.profile=='extended': views += [(y,0,0,0,z) for z in (-.5,.5) for y in (0,90,180,270)]
        if a.views: views=[tuple(map(float,s.split(','))) for s in a.views]
        if any(len(v)!=5 or not all(math.isfinite(x) for x in v) or abs(v[1])>80 or any(abs(x)>1e7 for x in v[2:]) for v in views): raise ValueError('Expected scene view yaw,pitch,source-x,source-y,source-z')
        return list(dict.fromkeys(views))
    views=[(y,0,1) for y in ([0,90,180,270] if a.profile=='quick' else range(0,360,45))]
    if a.profile!='quick': views += [(0,-30,1),(0,30,1),(0,0,.6),(90,0,.6)]
    if a.profile=='extended': views += [(180,-30,1),(180,30,1),(180,0,.6),(270,0,.6),(0,0,1.6),(180,0,1.6)]
    if a.views: views=[tuple(map(float,s.split(','))) for s in a.views]
    if any(len(v)!=3 or not all(math.isfinite(x) for x in v) or abs(v[1])>80 or not .25<=v[2]<=4 for v in views): raise ValueError('Invalid view yaw,pitch,distance')
    return list(dict.fromkeys(views))


def model_meta(path):
    p=Path(path).resolve(strict=True)
    if p.suffix.lower() not in ('.spz','.ply','.splat'): raise ValueError('Expected SPZ, PLY or SPLAT')
    meta=dict(path=str(p),sha256=sha256(p),bytes=p.stat().st_size)
    if p.suffix.lower()=='.spz':
        with p.open('rb') as f: h=f.read(32)
        if len(h)!=32 or h[:4]!=b'NGSP': raise ValueError('Expected SPZ v4')
        version,n,degree,fracbits,flags,streams,toc=struct.unpack_from('<IIBBBBI',h,4)
        if version!=4 or not 0<n<=LIMIT: raise ValueError('Unsupported SPZ version/count')
        meta.update(source_count=n,spz_version=version,sh_degree=degree,fractional_bits=fracbits,flags=flags,streams=streams,toc=toc)
    return meta


def run_process(cmd, log, timeout):
    start=time.monotonic()
    env=dict(os.environ,LC_ALL='C')
    with log.open('w',encoding='utf-8') as f:
        proc=subprocess.Popen(cmd,cwd=ROOT,env=env,stdout=f,stderr=subprocess.STDOUT,start_new_session=True)
        try: rc=proc.wait(timeout=timeout)
        except BaseException:
            try: os.killpg(proc.pid,signal.SIGKILL)
            except ProcessLookupError: pass
            proc.wait(); raise
    if rc: raise RuntimeError(f'exit {rc}; see {log}')
    return (time.monotonic()-start)*1000


def parse_log(log):
    text=log.read_text(errors='replace')
    lines=[s for s in text.splitlines() if s.startswith('ObjectCapture mode=')]
    refs=re.findall(r'N=(\d+) submitted=(\d+) cull=([\d.]+) ms sort=([\d.]+) ms upload=([\d.]+) ms',text)
    if len(lines)!=1 or len(refs)!=1: raise ValueError('Missing or duplicate capture statistics')
    fields=dict(re.findall(r'(\w+)=([^\s]+)',lines[0]))
    setup=[s for s in text.splitlines() if s.startswith('ObjectCaptureSetup ')]
    if len(setup)!=1: raise ValueError('Missing renderer setup statistics: rebuild the dev1 Viewer')
    fields.update(dict(re.findall(r'(\w+)=([^\s]+)',setup[0])))
    n,submitted,cull,sort,upload=refs[0]
    if int(n)!=int(fields['N']) or int(submitted)!=int(n): raise ValueError('Unexpected draw count')
    stats={k:int(fields[k]) for k in ('source','valid','N','eligible','managed_bytes')}
    stats.update({k:float(fields[k]) for k in ('select_ms','model_ms','load_ms','renderer_ms','data_upload_ms','norm_scale','yaw','pitch','distance_factor','radius')})
    stats.update(sort_ms=float(sort),index_upload_ms=float(upload),mode=fields['mode'],guard=fields['guard'],background=fields['background'])
    hashes=re.findall(r'^SceneSelectionHash sha256=([0-9a-f]{64})$',text,re.M)
    if len(hashes)>1:raise ValueError('Duplicate Scene selection hash')
    if hashes:stats['selection_sha256']=hashes[0]
    scales=[s for s in text.splitlines() if s.startswith('SceneScale ')]
    if len(scales)>1:raise ValueError('Duplicate SceneScale statistics')
    if scales:
        values=dict(re.findall(r'(\w+)=([^\s]+)',scales[0]))
        for k in ('expanded','guard_limited'):stats['scale_'+k]=int(values[k])
        for k in ('mean_scale','max_scale','area_ratio','analysis_ms','apply_ms'):stats['scale_'+k]=float(values[k])
        if not (0<=stats['scale_expanded']<=stats['N'] and 0<=stats['scale_guard_limited']<=stats['N'] and 1<=stats['scale_mean_scale']<=stats['scale_max_scale']<=2.000001 and 1-1e-6<=stats['scale_area_ratio']<=4.00001 and all(math.isfinite(stats['scale_'+k]) and stats['scale_'+k]>=0 for k in ('analysis_ms','apply_ms'))):raise ValueError('Invalid SceneScale statistics')
        if 'projected_area_ratio' in values:
            ratio=float(values['projected_area_ratio'])
            if not 1-1e-6<=ratio<=4.00001:raise ValueError('Invalid projected area ratio')
            stats['scale_projected_area_ratio']=ratio
        if 'cache_hit' in values:
            hit=int(values['cache_hit'])
            if hit not in (0,1):raise ValueError('Invalid cache hit flag')
            stats['scale_cache_hit']=hit
    merges=[s for s in text.splitlines() if s.startswith('SceneMerge ')]
    if len(merges)>1:raise ValueError('Duplicate SceneMerge statistics')
    if merges:
        values=dict(re.findall(r'(\w+)=([^\s]+)',merges[0]))
        for k in ('input','output','target','passes','alpha_clamped'):stats['merge_'+k]=int(values[k])
        stats['merge_ms']=float(values['merge_ms']);stats['merge_sha256']=values['sha256']
        if not re.fullmatch('[0-9a-f]{64}',stats['merge_sha256']):raise ValueError('Invalid reduced model hash')
        if not (stats['merge_input']==stats['valid'] and 1<=stats['merge_target']<=stats['merge_output']<=stats['merge_input'] and 0<=stats['merge_passes']<=(8 if values.get('policy')=='Wide' else 6) and 0<=stats['merge_alpha_clamped']<=stats['merge_input']-stats['merge_output'] and math.isfinite(stats['merge_ms']) and stats['merge_ms']>=0):raise ValueError('Invalid merge statistics')
        if 'policy' in values:
            policy=values['policy'];stats['merge_policy']=policy
            if policy not in ('Legacy','Overlap','Wide'):raise ValueError('Invalid merge policy')
            for k in MERGE_DIAGNOSTICS[1:]:stats['merge_'+k]=int(values[k])
            rejected=sum(stats['merge_'+k] for k in MERGE_DIAGNOSTICS if k.startswith('reject_'))
            if (any(stats['merge_'+k]<0 for k in MERGE_DIAGNOSTICS[1:]) or stats['merge_probes']!=rejected+stats['merge_input']-stats['merge_output'] or stats['merge_probe_limited']>rejected or stats['merge_early_stopped'] not in (0,1) or (stats['merge_early_stopped'] and (policy!='Wide' or stats['merge_passes']<4 or stats['merge_passes']>=8 or stats['merge_output']<=stats['merge_target']))):raise ValueError('Invalid merge diagnostics')
    return stats


def capture(a, dest, model, mode, budget, radius, guard, view, bg):
    file=dest/(bg+'.ppm'); log=dest/(bg+'.log'); done=dest/(bg+'.json'); rss=dest/(bg+'.rss')
    dest.mkdir(parents=True,exist_ok=True)
    if done.exists() and file.exists() and log.exists():
        saved=json.loads(done.read_text())
        if saved['image_sha256']==sha256(file) and saved['log_sha256']==sha256(log):
            read_ppm(file); return saved
    for p in (file,log,done,rss): p.unlink(missing_ok=True)
    scene=a.kind=='scene'
    cmd=[str(ROOT/'run.sh'),'--scene-capture' if scene else '--object-capture',model['path'],mode,str(budget),str(radius),str(view[0]),str(file),bg,guard,str(view[1]),str(1 if scene else view[2]),str(a.width),str(a.height)]
    if scene:
        cmd.extend([*(str(x) for x in view[2:5]),str(a.scene_size)])
        if getattr(a,'scene_cameras',None):cmd.extend([str(a.scene_cameras),str(view[5])])
    if Path('/usr/bin/time').is_file(): cmd=['/usr/bin/time','-f','%M','-o',str(rss)]+cmd
    wall=run_process(cmd,log,a.timeout)
    stats=parse_log(log); w,h,_=read_ppm(file)
    if (w,h)!=(a.width,a.height): raise ValueError('Wrong capture dimensions')
    if stats['mode']!=mode or stats['guard']!=str(guard=='reject20') or stats['background']!=bg: raise ValueError('Unexpected capture configuration')
    if 'source_count' in model and stats['source']!=model['source_count']: raise ValueError('Unexpected source count')
    if any(not math.isclose(stats[k],v,abs_tol=1e-5) for k,v in zip(('yaw','pitch','distance_factor','radius'),(view[0],view[1],1 if scene else view[2],radius))): raise ValueError('Unexpected camera/radius')
    if scene:
        lines=[line for line in log.read_text(errors='replace').splitlines() if line.startswith('SceneCapture ')]
        if len(lines)!=1: raise ValueError('Missing scene camera statistics')
        fields=dict(re.findall(r'(\w+)=([^\s]+)',lines[0]))
        keys=('source_x','source_y','source_z','scene_size','near','far')
        stats.update({k:float(fields[k]) for k in keys})
        stats['inside_bounds']=fields['inside_bounds']=='True'
        reference=getattr(a,'scene_cameras',None)
        near,far=(.2*stats['norm_scale'],200*stats['norm_scale']) if reference else (.05,200)
        if not all(math.isclose(stats[k],v,rel_tol=2e-6,abs_tol=1e-6) for k,v in zip(keys,(*view[2:5],a.scene_size,near,far))): raise ValueError('Scene camera mismatch')
        if reference:
            refs=[line for line in log.read_text(errors='replace').splitlines() if line.startswith('SceneReference ')]
            if len(refs)!=1:raise ValueError('Missing reference camera statistics')
            fields=dict(re.findall(r'(\w+)=([^\s]+)',refs[0]));i=view[5];c=a.reference_cameras[i]
            stats.update(reference_camera_index=int(fields['index']),reference_fx=float(fields['fx']),reference_fy=float(fields['fy']))
            if stats['reference_camera_index']!=i or not math.isclose(stats['reference_fx'],c['fx']*a.width/c['width'],rel_tol=2e-6) or not math.isclose(stats['reference_fy'],c['fy']*a.height/c['height'],rel_tol=2e-6):raise ValueError('Reference intrinsics mismatch')
    if mode=='Full' and stats['N']!=stats['valid']: raise ValueError('Full reference is not full')
    if mode not in ('Full','FixedScreenArea',*SCENE_MODES) and stats['N']!=min(budget,stats['valid']): raise ValueError('Incorrect fixed budget')
    if mode in MERGE_MODES:
        policy='Overlap' if 'Overlap' in mode else 'Wide' if 'Wide' in mode else 'Legacy'
        if stats.get('merge_policy','Legacy')!=policy:raise ValueError('Merge policy mismatch')
        if stats.get('merge_target')!=(stats['valid']*int(mode[5:7])+99)//100:raise ValueError('Merge target mismatch')
        if mode.endswith('Full'):
            if stats['N']!=stats['merge_output'] or stats['eligible']!=stats['merge_output']:raise ValueError('Reduced Full is not full')
        elif not 0<stats['N']<=min(budget,stats['merge_output']):raise ValueError('Invalid reduced selection count')
    elif 'merge_output' in stats or not 0<stats['N']<=min(budget,stats['valid']): raise ValueError('Invalid selected count')
    stats.update(wall_ms=wall,peak_rss_kib=int(rss.read_text().strip()) if rss.exists() else None,image_sha256=sha256(file),log_sha256=sha256(log))
    dump(done,stats); return stats


def pair(a,dest,model,mode,budget,radius,guard,view):
    b=capture(a,dest,model,mode,budget,radius,guard,view,'black')
    w=capture(a,dest,model,mode,budget,radius,guard,view,'white')
    for k in ('source','valid','N','eligible','norm_scale','yaw','pitch','distance_factor','radius')+ (('source_x','source_y','source_z','scene_size','near','far','inside_bounds') if a.kind=='scene' else ()):
        if b[k]!=w[k]: raise ValueError(f'Black/white mismatch: {k}')
    for k in ('reference_camera_index','reference_fx','reference_fy','selection_sha256','scale_expanded','scale_guard_limited','scale_mean_scale','scale_max_scale','scale_area_ratio','scale_projected_area_ratio','scale_cache_hit','merge_input','merge_output','merge_target','merge_passes','merge_alpha_clamped','merge_sha256',*('merge_'+d for d in MERGE_DIAGNOSTICS)):
        if b.get(k)!=w.get(k):raise ValueError(f'Black/white mismatch: {k}')
    return b,w


def write_csv(path,rows):
    if not rows: return
    keys=list(dict.fromkeys(k for row in rows for k in row))
    tmp=path.with_suffix('.tmp')
    with tmp.open('w',newline='',encoding='utf-8') as f:
        writer=csv.DictWriter(f,fieldnames=keys);writer.writeheader();writer.writerows(rows)
    tmp.replace(path)


def aggregate(rows):
    groups={}
    for r in rows:
        key=tuple(r[k] for k in ('model','mode','budget','radius','guard'))
        groups.setdefault(key,[]).append(r)
    result=[]
    for key,rs in groups.items():
        o=dict(zip(('model','mode','budget','radius','guard'),key));o['views']=len(rs);o['metric_valid_views']=sum(all(r[k] is not None for k in ('center_gap_fraction','tile_gap_gt_05_fraction','all_gap_fraction')) for r in rs);o['background_unverified_views']=sum(r['ref_background_signal_pixels']==0 or r['candidate_background_signal_pixels']==0 for r in rs)
        for k in ('all_gap_fraction','center_gap_fraction','edge_gap_fraction','interior_gap_fraction','tile_gap_gt_05_fraction','silhouette_proxy_iou','center_iou','false_coverage_fraction','sensitivity_mae','select_ms','model_ms','peak_rss_kib','scale_expanded','scale_guard_limited','scale_mean_scale','scale_max_scale','scale_area_ratio','scale_analysis_ms','scale_apply_ms','scale_projected_area_ratio','scale_cache_hit','merge_input','merge_output','merge_target','merge_passes','merge_alpha_clamped'):
            values=[r[k] for r in rs if r.get(k) is not None]
            o[k+'_mean']=float(np.mean(values)) if values else None
            o[k+'_worst']=(min(values) if k in ('silhouette_proxy_iou','center_iou') else max(values)) if values else None
        for k in ('psnr_black_db','psnr_white_db','center_psnr_black_db','center_psnr_white_db'):
            values=[float(r[k]) for r in rs if r.get(k) not in (None,'inf')]
            o[k+'_finite_mean']=float(np.mean(values)) if values else None
            o[k+'_perfect_views']=sum(r.get(k)=='inf' for r in rs)
        o['count_shortfall_views']=sum(r['N']<min(r['budget'],r['valid']) for r in rs)
        result.append(o)
    return result


def matched_scene(rows,planned):
    """Compare all modes over exactly the same verified views and actual counts.
    Saturated views are reported separately; never silently rank incomplete groups.
    """
    groups={}
    for r in rows:
        key=tuple(r[k] for k in ('model','budget','radius','guard'))
        groups.setdefault(key,{}).setdefault(r['view'],{})[r['mode']]=r
    output=[];modes=planned['modes'];expected=len(planned['views'])
    for key,views in groups.items():
        if len(views)!=expected or any(set(v)!=set(modes) for v in views.values()):continue
        valid=[];short=[];unverified=0;unequal=0
        metrics=('center_gap_fraction','all_gap_fraction','tile_gap_gt_05_fraction')
        for v in views.values():
            if any((not r['inside_bounds'] and not planned.get('scene_cameras')) or r['ref_background_signal_pixels']==0 or r['candidate_background_signal_pixels']==0 or any(r[k] is None for k in metrics) for r in v.values()):
                unverified+=1;continue
            if len({r['N'] for r in v.values()})!=1:
                unequal+=1;continue
            if any(r['N']<min(r['budget'],r['valid']) for r in v.values()):short.append(v)
            else:valid.append(v)
        for label,selected in [('exact_budget',valid),('equal_count_shortfall',short)]:
            ranked=[]
            for mode in modes:
                q=dict(zip(('model','budget','radius','guard'),key),mode=mode,subset=label,matched_views=len(selected),planned_views=expected,unverified_views=unverified,unequal_count_views=unequal,exact_budget_views=len(valid),shortfall_views=len(short))
                for metric in (*metrics,'edge_gap_fraction','center_iou','center_psnr_black_db','center_psnr_white_db','select_ms','peak_rss_kib','false_coverage_fraction','psnr_black_db','psnr_white_db'):
                    vals=[float(v[mode][metric]) for v in selected if v[mode].get(metric) not in (None,'inf')]
                    q[metric+'_mean']=float(np.mean(vals)) if vals else None
                    if metric=='center_gap_fraction':q[metric+'_worst']=max(vals) if vals else None
                q['actual_count_mean']=float(np.mean([v[mode]['N'] for v in selected])) if selected else None
                q['delta_center_vs_dynamic']=float(np.mean([v[mode]['center_gap_fraction']-v['Dynamic']['center_gap_fraction'] for v in selected])) if selected and 'Dynamic' in modes else None
                q['matched_rank']=None;ranked.append(q)
            if selected:
                for rank,q in enumerate(sorted(ranked,key=lambda q:tuple(q[k+'_mean'] for k in metrics)+(q['mode'],)),1):q['matched_rank']=rank
            output.extend(ranked)
    return output


def report(dest,rows,errors,expected):
    esc=lambda v:html.escape(str(v))
    def fmt(v):return '—' if v is None else f'{v*100:.2f}%' if isinstance(v,(int,float)) else esc(v)
    summary=aggregate(rows)
    planned=json.loads((dest/'manifest.json').read_text())['settings']
    scene=planned.get('kind','object')=='scene'
    for r in summary:
        if not scene:
            rs=[v for v in rows if all(v[k]==r[k] for k in ('model','mode','budget','radius','guard'))]
            r['metric_valid_views']=sum(v['all_gap_fraction'] is not None and v['silhouette_proxy_iou'] is not None for v in rs)
        r['complete']=r['views']==len(planned['views'])
        if scene:r['outside_bounds_views']=sum(not v['inside_bounds'] for v in rows if all(v[k]==r[k] for k in ('model','mode','budget','radius','guard')))
        r['quality_rank']=None
    for key in set((r['model'],r['budget'],r['radius'],r['guard']) for r in summary):
        group=[r for r in summary if tuple(r[k] for k in ('model','budget','radius','guard'))==key]
        base=next((r for r in group if r['mode']==('Dynamic' if scene else 'SurfaceArea') and r['complete']),None)
        metric='center_gap_fraction_mean' if scene else 'all_gap_fraction_mean'
        for r in group:
            b=base[metric] if base else None
            v=r[metric]
            r[('center_gap_reduction_vs_dynamic' if scene else 'all_gap_reduction_vs_surfacearea')]=None if not b or v is None or not r['complete'] else (b-v)/b
        # Scene: view-space center/spread. Object: whole reference silhouette, never center priority.
        required=('center_gap_fraction_mean','tile_gap_gt_05_fraction_mean','all_gap_fraction_mean') if scene else ('all_gap_fraction_mean','silhouette_proxy_iou_mean','false_coverage_fraction_mean')
        if not set(planned['modes'])&set(MERGE_MODES) and len(group)==len(planned['modes']) and all(r['complete'] and r['metric_valid_views']==r['views'] and r['background_unverified_views']==0 and r['count_shortfall_views']==0 and (not scene or planned.get('scene_cameras') or r['outside_bounds_views']==0) and all(r[k] is not None for k in required) for r in group):
            keyfn=(lambda r:(r['center_gap_fraction_mean'],r['tile_gap_gt_05_fraction_mean'],r['all_gap_fraction_mean'],r['mode'])) if scene else (lambda r:(r['all_gap_fraction_mean'],-r['silhouette_proxy_iou_mean'],r['false_coverage_fraction_mean'],r['mode']))
            for rank,r in enumerate(sorted(group,key=keyfn),1):r['quality_rank']=rank
    if scene:
        matched=matched_scene(rows,planned) if not set(planned['modes'])&set(MERGE_MODES) else []
        if matched:write_csv(dest/'matched-scene-comparison.csv',matched)
        else:(dest/'matched-scene-comparison.csv').unlink(missing_ok=True)
    if not scene:
        # Compare each complete Object result against the actual 100k SurfaceArea result, not extrapolation.
        cross=[]
        for r in summary:
            b=next((b for b in summary if b['model']==r['model'] and b['radius']==r['radius'] and b['guard']==r['guard'] and b['mode']=='SurfaceArea' and b['budget']==100000),None)
            def valid(x):return x and x['complete'] and x['background_unverified_views']==0 and x['count_shortfall_views']==0 and x['metric_valid_views']==x['views']
            if not valid(r) or not valid(b):continue
            q=dict(model=r['model'],mode=r['mode'],budget=r['budget'],radius=r['radius'],guard=r['guard'],reference_budget=100000)
            for k in ('all_gap_fraction_mean','all_gap_fraction_worst','silhouette_proxy_iou_mean','false_coverage_fraction_mean','psnr_black_db_finite_mean','psnr_white_db_finite_mean','sensitivity_mae_mean'):
                q[k]=r[k];q['delta_vs_surface100k_'+k]=None if r[k] is None or b[k] is None else r[k]-b[k]
            cross.append(q)
        if cross:write_csv(dest/'budget-comparison.csv',cross)
        else:(dest/'budget-comparison.csv').unlink(missing_ok=True)
    write_csv(dest/'summary.csv',summary);write_csv(dest/'comparison.csv',rows)
    dump(dest/'summary.json',dict(expected=expected,completed=len(rows),errors=errors,groups=summary))
    rank_label='central holes, tile spread, total holes' if scene else 'whole-object holes, silhouette IoU, false coverage (center not prioritized)'
    parts=['<!doctype html><meta charset="utf-8"><title>Object quality matrix</title><style>body{font:15px system-ui;margin:24px;color:#222;background:#fafafa}table{border-collapse:collapse}td,th{padding:7px;border:1px solid #ddd;text-align:right}th:first-child,td:first-child{text-align:left}.images{display:grid;grid-template-columns:repeat(auto-fit,minmax(220px,1fr));gap:12px}.images img{width:100%;height:auto;background:#ddd}figure{margin:0}section{border-top:1px solid #ccc;padding:12px 0}small{color:#555}</style><h1>Object quality matrix</h1>',f'<p>Completed {len(rows)}/{expected}; errors {len(errors)}. Rank: {rank_label}; equal-count complete groups only. A missing rank can indicate unverified background signal or insufficient opaque reference. Proxy holes: red missing reference; orange central (Scene only). Static captures, not FPS. False coverage: reference background sensitivity ≥ .90, candidate &lt; .50; monitor over-expansion separately from hole rank.</p>', '<p><a href="comparison.csv">Per-view CSV</a> · <a href="summary.csv">Summary CSV</a> · <a href="manifest.json">Manifest</a> · <a href="summary.json">JSON</a></p>','<table><tr><th>Model</th><th>Mode</th><th>Budget</th><th>Radius</th><th>Guard</th><th>Views</th><th>Rank</th><th>Background unverified</th><th>Count shortfall</th><th>All holes mean</th><th>Center holes mean</th><th>Interior holes mean</th><th>Worst center</th><th>Spread mean</th><th>IoU mean</th><th>False coverage mean</th></tr>']
    for r in summary:
        vals=[esc(r[k]) for k in ('model','mode','budget','radius','guard','views','quality_rank','background_unverified_views','count_shortfall_views')]+[fmt(r[k]) for k in ('all_gap_fraction_mean','center_gap_fraction_mean','interior_gap_fraction_mean','center_gap_fraction_worst','tile_gap_gt_05_fraction_mean','silhouette_proxy_iou_mean','false_coverage_fraction_mean')]
        parts.append('<tr>'+''.join('<td>'+v+'</td>' for v in vals)+'</tr>')
    parts.append('</table>')
    if scene:
        parts[0]=parts[0].replace('Object quality matrix','Scene reference-camera quality matrix' if planned.get('scene_cameras') else 'Scene interior quality matrix')
        if (dest/'matched-scene-comparison.csv').is_file():parts.append('<p><a href="matched-scene-comparison.csv">Matched-view comparison (CSV)</a>: exact budget and equal-count shortfall are separate. Unverified/unequal-count views excluded and counted; partial subsets are not all-view results.</p>')
        parts.append('<p>Scene: static independent per-view selection, no live prediction or FPS claim. '+('Reference cameras use the supplied source coordinate system, including orientation and focal lengths; outside-bounds positions are allowed.' if planned.get('scene_cameras') else 'Source-coordinate camera positions are hypotheses; inspect Full images and adjust if not inside useful space.')+' No background signal may be legitimate in a fully covered scene; such views are flagged, not ranked.</p>')
    elif (dest/'budget-comparison.csv').is_file(): parts.append('<p><a href="budget-comparison.csv">Cross-budget comparison vs SurfaceArea 100k (CSV)</a></p>')
    if errors: parts.append('<h2>Failures</h2><pre>'+esc('\n'.join(errors))+'</pre>')
    for r in rows:
        parts.append('<section><h3>'+esc(f"{r['model']} | {r['mode']} | {r['budget']} | {r['view']} | {r['radius']}σ | {r['guard']}")+'</h3><p>All '+fmt(r['all_gap_fraction'])+' · center '+fmt(r['center_gap_fraction'])+' · spread '+fmt(r['tile_gap_gt_05_fraction'])+' · retained '+esc(r['N'])+'</p><div class="images">')
        for label,k in [('Full reference','ref_png'),('Candidate','candidate_png'),('Missing regions','overlay_png'),('Candidate white background','white_png'),('Tile gaps (green=low, red=high, gray=insufficient reference)','tiles_png')]:
            parts.append(f'<figure><a href="{esc(r[k])}"><img loading="lazy" src="{esc(r[k])}"></a><figcaption>{label}</figcaption></figure>')
        parts.append('</div></section>')
    tmp=dest/'index.tmp';tmp.write_text('\n'.join(parts),encoding='utf-8');tmp.replace(dest/'index.html')


def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('--kind',choices=['object','scene'],default='object');p.add_argument('--scene-size',type=float,default=8,help='normalized maximum extent in world meters');
    p.add_argument('--scene-cameras',type=Path,help='original 3DGS cameras.json in model source coordinates');p.add_argument('--camera-indices',type=int,nargs='+',help='reference camera indices (default all)')
    p.add_argument('models',nargs='+');p.add_argument('--out',type=Path,required=True);p.add_argument('--resume',action='store_true');p.add_argument('--no-build',action='store_true');p.add_argument('--plan',action='store_true')
    p.add_argument('--performance',action='store_true',help='after complete quality matrix, run fixed-mode desktop sweeps');p.add_argument('--profile',choices=['quick','standard','extended'],default='standard');p.add_argument('--views',nargs='+',help='Object: yaw,pitch,distance-factor; Scene: yaw,pitch,source-x,source-y,source-z')
    p.add_argument('--counts',nargs='+',type=int,default=[50000]);p.add_argument('--modes',nargs='+',choices=list(dict.fromkeys(MODES+SCENE_MODES)))
    p.add_argument('--radii',nargs='+',type=float,default=[2.0]);p.add_argument('--guards',nargs='+',choices=['none','reject20'])
    p.add_argument('--width',type=int,default=1280);p.add_argument('--height',type=int,default=800);p.add_argument('--timeout',type=int,default=240)
    a=p.parse_args();a.guards=a.guards or (['reject20'] if a.kind=='scene' else ['none']);a.modes=a.modes or (['Dynamic'] if a.kind=='scene' else BASELINE_MODES);a.counts=list(dict.fromkeys(a.counts));a.radii=list(dict.fromkeys(a.radii));a.guards=list(dict.fromkeys(a.guards));a.modes=list(dict.fromkeys(a.modes))
    if any(not 1<=n<=300000 for n in a.counts) or any(not 1<=r<=3 for r in a.radii) or not 320<=a.width<=3840 or not 240<=a.height<=2160 or a.timeout<1: p.error('Invalid capture settings')
    if a.kind=='scene' and (a.performance or not set(a.modes)<=set(SCENE_MODES+['SurfaceArea']) or not math.isfinite(a.scene_size) or not .1<=a.scene_size<=1000):p.error('Scene requires a Scene mode or SurfaceArea control; no Object sweep; scene-size .1..1000')
    if a.kind=='object' and not set(a.modes)<=set(MODES):p.error('Scene experiment modes are not Object modes')
    if (a.scene_cameras and (a.kind!='scene' or len(a.models)!=1)) or (a.camera_indices is not None and not a.scene_cameras):p.error('Reference cameras require exactly one Scene model; indices require cameras')
    models=[model_meta(p) for p in a.models];views=plan(a)
    settings=dict(kind=a.kind,scene_size=a.scene_size if a.kind=='scene' else None,models=models,views=[list(v) for v in views],counts=a.counts,modes=a.modes,radii=a.radii,guards=a.guards,width=a.width,height=a.height)
    if a.scene_cameras:settings['scene_cameras']=dict(path=str(a.scene_cameras),sha256=sha256(a.scene_cameras),indices=[v[5] for v in views])
    refs=len(models)*len(views)*len(a.radii)*len(a.guards);expected=refs*len(a.counts)*len(a.modes)
    print(f'{refs} full pairs + {expected} candidate pairs = {2*(refs+expected)} capture processes',flush=True)
    if a.plan: print(json.dumps(settings,indent=2));return 0
    dest=a.out.resolve(); manifest=dest/'manifest.json'
    if a.resume and not manifest.is_file(): raise ValueError('--resume requires an existing manifest')
    if not a.resume and dest.exists(): raise ValueError('Output exists; use a new path or --resume')
    if not (os.environ.get('DISPLAY') or os.environ.get('WAYLAND_DISPLAY')): raise ValueError('Linux graphical session required; run on GPU desktop')
    if a.resume:
        old=json.loads(manifest.read_text());
        if old['settings']!=settings: raise ValueError('Resume settings or model hash differ')
    else: dest.mkdir(parents=True)
    if not a.no_build: run_process(['make','build'],dest/'build.log',max(a.timeout,1200))
    binary=ROOT/'samples/StereoKit.Viewer/bin/Release/net10.0'
    files=[binary/'Viewer.dll',binary/'GaussianSplat.Core.dll',binary/'GaussianSplat.StereoKit.dll']+sorted((binary/'Assets').glob('gaussian*.sks'))
    if len(files)<4 or any(not f.is_file() for f in files): raise ValueError('Build output missing; run make build')
    fingerprint={f.name:sha256(f) for f in files}; fingerprint['matrix_script']=sha256(Path(__file__))
    if a.resume and old['fingerprint']!=fingerprint: raise ValueError('Resume build/script fingerprint differs; use new output')
    dump(manifest,dict(settings=settings,fingerprint=fingerprint,expected=expected,created_utc=time.strftime('%Y-%m-%dT%H:%M:%SZ',time.gmtime()),metric='background sensitivity proxy, thresholds .10/.50; 8x8 tiles; central half of each dimension'))
    rows=[];errors=[];report(dest,rows,errors,expected)
    for mi,model in enumerate(models):
        name=f'{mi+1:02d}-{Path(model["path"]).stem}'
        # Numeric directory components avoid model names being interpreted as URL fragments.
        for radius in a.radii:
            for guard in a.guards:
                for vi,view in enumerate(views):
                    base=dest/f'm{mi+1:02d}'/f'r{radius:g}-{guard}'/f'v{vi+1:02d}'
                    ref=base/'Full'; label=f'{name} {radius:g} {guard} view={view}'
                    print('Full:',label,flush=True)
                    try:
                        rbmeta,rwmeta=pair(a,ref,model,'Full',LIMIT,radius,guard,view)
                        rb,rw=image(ref/'black.ppm'),image(ref/'white.ppm')
                        if float(((rw-rb).mean(axis=2)<-.05).mean())>.01: raise ValueError('Black/white reference inconsistent')
                        png(ref/'black.png',rgb8(rb))
                    except (OSError,ValueError,RuntimeError,subprocess.TimeoutExpired) as e:
                        errors.append(f'Full {label}: {e}');report(dest,rows,errors,expected);continue
                    for n in a.counts:
                        for mode in a.modes:
                            d=base/f'{n}-{mode}';print(f'  {n} {mode}',flush=True)
                            try:
                                b,w=pair(a,d,model,mode,n,radius,guard,view)
                                if any(b[k]!=rbmeta[k] for k in ('source','valid','norm_scale')): raise ValueError('Reference/candidate source or normalization differs')
                                cb,cw=image(d/'black.ppm'),image(d/'white.ppm');m,tiles,overlay=metrics(rb,rw,cb,cw)
                                if a.kind=='object':overlay[(overlay==[255,180,0]).all(axis=2)]=[255,45,35]
                                if m['candidate_negative_fraction']>.01: raise ValueError('Black/white candidate inconsistent')
                                for f,data in [('black.png',rgb8(cb)),('white.png',rgb8(cw)),('holes.png',overlay)]:png(d/f,data)
                                dump(d/'tiles.json',tiles)
                                heat=np.full((8,8,3),[128,128,128],dtype=np.uint8)
                                for t in tiles:
                                    if t['ref_pixels']>=16:
                                        f=t['gap_fraction'];heat[t['y'],t['x']]=[round(255*f),round(180*(1-f)),round(180*(1-f))]
                                png(d/'tiles.png',np.repeat(np.repeat(heat,24,axis=0),24,axis=1))
                                row=dict(model=name,mode=mode,budget=n,radius=radius,guard=guard,view=str(view),yaw=view[0],pitch=view[1],distance_factor=view[2],**{k:b[k] for k in ('source','valid','N','eligible','select_ms','model_ms','load_ms','renderer_ms','data_upload_ms','index_upload_ms','sort_ms','managed_bytes','wall_ms','peak_rss_kib')},**m)
                                row.update(ref_png=str((ref/'black.png').relative_to(dest)),candidate_png=str((d/'black.png').relative_to(dest)),white_png=str((d/'white.png').relative_to(dest)),overlay_png=str((d/'holes.png').relative_to(dest)),tiles_png=str((d/'tiles.png').relative_to(dest)))
                                if a.kind=='scene': row.update(selection_sha256=b.get('selection_sha256'),select_ms_white=w['select_ms'],distance_factor=None,**{k:b[k] for k in ('source_x','source_y','source_z','scene_size','near','far','inside_bounds')})
                                if a.kind=='scene':row.update({k:v for k,v in b.items() if k.startswith(('scale_','merge_'))})
                                if a.scene_cameras:row.update(**{k:b[k] for k in ('reference_camera_index','reference_fx','reference_fy')})
                                rows.append(row)
                            except (OSError,ValueError,RuntimeError,subprocess.TimeoutExpired) as e:errors.append(f'{label} {n} {mode}: {e}')
                            report(dest,rows,errors,expected)
    print(f'Completed {len(rows)}/{expected}; errors={len(errors)}; {dest/"index.html"}',flush=True)
    if len(rows)!=expected or errors: return 1
    if a.performance:
        return subprocess.call([sys.executable,str(ROOT/'tools/object-performance-matrix.py'),str(dest)],cwd=ROOT)
    return 0


if __name__=='__main__':
    try: sys.exit(main())
    except (OSError,ValueError,RuntimeError,subprocess.TimeoutExpired) as e:print('ERROR:',e,file=sys.stderr);sys.exit(1)
