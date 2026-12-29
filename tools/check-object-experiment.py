#!/usr/bin/env python3
"""Exercise developer settings upload/clear with mock adb only."""
import json
import os
from pathlib import Path
import subprocess
import tempfile

root=Path(__file__).resolve().parents[1]
remote='/sdcard/Android/data/jp.takago.gaussiansplat.viewer/files/models'
with tempfile.TemporaryDirectory() as tmp:
    stub=Path(tmp)/'adb'
    stub.write_text('#!/bin/sh\nprintf "%s\\n" "$*"\nif [ "$1" = push ]; then cat "$2"; fi\n')
    stub.chmod(0o755)
    env=dict(os.environ, ADB=str(stub))
    def run(*args):
        return subprocess.run(['bash',str(root/'tools/quest.sh'),*args],env=env,capture_output=True,text=True,timeout=5)
    for mode in ('Uniform','Importance','ImportanceArea','SurfaceArea','FixedScreenArea','Dynamic','Full','SpatialSurfaceArea','LocalCoverage','LocalCoverageFine','LocalCoverageUltraFine','LocalCoverageFineScale125','LocalCoverageFineScale150','LocalCoverageFineScale200','LocalCoverageFineAdaptive','LocalCoverageFineTangential'):
        for guard in ('true','false'):
            p=run('object-experiment',mode,guard)
            assert p.returncode==0,p.stderr
            lines=p.stdout.splitlines()
            assert lines[0]==f'shell mkdir -p {remote}' and lines[1].endswith(f' {remote}/object-experiment.json'),lines
            assert json.loads(lines[2])==dict(Mode=mode,MatchDynamicGuard=guard=='true'),lines
    for args in [('bogus',),('Uniform','bogus'),('Uniform','false','extra')]:
        p=run('object-experiment',*args);assert p.returncode!=0 and not p.stdout
    p=run('object-experiment-clear');assert p.returncode==0 and p.stdout.splitlines()[0]==f'shell rm -f {remote}/object-experiment.json'
print('PASS: 32 object experiment settings, invalid arguments, clear (mock adb only)')
