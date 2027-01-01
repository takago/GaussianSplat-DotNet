#!/usr/bin/env python3
"""AI World installer integration tests with a fake SDK; not a Unity/C# build."""
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile

root = Path(__file__).resolve().parents[1]
with tempfile.TemporaryDirectory(prefix='aiworld-install-test-') as tmp:
    t = Path(tmp)
    repo = t/'repo'; repo.mkdir()
    shutil.copytree(root/'samples/Unity.AIWorld', repo/'samples/Unity.AIWorld')
    (repo/'samples/GLB').mkdir()
    shutil.copy2(root/'samples/GLB/summoning-circle-flat.glb', repo/'samples/GLB')
    sdk = t/'fake-dotnet'
    sdk.write_text('''#!/bin/sh
set -eu
for name in GaussianAIWorld.Shared GaussianAIWorld.Hub.Unity; do
    out=samples/$name/bin/Release/netstandard2.1
    mkdir -p "$out"
    printf 'mock %s' "$name" > "$out/$name.dll"
done
''')
    sdk.chmod(0o755)
    def project(name, upm):
        p = t/name
        models = p/'Assets/StreamingAssets/GaussianSplatDotNet'; models.mkdir(parents=True)
        (models/'robot-animated.glb').write_bytes(b'robot')
        (models/'magic-circle.glb').write_bytes(b'old circle')
        (p/'Packages').mkdir(); (p/'ProjectSettings').mkdir()
        (p/'ProjectSettings/ProjectVersion.txt').write_text('m_EditorVersion: 6000.7.1f1\n')
        deps = {'com.unity.render-pipelines.universal':'test'}
        if upm:
            deps['jp.takago.gaussiansplat'] = 'file:test.tgz'
        else:
            player = p/'Assets/GaussianSplatDotNet/Runtime/GaussianSplatPlayer.cs'
            player.parent.mkdir(parents=True); player.write_text('// source renderer')
        (p/'Packages/manifest.json').write_text(json.dumps({'dependencies':deps}))
        return p, models
    installer = repo/'samples/Unity.AIWorld/install.sh'
    def run(p, *args, ok=True):
        proc = subprocess.run(['bash', str(installer), *args, str(p)],
                              env=dict(os.environ, DOTNET=str(sdk)), capture_output=True, text=True)
        assert (proc.returncode == 0) == ok, proc.stdout+proc.stderr
        return proc.stdout+proc.stderr
    for upm in (True, False):
        p, models = project('UPM project' if upm else 'source project', upm)
        manifest = (p/'Packages/manifest.json').read_bytes()
        code = p/'Assets/GaussianAIWorldDev2'
        flat = models/'summoning-circle-flat.glb'
        run(p, '--update', ok=False)
        run(p)
        assert flat.read_bytes() == (root/'samples/GLB/summoning-circle-flat.glb').read_bytes()
        assert (models/'magic-circle.glb').read_bytes() == b'old circle'
        script = code/'GaussianAIWorldExample.cs'; meta = Path(str(script)+'.meta')
        meta.write_text('guid: keep-script-guid\n'); script.write_text('// original local code')
        folder_meta = Path(str(code)+'.meta'); folder_meta.write_text('guid: folder\n')
        dll = code/'Plugins/GaussianAIWorld.Shared.dll'; dll_meta = Path(str(dll)+'.meta')
        dll_meta.write_text('guid: keep-dll-guid\n')
        extra = code/'Custom.cs'; extra.write_text('// unrelated')
        flat.write_bytes(b'custom circle'); flat_meta = Path(str(flat)+'.meta'); flat_meta.write_text('guid: circle\n')
        run(p, ok=False)
        run(p, '--update')
        assert script.read_bytes() == (root/'samples/Unity.AIWorld/Runtime/GaussianAIWorldExample.cs').read_bytes()
        for name in ('GaussianWorldController.cs','GaussianWorldPanel.cs','GaussianWorldApiSmoke.cs'):
            assert (code/name).read_bytes() == (root/'samples/Unity.AIWorld/Runtime'/name).read_bytes()
        assert meta.read_text() == 'guid: keep-script-guid\n'
        assert folder_meta.read_text() == 'guid: folder\n'
        assert dll_meta.read_text() == 'guid: keep-dll-guid\n'
        assert extra.read_text() == '// unrelated'
        assert flat.read_bytes() == b'custom circle' and flat_meta.read_text() == 'guid: circle\n'
        backups = list(p.glob('.aiworld-backup.*')); assert len(backups) == 1
        assert (backups[0]/'code/GaussianAIWorldExample.cs').read_text() == '// original local code'
        assert (backups[0]/'code.meta').read_text() == 'guid: folder\n'
        assert (p/'Packages/manifest.json').read_bytes() == manifest
        duplicate = p/'Assets/GaussianAIWorld.Shared.dll'; duplicate.write_bytes(b'duplicate')
        run(p, '--update', ok=False); duplicate.unlink()
        sentinel = t/'sentinel'; sentinel.write_bytes(b'outside'); script.unlink(); script.symlink_to(sentinel)
        run(p, '--update', ok=False); assert sentinel.read_bytes() == b'outside'; script.unlink()
        # Missing flat asset should not require the legacy magic circle at all.
    p, models = project('full preview UPM', True)
    manifest=p/'Packages/manifest.json'; deps=json.loads(manifest.read_text());deps['dependencies']['jp.takago.gaussiansplat']='https://github.com/takago/GaussianSplat-DotNet.git#upm-v0.3.0-preview1';manifest.write_text(json.dumps(deps))
    assert 'Full preview UPM' in run(p,ok=False)
    assert not (p/'Assets/GaussianAIWorldDev2').exists()
    p, models = project('missing old circle', True)
    (models/'magic-circle.glb').unlink(); run(p)
    p, models = project('duplicate base renderer', True)
    player = p/'Assets/GaussianSplatDotNet/Runtime/GaussianSplatPlayer.cs'; player.parent.mkdir(parents=True); player.touch()
    run(p, ok=False)
    p, models = project('symlinked flat asset', True)
    (models/'summoning-circle-flat.glb').symlink_to(sentinel); run(p, ok=False)
    assert sentinel.read_bytes() == b'outside'
print('PASS: AI World fresh UPM/source install, flat asset, GUID-preserving update, backup, duplicate and symlink rejection (mock SDK)')
