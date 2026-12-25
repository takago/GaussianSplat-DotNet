#!/usr/bin/env python3
"""Validate new launch path with mock adb; no device interactions."""
import os, subprocess, tempfile, pathlib, shlex
root=pathlib.Path(__file__).resolve().parents[1]
with tempfile.TemporaryDirectory() as d:
    stub=pathlib.Path(d)/'adb';stub.write_text('#!/bin/sh\nprintf "%s\\n" "$*"\n');stub.chmod(0o755)
    env=dict(os.environ,ADB=str(stub))
    def run(*args,ok=True):
        p=subprocess.run(['bash',str(root/'tools/quest.sh'),'dynamic-start',*args],env=env,text=True,capture_output=True,timeout=5)
        if not ok:
            assert p.returncode and not p.stdout,(args,p.stdout,p.stderr);return
        assert p.returncode==0,(args,p.stderr)
        stop,start=map(shlex.split,p.stdout.splitlines())
        assert stop[:3]==['shell','am','force-stop'] and start[:4]==['shell','am','start','-W']
        return {start[i+1]:start[i+2] for i in range(len(start)-2) if start[i] in ('--es','--ei','--ef','--ez')}
    assert run()=={'dynamic_viewer':'true','dynamic_stereo':'false','dynamic_reference':'true'}
    assert run('train.splat','','','','stereo')['dynamic_stereo']=='true'
    assert run('train.splat','','','','reference')['dynamic_reference']=='true'
    assert run('room.ply','50000','2','0.75','head')=={'dynamic_viewer':'true','dynamic_stereo':'false','model':'room.ply','max_gaussians':'50000','preview_radius':'2','live_scale':'0.75'}
    assert run('train.splat')['model']=='train.splat'
    for args in [('a;echo.splat',),('../model.splat',),('a.glb',),('x.ply','0'),('x.ply','300001'),('x.ply','abc'),('x.ply','','4'),('x.ply','','','0.1'),('x.ply','','','','bad')]:run(*args,ok=False)
print('PASS: dynamic launch defaults, explicit overrides, invalid args, mock adb')
