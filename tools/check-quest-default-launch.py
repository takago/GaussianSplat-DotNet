#!/usr/bin/env python3
"""Check command launch contracts with mock adb, not an Android runtime test."""
import os
from pathlib import Path
import shlex
import subprocess
import tempfile

root = Path(__file__).resolve().parents[1]
pkg = 'jp.takago.gaussiansplat.viewer'
with tempfile.TemporaryDirectory() as tmp:
    stub = Path(tmp) / 'adb'
    stub.write_text('#!/bin/sh\nprintf "%s\\n" "$*"\n')
    stub.chmod(0o755)
    env = dict(os.environ, ADB=str(stub))

    def run(*args):
        p = subprocess.run(['bash', str(root/'tools/quest.sh'), *args],
                           env=env, capture_output=True, text=True, timeout=15)
        assert p.returncode == 0, (args, p.stderr)
        stop, start = map(shlex.split, p.stdout.splitlines())
        assert stop == ['shell', 'am', 'force-stop', pkg], stop
        assert start[:6] == ['shell', 'am', 'start', '-W', '-n', pkg+'/.MainActivity'], start
        extras = start[6:]
        assert len(extras) % 3 == 0
        return {extras[i+1]: extras[i+2] for i in range(0, len(extras), 3)}

    assert run('start') == {}
    assert run('legacy-start') == {'legacy_viewer': 'true'}
    assert run('dynamic-start') == {'dynamic_viewer': 'true'}
    assert run('dynamic-start', 'train.splat', '50000', '2', '0.7') == {
        'dynamic_viewer': 'true', 'model': 'train.splat', 'max_gaussians': '50000',
        'preview_radius': '2', 'live_scale': '0.7'}
    assert run('dynamic-start', 'magic-circle.glb')['model'] == 'magic-circle.glb'
    preview = run('preview-start', '50000', '2', 'false')
    assert preview['train_preview'] == 'true' and 'dynamic_viewer' not in preview
    perf = run('perf-start', 'recommended')
    assert perf['live_preview'] == 'true' and 'dynamic_viewer' not in perf
    assert perf['live_scale'] == '0.75' and perf['max_gaussians'] == '50000'
print('PASS: default, legacy, explicit unified, train preview, performance launch (mock adb)')
