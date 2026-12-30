#!/usr/bin/env python3
"""Offline mock test: no real APK, SDK or NuGet packages are needed."""
import hashlib
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import zipfile

root=Path(__file__).resolve().parents[1]
with tempfile.TemporaryDirectory(prefix='apk-notices-test-') as td:
    t=Path(td); apk=t/'mock.apk'; out=t/'notices.zip'; assets=t/'project.assets.json'
    with zipfile.ZipFile(apk,'w') as z: z.writestr('lib/arm64-v8a/libmock.so',b'mock')
    cache=t/'nuget'; libraries={}
    for name,version in [('StereoKit','0.3.11'),('ZstdSharp.Port','0.9.1')]:
        rel=name.lower()+'/'+version; d=cache/rel; d.mkdir(parents=True)
        names=[name.lower()+'.nuspec','LICENSE.txt']
        for f in names: (d/f).write_text('mock '+name+' '+f)
        libraries[name+'/'+version]={'type':'package','path':rel,'files':names}
    lock={'libraries':libraries,'packageFolders':{str(cache):{}}}
    assets.write_text(json.dumps(lock))
    runtime=t/'dotnet/packs/Microsoft.NETCore.App.Runtime.Mono.android-arm64/10.0.0'; runtime.mkdir(parents=True)
    (runtime/'LICENSE.TXT').write_text('mock runtime license')
    (runtime/'THIRD-PARTY-NOTICES.TXT').write_text('mock runtime notices')
    def run(ok=True):
        r=subprocess.run([sys.executable,str(root/'tools/apk-notices.py'),'--apk',str(apk),'--assets',str(assets),'--output',str(out),'--dotnet-root',str(t/'dotnet')],capture_output=True,text=True)
        assert (r.returncode==0)==ok,r.stdout+r.stderr
        return r
    run(); original=out.read_bytes()
    with zipfile.ZipFile(out) as z:
        names=set(z.namelist()); report=z.read('REVIEW.txt').decode()
        assert 'Native/StereoKit-0.3.11-MIT.txt' in names
        assert 'Shared/Zstandard-1.6.0-LICENSE.txt' in names
        assert 'NuGet/StereoKit/0.3.11/LICENSE.txt' in names
        assert 'Runtime-candidates/microsoft.netcore.app.runtime.mono.android-arm64/10.0.0/THIRD-PARTY-NOTICES.TXT' in names
        assert 'lib/arm64-v8a/libmock.so' in report and hashlib.sha256(apk.read_bytes()).hexdigest() in report
        assert 'not a complete SBOM' in report
    run(); assert original==out.read_bytes()
    assets.write_text(json.dumps(lock).replace('StereoKit/0.3.11','StereoKit/0.3.12'))
    run(ok=False); assert original==out.read_bytes()
    assets.write_text(json.dumps(lock)); (runtime/'LICENSE.TXT').unlink(); (runtime/'THIRD-PARTY-NOTICES.TXT').unlink()
    assert 'WARNING:' in run().stdout
    with zipfile.ZipFile(out) as z: assert b'WARNING: Runtime-pack' in z.read('REVIEW.txt')
print('PASS: mock APK notices, package pins, runtime candidates, APK hash/inventory, missing-runtime warning, atomic archive')
