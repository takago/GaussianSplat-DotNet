#!/usr/bin/env python3
"""Package layout/reproducibility tests with fake DLLs and NuGet metadata only."""
import json
import hashlib
import io
import pathlib
import shutil
import subprocess
import sys
import tarfile
import tempfile

root = pathlib.Path(__file__).resolve().parents[1]
with tempfile.TemporaryDirectory(prefix='gaussian-upm-test-') as tmp:
    repo = pathlib.Path(tmp) / 'repo'; repo.mkdir()
    for folder in ('src/GaussianSplat.Unity', 'samples/Unity.Animation', 'samples/Unity.Simple', 'samples/Unity.Object', 'samples/Unity.Hub', 'samples/Unity.TextTo3D', 'samples/Unity.ImageTo3D', 'samples/Unity.AIWorld', 'samples/Unity.SRD', 'samples/GLB'):
        shutil.copytree(root / folder, repo / folder, ignore=shutil.ignore_patterns('bin', 'obj'))
    for file in ('tools/unity-package.py', 'docs/UNITY.md', 'docs/THIRD-PARTY-NOTICES.md', 'Directory.Build.props', 'LICENSE', 'RELEASE_NOTES.md'):
        dest = repo / file; dest.parent.mkdir(parents=True, exist_ok=True); shutil.copy2(root / file, dest)
    shutil.copytree(root/'docs/UPM-NOTICES', repo/'docs/UPM-NOTICES')
    core = repo / 'src/GaussianSplat.Unity.Core'; dlls = core / 'bin/Release/netstandard2.1'; dlls.mkdir(parents=True)
    deps = {'ZstdSharp.Port': 'ZstdSharp.dll', 'System.Runtime.CompilerServices.Unsafe': 'System.Runtime.CompilerServices.Unsafe.dll'}
    for dll in ('GaussianSplat.Unity.Core.dll', *deps.values()): (dlls / dll).write_text('fake ' + dll)
    packages = pathlib.Path(tmp) / 'nuget'; packages.mkdir()
    libraries = {}
    versions = {'ZstdSharp.Port':'0.9.1', 'System.Runtime.CompilerServices.Unsafe':'6.1.0'}
    for name in deps:
        version=versions[name]
        path = f'{name.lower()}/{version}'; pkg = packages / path; pkg.mkdir(parents=True)
        # Simulate NuGet packages that declare a license but omit the text.
        files = [name.lower()+'.nuspec']
        for f in files: (pkg / f).write_text('fake notice')
        libraries[name+'/'+version] = {'type':'package','path':path,'files':files}
    (core/'obj').mkdir(); (core/'obj/project.assets.json').write_text(json.dumps({'libraries':libraries,'packageFolders':{str(packages):{}}}))
    (repo / '.env').write_text('NEVER-PACK-ME'); (dlls/'Newtonsoft.Json.dll').write_text('not distributed')
    for name in ('GaussianAIWorld.Shared','GaussianAIWorld.Hub.Unity'):
        d=repo/'samples'/name/'bin/Release/netstandard2.1';d.mkdir(parents=True)
        (d/(name+'.dll')).write_text('fake '+name)
    def run(ok=True, *args):
        r = subprocess.run([sys.executable, str(repo/'tools/unity-package.py'), '--no-build', *args], capture_output=True, text=True)
        assert (r.returncode == 0) == ok, r.stdout+r.stderr
    run(); output = repo/'dist/jp.takago.gaussiansplat-0.3.0-preview1.tgz'; original = output.read_bytes()
    with tarfile.open(output) as tf:
        names = set(tf.getnames()); manifest = json.load(tf.extractfile('package/package.json'))
        assert manifest['version'] == '0.3.0-preview1' and manifest['name'] == 'jp.takago.gaussiansplat'
        assert manifest['samples'][0]['path'] == 'Samples~/Examples'
        assert 'package/Samples~/Examples/Runtime/GaussianSummoningExample.cs' in names
        assert tf.extractfile('package/Samples~/Examples/Models/README.md').read() == (repo/'samples/GLB/README.md').read_bytes()
        assert b'Copyright (c) 2025 Adobe Inc.' in tf.extractfile('package/Third Party Notices/PROJECT.md').read()
        assert 'package/Samples~/Examples/Runtime/GaussianLoadBudgetControls.cs' in names
        assert 'package/Editor/GaussianHubSettingsWindow.cs' in names
        assert 'package/Editor/GaussianHubSettingsWindow.cs.meta' in names
        assert manifest['dependencies']['com.unity.nuget.newtonsoft-json'] == '3.2.2'
        for path in ('Runtime/GaussianSplat.Unity.asmdef', 'Editor/GaussianSplat.Unity.Editor.asmdef', 'Runtime/GaussianSplatPlayer.cs', 'Runtime/GaussianHubClient.cs', 'Shaders/GaussianAnisotropicURP.shader', 'Samples~/Examples/Runtime/GaussianGenerationExample.cs', 'Samples~/Examples/Runtime/GaussianCameraCapture.cs', 'Samples~/Examples/Editor/GaussianAnimationSample.cs', 'Samples~/Examples/Models/robot-animated.glb', 'LICENSE.md', 'CHANGELOG.md'):
            assert 'package/'+path in names, path
        for dll in ('GaussianSplat.Unity.Core.dll', *deps.values()):
            assert 'package/Runtime/Plugins/'+dll in names
            assert 'PluginImporter:' in tf.extractfile('package/Runtime/Plugins/'+dll+'.meta').read().decode()
        assert not any('Newtonsoft.Json.dll' in n or 'BouncyCastle' in n or '.env' in n or '/obj/' in n for n in names)
        assert len([n for n in names if n.endswith('.nuspec')]) == len(deps)
        assert not any(n.endswith('THIRD-PARTY-NOTICES.txt') for n in names)
        for src in (repo/'docs/UPM-NOTICES').iterdir():
            assert tf.extractfile('package/Third Party Notices/Supplemental/'+src.name).read() == src.read_bytes()
        metas = [tf.extractfile(n).read().decode().split('guid: ')[1].splitlines()[0] for n in names if n.endswith('.meta')]
        assert len(metas) == len(set(metas)) and all(len(g) == 32 for g in metas)
        assert not any(n.startswith('package/Samples~/') and n.endswith('.meta') for n in names)
    run(); assert output.read_bytes() == original
    (dlls / 'ZstdSharp.dll').unlink(); run(ok=False); assert output.read_bytes() == original
    (dlls / 'ZstdSharp.dll').write_text('fake ZstdSharp.dll')
    supplemental=repo/'docs/UPM-NOTICES/Unsafe-6.1.0-LICENSE.txt'; license_text=supplemental.read_bytes()
    supplemental.unlink(); run(ok=False); assert output.read_bytes() == original
    supplemental.write_bytes(license_text)
    lock=core/'obj/project.assets.json'; old=lock.read_text(); lock.write_text(old.replace('ZstdSharp.Port/0.9.1','ZstdSharp.Port/0.9.2'))
    run(ok=False); assert output.read_bytes() == original; lock.write_text(old)
    # Compatibility flag produces the identical full preview.
    run(True,'--aiworld-preview'); assert output.read_bytes() == original
    preview=repo/'dist/jp.takago.gaussiansplat-0.3.0-preview1.tgz'
    with tarfile.open(preview) as tf:
        names=set(tf.getnames());assert 'package/Runtime/World/GaussianWorldController.cs' in names
        assert 'package/Runtime/Plugins/GaussianAIWorld.Shared.dll' in names
        assert 'package/Samples~/SRD/Runtime/SRDLocalProbe.cs' in names
        assert 'package/Samples~/Examples/Models/summoning-circle-flat.glb' in names
        assert not any('GaussianVoiceDialogue.cs' in n or 'SRDVoiceDemo.cs' in n for n in names)
        assert 'package/Runtime/Plugins/System.Runtime.CompilerServices.Unsafe.dll' in names
    voice=pathlib.Path(tmp)/'voice.tgz'
    blobs={n:b'mock '+n.encode() for n in ('VoiceEngine.Core.dll','System.Text.Json.dll','System.Runtime.CompilerServices.Unsafe.dll')}
    with tarfile.open(voice,'w:gz') as tf:
        def add(n,b):
            i=tarfile.TarInfo('package/'+n);i.size=len(b);tf.addfile(i,io.BytesIO(b))
        add('package.json',json.dumps({'name':'jp.takago.voiceengine','version':'0.4.0'}).encode())
        prefix='Runtime/Plugins/VoiceEngine/'
        add(prefix+'manifest.json',json.dumps({'dlls':{n:hashlib.sha256(b).hexdigest() for n,b in blobs.items()}}).encode())
        for n,b in blobs.items():add(prefix+n,b)
    run(True,'--aiworld-preview','--voice-package',str(voice))
    voiced=repo/'dist/jp.takago.gaussiansplat-0.3.0-preview1-voice.tgz'
    with tarfile.open(voiced) as tf:
        names=set(tf.getnames());manifest=json.load(tf.extractfile('package/package.json'))
        assert manifest['dependencies']['jp.takago.voiceengine']=='0.4.0'
        assert 'package/Samples~/Voice/Runtime/GaussianVoiceDialogue.cs' in names
        assert 'package/Samples~/SRDVoice/Runtime/SRDVoiceDemo.cs' in names
        assert not any(n.endswith('/System.Runtime.CompilerServices.Unsafe.dll') or n.endswith('/VoiceEngine.Core.dll') for n in names)
        assert not any('SRDisplayUnityPlugin' in n for n in names)
    assert output.read_bytes()==original
    run(True,'--voice-package',str(voice)); assert output.read_bytes()==original
    next(packages.rglob('*.nuspec')).unlink(); run(ok=False); assert output.read_bytes() == original
print('PASS: preview/voice mock UPM layout, DLL allowlist, VoiceEngine hash manifest, dependency notices, stable GUIDs, reproducible archive, failed builds preserve old package')
