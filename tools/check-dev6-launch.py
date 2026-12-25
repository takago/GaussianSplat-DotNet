#!/usr/bin/env python3
"""Check launch profiles/validation without a headset or adb side effects."""
import shlex
import os
from pathlib import Path
import subprocess
import tempfile

root = Path(__file__).resolve().parents[1]
with tempfile.TemporaryDirectory() as tmp:
    stub = Path(tmp) / 'adb'
    stub.write_text('#!/bin/sh\nprintf "%s\\n" "$*"\n')
    stub.chmod(0o755)
    env = dict(os.environ, ADB=str(stub))
    defaults = dict(max_gaussians='50000', preview_radius='2', preview_panel='false',
                    live_grid='false', live_stable='true', live_update='false',
                    live_scale='1', live_draw='true', live_freeze_sort='false',
                    live_tight='false', live_fast='false', live_period='0.2', live_cost='0', live_project_fast='false')
    profiles = {
        'baseline': {}, 'empty': {'live_draw':'false'}, 'frozen': {'live_freeze_sort':'true'},
        'scale75': {'live_scale':'0.75'}, 'scale60': {'live_scale':'0.60'},
        'radius175': {'preview_radius':'1.75'}, 'static': {'live_fast':'true'},
        'tight': {'live_tight':'true'}, 'combined': {'live_scale':'0.75','live_tight':'true','live_fast':'true'},
        'combined60': {'live_scale':'0.60','live_tight':'true','live_fast':'true'},
        'project75': {'live_scale':'0.75','live_tight':'true','live_fast':'true','live_project_fast':'true'},
        'cost75': {'live_scale':'0.75','live_tight':'true','live_fast':'true','live_cost':'1'},
        'cost75strong': {'live_scale':'0.75','live_tight':'true','live_fast':'true','live_cost':'4'},
        'live75': {'live_update':'true','live_scale':'0.75','live_tight':'true','live_fast':'true','live_period':'0.5'},
        'recommended': {'live_update':'true','live_scale':'0.75','live_tight':'true','live_fast':'true','live_period':'0.5','live_cost':'1'},
        'live75cost': {'live_update':'true','live_scale':'0.75','live_tight':'true','live_fast':'true','live_period':'0.5','live_cost':'1'},
        'live': {'live_update':'true','live_scale':'0.75','live_tight':'true','live_fast':'true','live_period':'0.5'},
    }
    def run(*args, ok=True):
        p = subprocess.run(['bash', str(root/'tools/quest.sh'), *args], env=env, capture_output=True, text=True, timeout=15)
        if not ok:
            assert p.returncode != 0 and not p.stdout, p.stdout
            return
        assert p.returncode == 0, p.stderr
        stop, start = map(shlex.split,p.stdout.splitlines())
        assert stop[:3] == ['shell','am','force-stop'] and start[:4] == ['shell','am','start','-W']
        values = {start[i+1]: start[i+2] for i in range(len(start)-2) if start[i] in ('--es','--ei','--ez','--ef')}
        assert values['live_preview']=='true' and values['model']=='train.splat'
        return values
    for name, overrides in profiles.items():
        actual=run('perf-start',name)
        for k,v in (defaults|overrides).items(): assert actual[k]==v,(name,k,actual[k],v)
    assert run('perf-start','baseline','true')['preview_panel']=='true'
    old=run('live-start','50000','2','false','false','true','true')
    for k,v in (defaults|{'live_update':'true'}).items(): assert old[k]==v,(k,old[k],v)
    run('perf-start','invalid',ok=False)
    run('live-start','50000','2','false','false','true','false','0.1',ok=False)
    run('live-start','50000','2','false','false','true','false','1','wrong',ok=False)
print('PASS: 17 launch profiles, panel, legacy flags and invalid settings (mock adb only)')
