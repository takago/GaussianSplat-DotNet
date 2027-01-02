#!/usr/bin/env python3
"""Exercise installer against disposable projects using a fake SDK (not a compilation test)."""
import json, os, pathlib, shutil, subprocess, tempfile
root = pathlib.Path(__file__).resolve().parents[1]
with tempfile.TemporaryDirectory(prefix='gaussian-install-test-') as tmp:
    t = pathlib.Path(tmp)
    # Copy only installer inputs so the mock SDK never touches a real build.
    repo = t/'repo'; repo.mkdir()
    for name in ('samples/Unity.Animation', 'samples/Unity.Simple', 'samples/Unity.Object', 'samples/Unity.Hub', 'samples/Unity.TextTo3D', 'samples/Unity.ImageTo3D', 'samples/GLB',
                 'src/GaussianSplat.Unity', 'src/GaussianSplat.Unity.Core'):
        shutil.copytree(root/name, repo/name, ignore=shutil.ignore_patterns('bin','obj'))
    shutil.copy2(root/'LICENSE', repo/'LICENSE'); (repo/'docs').mkdir()
    shutil.copy2(root/'docs/THIRD-PARTY-NOTICES.md', repo/'docs/THIRD-PARTY-NOTICES.md')
    sdk = t/'fake-dotnet'
    sdk.write_text('''#!/bin/sh
set -eu
out=src/GaussianSplat.Unity.Core/bin/Release/netstandard2.1
mkdir -p "$out"
printf fake-dll > "$out/GaussianSplat.Unity.Core.dll"
printf fake-zstd > "$out/ZstdSharp.dll"
printf fake-unsafe > "$out/System.Runtime.CompilerServices.Unsafe.dll"
''')
    sdk.chmod(0o755)
    project = t/'Unity Project'; (project/'Assets').mkdir(parents=True)
    (project/'Packages').mkdir(); (project/'ProjectSettings').mkdir()
    (project/'ProjectSettings/ProjectVersion.txt').write_text('m_EditorVersion: 6000.7.1f1\n')
    manifest = project/'Packages/manifest.json'
    manifest.write_text(json.dumps({'dependencies':{'com.unity.render-pipelines.universal':'x','com.unity.nuget.newtonsoft-json':'3.2.2'}}))
    original = manifest.read_bytes()
    installer = repo/'samples/Unity.Animation/install.sh'
    def run(*args, ok=True):
        result = subprocess.run(['bash',str(installer),*args,str(project)], env=dict(os.environ,DOTNET=str(sdk)),capture_output=True,text=True)
        assert (result.returncode == 0) == ok, result.stdout+result.stderr
        return result.stdout
    run('--update',ok=False)
    deps = json.loads(original)
    deps['dependencies']['jp.takago.gaussiansplat']='file:/tmp/test.tgz'
    manifest.write_text(json.dumps(deps)); run(ok=False)
    assert not (project/'Assets/GaussianSplatDotNet').exists()
    manifest.write_bytes(original); run(); run(ok=False)
    asset = project/'Assets/GaussianSplatDotNet'; models = project/'Assets/StreamingAssets/GaussianSplatDotNet'
    flat = models/'summoning-circle-flat.glb'
    assert flat.read_bytes() == (root/'samples/GLB/summoning-circle-flat.glb').read_bytes()
    flat.unlink()
    player = asset/'Runtime/GaussianSplatPlayer.cs'; meta = player.with_suffix('.cs.meta')
    meta.write_text('guid: 0123456789abcdef0123456789abcdef\n')
    player.write_text('// local old code\n'); (asset/'Runtime/UserCode.cs').write_text('// user code\n')
    custom = models/'robot-animated.glb'; custom.write_bytes(b'custom existing model')
    (models/'torus-static.glb').unlink(); (asset/'Editor/GaussianSplatPlayerEditor.cs').unlink()
    obsolete = asset/'Plugins/BouncyCastle.Cryptography.dll'
    obsolete.write_bytes(b'legacy managed dependency')
    obsolete.with_suffix('.dll.meta').write_text('legacy meta')
    run('--update')
    assert not obsolete.exists() and not obsolete.with_suffix('.dll.meta').exists()
    assert player.read_bytes() == (root/'src/GaussianSplat.Unity/Runtime/GaussianSplatPlayer.cs').read_bytes()
    assert meta.read_text() == 'guid: 0123456789abcdef0123456789abcdef\n'
    assert (asset/'Runtime/UserCode.cs').read_text() == '// user code\n'
    assert custom.read_bytes() == b'custom existing model'
    assert flat.read_bytes() == (root/'samples/GLB/summoning-circle-flat.glb').read_bytes()
    assert (models/'torus-static.glb').is_file() and (asset/'Editor/GaussianSplatPlayerEditor.cs').is_file()
    assert (asset/'Runtime/GaussianSimpleExample.cs').is_file()
    assert (asset/'Runtime/GaussianObjectExample.cs').is_file()
    assert (asset/'Plugins/ZstdSharp.dll').read_bytes() == b'fake-zstd'
    assert (asset/'Plugins/System.Runtime.CompilerServices.Unsafe.dll').read_bytes() == b'fake-unsafe'
    assert (asset/'Runtime/GaussianHubExample.cs').is_file()
    assert (asset/'Runtime/GaussianSummoningExample.cs').is_file()
    assert (asset/'Runtime/GaussianLoadBudgetControls.cs').is_file()
    assert (asset/'Runtime/GaussianGenerationExample.cs').is_file()
    assert (asset/'Editor/GaussianHubSettingsWindow.cs').is_file()
    assert (asset/'Runtime/GaussianCameraCapture.cs').is_file()
    duplicate = project/'Assets/System.Runtime.CompilerServices.Unsafe.dll'
    duplicate.write_bytes(b'other dependency'); run('--update',ok=False)
    assert duplicate.read_bytes() == b'other dependency'; duplicate.unlink()
    assert manifest.read_bytes() == original
    backups = list(project.glob('.gaussiansplat-backup.*')); assert len(backups) == 1
    assert (backups[0]/'code/Plugins/BouncyCastle.Cryptography.dll').read_bytes() == b'legacy managed dependency'
    assert (backups[0]/'code/Runtime/GaussianSplatPlayer.cs').read_text() == '// local old code\n'
    # Preflight must reject a symlink at a managed destination, even for explicit update.
    sentinel=t/'outside'; sentinel.write_text('do not overwrite')
    player.unlink(); player.symlink_to(sentinel); run('--update',ok=False)
    assert sentinel.read_text()=='do not overwrite'
print('PASS: mock SDK fresh install, update, .meta preservation, local model retention, backup, manifest preservation, symlink rejection')
