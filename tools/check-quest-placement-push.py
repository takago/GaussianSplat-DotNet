#!/usr/bin/env python3
"""Check categorized uploads without touching a real device."""
import os
from pathlib import Path
import subprocess
import tempfile

root = Path(__file__).resolve().parents[1]
remote = '/sdcard/Android/data/jp.takago.gaussiansplat.viewer/files/models'
with tempfile.TemporaryDirectory() as tmp:
    folder = Path(tmp)
    adb = folder / 'adb'
    adb.write_text('#!/bin/sh\nprintf "%s\\n" "$*"\n')
    adb.chmod(0o755)
    env = dict(os.environ, ADB=str(adb))
    for command, category, name in [('push', '', 'train.splat'), ('push-scene', '/scenes', 'train.splat'), ('push-scene', '/scenes', 'train.cameras.json'), ('push-object', '/objects', 'magic.glb'), ('push-object', '/objects', 'statue.ply'), ('push-scene', '/scenes', 'room.spz'), ('push-object', '/objects', 'statue.SPZ')]:
        path = folder / name
        path.touch()
        p = subprocess.run(['bash', str(root/'tools/quest.sh'), command, str(path)], env=env, capture_output=True, text=True, timeout=5)
        assert p.returncode == 0, p.stderr
        assert p.stdout.splitlines()[:2] == [f'shell mkdir -p {remote}{category}', f'push {path} {remote}{category}/'], p.stdout
    path = folder / 'invalid.txt'
    path.touch()
    p = subprocess.run(['bash', str(root/'tools/quest.sh'), 'push-scene', str(path)], env=env, capture_output=True, text=True, timeout=5)
    assert p.returncode != 0 and not p.stdout
print('PASS: categorized model and sidecar upload, legacy upload, invalid extension (mock adb)')
