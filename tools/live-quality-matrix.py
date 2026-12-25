#!/usr/bin/env python3
"""Multi-view C# selection quality; compare full, importance, same-view and previous-view subsets."""
import argparse,csv,math,importlib.util,json,os,pathlib,shutil,subprocess,tempfile
ROOT=pathlib.Path(__file__).resolve().parents[1]
spec=importlib.util.spec_from_file_location('view_selection',ROOT/'tools/view-selection.py'); v=importlib.util.module_from_spec(spec);spec.loader.exec_module(v)
def main():
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('model',type=pathlib.Path);p.add_argument('--cameras',type=pathlib.Path,required=True);p.add_argument('--camera-indices',type=int,nargs='+',default=[0,2,5,9]);p.add_argument('--counts',type=int,nargs='+',default=[50000]);p.add_argument('--radii',type=float,nargs='+',default=[2]);p.add_argument('--cost-penalties',type=float,nargs='+',default=[0],help='Experimental cost penalties; zero is the baseline');p.add_argument('--allow-post-capture-segv',action='store_true');a=p.parse_args()
    model=a.model.resolve(strict=True); cams=a.cameras.resolve(strict=True); cameras=json.loads(cams.read_text());n=model.stat().st_size//32
    if model.stat().st_size%32 or not 0<n<=v.LIMIT or not all(0<=i<len(cameras) for i in a.camera_indices) or not all(1<=c<=n for c in a.counts) or not all(1<=r<=3 for r in a.radii):p.error('Invalid model/count/camera/radius')
    if not all(math.isfinite(c) and 0<=c<=4 for c in a.cost_penalties):p.error('Cost penalties must be 0..4')
    penalties=list(dict.fromkeys([0.,*a.cost_penalties]))
    dotnet=os.environ.get('DOTNET','dotnet');dotnet=dotnet if shutil.which(dotnet) else str(pathlib.Path.home()/'.dotnet/dotnet')
    project=ROOT/'tools/ViewSelect/ViewSelect.csproj';subprocess.run([dotnet,'build','-c','Release',str(project)],check=True)
    cli=[dotnet,str(project.parent/'bin/Release/net10.0/ViewSelect.dll')]
    logs=ROOT/'test-logs';logs.mkdir(exist_ok=True);dest=pathlib.Path(tempfile.mkdtemp(prefix='live-quality-',dir=logs));print('Output:',dest,flush=True)
    rows=[]
    for radius in dict.fromkeys(a.radii):
        subsets={}
        for i in dict.fromkeys(a.camera_indices):
            for count in dict.fromkeys(a.counts):
                for penalty in penalties:
                    out=dest/f'cam{i}-n{count}-r{radius}-cost{penalty:g}.splat'
                    proc=subprocess.run([*cli,str(model),'--cameras',str(cams),'--camera-index',str(i),'--count',str(count),'--radius',str(radius),'--cost-penalty',str(penalty),'--output',str(out)],capture_output=True,text=True,check=True)
                    report=json.loads(proc.stdout);subsets[i,count,penalty]=(out,report['selected_count'],report['estimated_quad_pixels'],report['select_ms'])
        for j,i in enumerate(dict.fromkeys(a.camera_indices)):
            camera=cameras[i]; d=dest/f'cam{i}-r{radius}';d.mkdir();plan=dict(cameras=str(cams),camera_index=i,width=camera['width'],height=camera['height'],radius=radius,fraction=.2)
            def capture(name,path,cap,mode): return v.capture(d,name,path,cap,mode,plan,a.allow_post_capture_segv)
            capture('full',model,n,'uniform');ref=d/'full.ppm'
            for count in dict.fromkeys(a.counts):
                cases=[('importance',model,count,'importance',None,None,None,None)]
                for penalty in penalties:
                    path,actual,area,ms=subsets[i,count,penalty]
                    label='same' if penalty==0 else f'cost{penalty:g}'
                    cases.append((label,path,actual,'uniform',i,penalty,area,ms))
                if j:
                    prev=list(dict.fromkeys(a.camera_indices))[j-1];path,actual,area,ms=subsets[prev,count,0.]
                    cases.append(('previous',path,actual,'uniform',prev,0.,area,ms))
                for label,path,cap,mode,source,penalty,area,ms in cases:
                    name=f'{label}-{count}';meta=capture(name,path,cap,mode);rows.append(dict(camera=i,source_camera=source,radius=radius,budget=count,mode=label,cost_penalty=penalty,estimated_quad_pixels=area,select_ms=ms,**meta,**v._ref.compare(ref,d/(name+'.ppm'))))
                    with (dest/'comparison.csv').open('w',newline='') as f:
                        w=csv.DictWriter(f,fieldnames=list(rows[0]));w.writeheader();w.writerows(rows)
    print('Completed:',dest,flush=True)
if __name__=='__main__':main()
