#!/usr/bin/env python3
"""Run the independent Object budget and Scene interior baselines in one command."""
import argparse
from pathlib import Path
import subprocess
import sys

ROOT=Path(__file__).resolve().parents[1]
MATRIX=ROOT/'tools/object-quality-matrix.py'


def commands(a):
    common=['--profile',a.profile,'--counts','30000','50000','75000','100000','--radii','2.0','--width',str(a.width),'--height',str(a.height)]
    obj=[sys.executable,str(MATRIX),str(a.object.resolve()),'--kind','object','--out',str(a.out.resolve()/'object'),*common,'--modes','SurfaceArea','LocalCoverageFine','LocalCoverageFineAdaptive','LocalCoverageFineTangential']
    scene=[sys.executable,str(MATRIX),str(a.scene.resolve()),'--kind','scene','--out',str(a.out.resolve()/'scene'),*common,'--modes','Dynamic','--scene-size',str(a.scene_size)]
    if a.scene_views:scene.extend(['--views',*a.scene_views])
    if not a.no_performance:obj.append('--performance')
    for cmd in (obj,scene):
        dest=Path(cmd[cmd.index('--out')+1])
        if a.plan:cmd.append('--plan')
        if a.resume and dest.exists():cmd.append('--resume')
        if a.no_build or a.resume:cmd.append('--no-build')
    # Fresh runs build once in the first phase. Do not run Scene using stale binaries after failed build.
    if '--no-build' not in scene:scene.append('--no-build')
    return obj,scene


def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('--object',type=Path,required=True);p.add_argument('--scene',type=Path,required=True);p.add_argument('--out',type=Path,required=True)
    p.add_argument('--profile',choices=['quick','standard','extended'],default='quick');p.add_argument('--scene-size',type=float,default=8)
    p.add_argument('--scene-views',nargs='+',help='yaw,pitch,source-x,source-y,source-z (decoded coordinates)')
    p.add_argument('--width',type=int,default=1280);p.add_argument('--height',type=int,default=800)
    p.add_argument('--no-performance',action='store_true');p.add_argument('--no-build',action='store_true');p.add_argument('--resume',action='store_true');p.add_argument('--plan',action='store_true')
    a=p.parse_args()
    if a.object.resolve()==a.scene.resolve():p.error('Object and Scene must be distinct inputs')
    if not a.plan and not a.resume and a.out.exists():p.error('Output exists; use --resume or new directory')
    if a.resume and not a.plan and not (a.out/'object'/'manifest.json').is_file():p.error('Resume needs the Object manifest; rebuild in a new output if the initial build failed')
    for name,cmd in zip(('Object','Scene'),commands(a)):
        print(f'=== {name} ===',flush=True)
        rc=subprocess.call(cmd,cwd=ROOT)
        if rc:return rc
    return 0

if __name__=='__main__':sys.exit(main())
