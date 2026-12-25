#!/usr/bin/env python3
"""Sequential desktop sweeps; keep window focused. No native StereoKit modifications."""
import argparse, csv, datetime, math, pathlib, re, subprocess, sys, tempfile

ROOT=pathlib.Path(__file__).resolve().parent.parent
VIEWS=['side','oblique','face','side_yaw90','near_side','near_oblique','near_face','far_face','orbit','near_orbit','side_repeat']

def cases(full=False):
    # name, count, width, height, radius, alpha denominator, tight bounds, no draw
    result=[('baseline',50000,1280,800,3,255,False,False),
            ('empty',50000,1280,800,3,255,False,True),
            ('radius25',50000,1280,800,2.5,255,False,False),
            ('radius20',50000,1280,800,2,255,False,False),
            ('alpha128',50000,1280,800,3,128,False,False),
            ('alpha64',50000,1280,800,3,64,False,False),
            ('tight64',50000,1280,800,3,64,True,False),
            ('lowres',50000,640,400,3,255,False,False),
            ('baseline_repeat',50000,1280,800,3,255,False,False)]
    if full:
        for n in (100000,300000,1000000):
            result.extend([(f'n{n}',n,1280,800,3,255,False,False),(f'n{n}_radius25',n,1280,800,2.5,255,False,False)])
        result.extend([('1080p',50000,1920,1080,3,255,False,False),('1080p_radius25',50000,1920,1080,2.5,255,False,False)])
    return result

def clean_log(log):
    # StereoKit can decorate the numeric fields with terminal color sequences.
    log=re.sub(r"\x1b\[[0-?]*[ -/]*[@-~]", "", log)
    return re.sub(r"<~[^>]*>", "", log)

def surface_info(log, name, w, h):
    log=clean_log(log)
    surfaces=re.findall(r'(?:Creating|Resizing) target surface:\s*(\d+)\s*x\s*(\d+)\s*x\s*\d+\s*@\s*(\d+)\s*msaa',log,re.I)
    if surfaces:
        if any(tuple(map(int,s))!=(w,h,8) for s in surfaces):
            raise ValueError(f'{name}: unexpected actual target surface {surfaces}; do not resize during measurement')
        return w,h,8,'target_verified'
    swapchains=re.findall(r'(?:Created|Resized|Resizing) swapchain:\s*(\d+)\s*x\s*(\d+)',log,re.I)
    if any(tuple(map(int,s))!=(w,h) for s in swapchains):
        raise ValueError(f'{name}: unexpected swapchain size {swapchains}')
    if swapchains:
        print(f'WARNING: {name}: swapchain size verified, actual target and MSAA not verified; continuing',flush=True)
        return '','','','swapchain_only'
    print(f'WARNING: {name}: actual surface missing in log; requested settings only; continuing',flush=True)
    return '','','','unverified'

def read_case(path, log, expected, measure=None):
    name,n,w,h,r,den,tight,empty=expected
    rows=list(csv.DictReader(path.open(newline='')))
    if [x['view'] for x in rows]!=VIEWS: raise ValueError(f'{name}: incomplete or unexpected views')
    aw,ah,amsaa,status=surface_info(log,name,w,h)
    for x in rows:
        if (int(x['n']),int(x['requested_width']),int(x['requested_height']),int(x['tight_bounds']),int(x['no_draw']))!=(n,w,h,int(tight),int(empty)) or not math.isclose(float(x['radius_sigma']),r,abs_tol=1e-5) or not math.isclose(float(x['alpha_cutoff']),1/den,rel_tol=1e-5):
            raise ValueError(f'{name}: CSV settings do not match request')
        if int(x['frames'])<=0 or not math.isfinite(float(x['fps'])) or float(x['fps'])<=0: raise ValueError(f'{name}: invalid FPS')
        if measure is not None and abs(float(x['seconds'])-measure)>max(.3,2*float(x['frame_max_ms'])/1000): raise ValueError(f'{name}: measurement duration differs; rerun in a new matrix')
    return [{'case':name,'actual_width':aw,'actual_height':ah,'actual_msaa':amsaa,'surface_status':status,**x} for x in rows]

def main():
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('--full',action='store_true');p.add_argument('--warmup',type=float,default=2);p.add_argument('--measure',type=float,default=4);p.add_argument('--list',action='store_true');p.add_argument('--resume',type=pathlib.Path,help='resume an existing matrix directory with identical settings');p.add_argument('--include-empty',action='store_true',help='explicitly retry the optional no-draw case (native crash observed on Intel/Mesa)');a=p.parse_args()
    if not (1<=a.warmup<=60 and 1<=a.measure<=120): p.error('warmup 1..60; measure 1..120')
    plan=[c for c in cases(a.full) if a.include_empty or not c[-1]]
    if a.list:
        for c in plan: print(c)
        return 0
    logs=ROOT/'test-logs';logs.mkdir(exist_ok=True)
    if a.resume:
        dest=a.resume.resolve()
        if not dest.is_dir() or dest.parent!=logs.resolve() or '-matrix-' not in dest.name: p.error('--resume must be an existing matrix directory under test-logs')
    else:
        dest=pathlib.Path(tempfile.mkdtemp(prefix=datetime.datetime.now().strftime('%Y%m%d-%H%M%S')+'-matrix-',dir=logs))
    print(f'Matrix: {len(plan)} sweeps; output: {dest}',flush=True)
    print('Keep viewer focused; do not resize or move camera. Each case starts a new process.',flush=True)
    if not a.include_empty:
        print('SKIP: empty (optional no-draw test; prior native crash). Existing empty logs are retained.',flush=True)
        (dest/'empty-skipped.txt').write_text('empty excluded from this matrix; prior native crash (-11) reported. Existing partial results are not used.\n')
    else:
        (dest/'empty-skipped.txt').unlink(missing_ok=True)
    generated={};combined=[]
    for i,c in enumerate(plan,1):
        name,n,w,h,r,den,tight,empty=c
        if n not in generated:
            model=dest/f'torus-{n}.splat'
            if not (a.resume and model.is_file() and model.stat().st_size==n*32):
                subprocess.run([sys.executable,str(ROOT/'tools/make-stress.py'),str(n),str(model)],check=True,cwd=ROOT)
            generated[n]=model
        csvpath=dest/f'{name}.csv';logpath=dest/f'{name}.log'
        cmd=[str(ROOT/'run.sh'),str(generated[n]),'--max',str(n),'--sweep',str(csvpath),'--width',str(w),'--height',str(h),'--radius',str(r),'--alpha-cutoff',str(1/den),'--warmup',str(a.warmup),'--measure',str(a.measure)]
        if tight:cmd.append('--tight-bounds')
        if empty:cmd.append('--no-draw')
        print(f'\n[{i}/{len(plan)}] {name}: N={n:,}, {w}x{h}, radius={r}, cutoff=1/{den}, tight={tight}, no_draw={empty}',flush=True)
        if a.resume and csvpath.is_file() and logpath.is_file() and 'PASS: sweep completed:' in clean_log(logpath.read_text(errors='replace')):
            print(f'Reusing completed {name} (same measurement settings required)',flush=True)
            combined.extend(read_case(csvpath,logpath.read_text(errors='replace'),c,a.measure))
        else:
            # Preserve partial output from an interrupted run, rather than overwrite it.
            for previous in (csvpath,logpath,pathlib.Path(str(csvpath)+'.frames.csv')):
                if previous.exists():
                    backup=previous.with_name(previous.name+'.previous')
                    i_backup=1
                    while backup.exists():
                        backup=previous.with_name(previous.name+f'.previous{i_backup}');i_backup+=1
                    previous.rename(backup)
            with logpath.open('w') as f:
                proc=subprocess.Popen(cmd,cwd=ROOT,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,text=True,bufsize=1)
                try:
                    for line in proc.stdout:
                        f.write(line);f.flush()
                        if line.startswith(('RESULT','PASS','Quality:','Sweep:','[SK diagnostic] Creating target','[SK diagnostic] Resizing target')): print(line.rstrip(),flush=True)
                    rc=proc.wait()
                except BaseException:
                    proc.terminate();proc.wait();raise
            if rc: raise RuntimeError(f'{name}: viewer failed with {rc}; see {logpath}; earlier results retained')
            combined.extend(read_case(csvpath,logpath.read_text(errors='replace'),c,a.measure))
        with (dest/'combined.csv').open('w',newline='') as f:
            writer=csv.DictWriter(f,fieldnames=list(combined[0]));writer.writeheader();writer.writerows(combined)
        # Save incremental compact comparison (only fully completed cases).
        base={x['view']:float(x['fps']) for x in combined if x['case']=='baseline'}
        summaries=[]
        for completed in dict.fromkeys(x['case'] for x in combined):
            rr=[x for x in combined if x['case']==completed];near=[x for x in rr if x['view'].startswith('near_')]
            worst=min(near,key=lambda x:float(x['fps']));ref=base[worst['view']]
            summaries.append(dict(case=completed,n=rr[0]['n'],resolution=f"{rr[0]['requested_width']}x{rr[0]['requested_height']}",actual_resolution=(f"{rr[0]['actual_width']}x{rr[0]['actual_height']}" if rr[0]['actual_width'] else ""),msaa=rr[0]['actual_msaa'],surface_status=rr[0]['surface_status'],radius=rr[0]['radius_sigma'],alpha_cutoff=rr[0]['alpha_cutoff'],tight_bounds=rr[0]['tight_bounds'],no_draw=rr[0]['no_draw'],near_min_fps=f"{float(worst['fps']):.2f}",near_worst_view=worst['view'],near_orbit_fps=next(x['fps'] for x in near if x['view']=='near_orbit'),near_max_p99_ms=f"{max(float(x['frame_p99_ms']) for x in near):.2f}",matched_baseline_ratio=f"{float(worst['fps'])/ref:.3f}"))
        with (dest/'comparison.csv').open('w',newline='') as f:
            writer=csv.DictWriter(f,fieldnames=list(summaries[0]));writer.writeheader();writer.writerows(summaries)
    print('\nCase                     Near min FPS   Near orbit FPS  Near max P99 ms')
    for x in summaries: print(f"{x['case']:25s}{float(x['near_min_fps']):12.2f}{float(x['near_orbit_fps']):17.2f}{float(x['near_max_p99_ms']):17.2f}")
    if any(x['surface_status']!='target_verified' for x in summaries): print('WARNING: some actual targets were not verified; see surface_status in comparison.csv. FPS is measured, but resolution/MSAA comparisons are provisional.')
    print(f'PASS: comparison: {dest / "comparison.csv"}')
    return 0

if __name__=='__main__':
    try: sys.exit(main())
    except (OSError,ValueError,RuntimeError,subprocess.CalledProcessError) as e: print(f'ERROR: {e}',file=sys.stderr);sys.exit(1)
