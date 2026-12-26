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
    assert run()=={'dynamic_viewer':'true'}
    assert run('room.ply','50000','2','0.75')=={'dynamic_viewer':'true','model':'room.ply','max_gaussians':'50000','preview_radius':'2','live_scale':'0.75'}
    for mode in ('reference','head','stereo'):run('train.splat','','','',mode,ok=False)
    assert run('train.splat')['model']=='train.splat'
    assert run('magic-circle.glb')['model']=='magic-circle.glb'
    assert run('ROBOT.GLB')['model']=='ROBOT.GLB'
    assert run('room.spz')['model']=='room.spz'
    assert run('OBJECT.SPZ')['model']=='OBJECT.SPZ'
    for args in [('a;echo.splat',),('../model.splat',),('../a.glb',),('a.gltf',),('x.ply','0'),('x.ply','300001'),('x.ply','abc'),('x.ply','','4'),('x.ply','','','0.1'),('x.ply','','','','bad')]:run(*args,ok=False)
    # Sidecars and models are pushed to the same flat model directory; no device I/O.
    for name in ('room.ply','room.spz','OBJECT.SPZ','magic-circle.glb','train.cameras.json','room.transforms.json','room.transforms_train.json','cameras.json','transforms.json','transforms_train.json','cameras.txt','images.txt'):
        f=pathlib.Path(d)/name;f.write_text('fixture')
        p=subprocess.run(['bash',str(root/'tools/quest.sh'),'push',str(f)],env=env,text=True,capture_output=True,timeout=5)
        assert p.returncode==0,(name,p.stderr)
        assert f'push {f} /sdcard/Android/data/jp.takago.gaussiansplat.viewer/files/models/' in p.stdout,p.stdout
    invalid=pathlib.Path(d)/'unrelated.json';invalid.write_text('{}')
    p=subprocess.run(['bash',str(root/'tools/quest.sh'),'push',str(invalid)],env=env,text=True,capture_output=True,timeout=5)
    assert p.returncode!=0 and not p.stdout
print('PASS: dynamic launch defaults, explicit overrides, invalid args, supported camera-sidecar push, mock adb')
