#!/usr/bin/env python3
"""Launch contract regression (mock ADB, no XR runtime)."""
import os
from pathlib import Path
import shlex
import subprocess
import tempfile
import xml.etree.ElementTree as ET

root=Path(__file__).resolve().parents[1]
assert ET.parse(root/'Directory.Build.props').findtext('.//Version')=='0.3.0-preview1'
project=ET.parse(root/'samples/StereoKit.Viewer.Android/StereoKit.Viewer.Android.csproj')
assert project.findtext('.//ApplicationVersion')=='40'
assert project.findtext('.//ApplicationDisplayVersion')=='0.3.0-preview1'
with tempfile.TemporaryDirectory() as td:
    adb=Path(td)/'adb';adb.write_text('#!/bin/sh\nprintf "%s\\n" "$*"\n');adb.chmod(0o755)
    env=dict(os.environ,ADB=str(adb))
    def launch(*args):
        result=subprocess.run(['bash',str(root/'tools/quest.sh'),*args],env=env,text=True,capture_output=True,check=True,timeout=10)
        stop,start=map(shlex.split,result.stdout.splitlines())
        assert stop[:3]==['shell','am','force-stop']
        assert start[:5]==['shell','am','start','-W','-n']
        extras=start[6:];assert len(extras)%3==0
        return dict((extras[i+1],extras[i+2]) for i in range(0,len(extras),3))
    assert launch('start')=={}
    assert launch('baseline-start')['selection_candidate']=='false'
    assert launch('candidate-start')['selection_candidate']=='true'
    for mode in ('Weight2','ScreenArea','CenterFirst90','RoundedRect','AdaptiveRoundedRect'):
        q=launch('scene-start',mode,'100000','2','0.75')
        assert q['scene_selection']==mode and q['max_gaussians']=='100000' and q['live_scale']=='0.75'
print('PASS: v0.3.0-preview1 version and default/legacy/explicit launch contracts (mock ADB)')
