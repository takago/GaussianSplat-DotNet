#!/usr/bin/env python3
"""Package layout/reproducibility tests with fake DLLs and NuGet metadata only."""
import json
import pathlib
import shutil
import subprocess
import sys
import tarfile
import tempfile

root = pathlib.Path(__file__).resolve().parents[1]
with tempfile.TemporaryDirectory(prefix='gaussian-upm-test-') as tmp:
    repo = pathlib.Path(tmp) / 'repo'; repo.mkdir()
    for folder in ('src/GaussianSplat.Unity', 'samples/Unity.Animation', 'samples/Unity.Simple', 'samples/Unity.Object', 'samples/Unity.Hub', 'samples/Unity.TextTo3D', 'samples/Unity.ImageTo3D', 'samples/GLB'):
        shutil.copytree(root / folder, repo / folder, ignore=shutil.ignore_patterns('bin', 'obj'))
    for file in ('tools/unity-package.py', 'docs/UNITY.md', 'docs/THIRD-PARTY-NOTICES.md', 'Directory.Build.props', 'LICENSE', 'RELEASE_NOTES.md'):
        dest = repo / file; dest.parent.mkdir(parents=True, exist_ok=True); shutil.copy2(root / file, dest)
    shutil.copytree(root/'docs/UPM-NOTICES', repo/'docs/UPM-NOTICES')
    core = repo / 'src/GaussianSplat.Unity.Core'; dlls = core / 'bin/Release/netstandard2.1'; dlls.mkdir(parents=True)
    deps = {'ZstdSharp.Port': 'ZstdSharp.dll', 'System.Runtime.CompilerServices.Unsafe': 'System.Runtime.CompilerServices.Unsafe.dll', 'BouncyCastle.Cryptography': 'BouncyCastle.Cryptography.dll'}
    for dll in ('GaussianSplat.Unity.Core.dll', *deps.values()): (dlls / dll).write_text('fake ' + dll)
    packages = pathlib.Path(tmp) / 'nuget'; packages.mkdir()
    libraries = {}
    versions = {'ZstdSharp.Port':'0.9.1', 'System.Runtime.CompilerServices.Unsafe':'6.1.0', 'BouncyCastle.Cryptography':'2.7.0'}
    for name in deps:
        version=versions[name]
        path = f'{name.lower()}/{version}'; pkg = packages / path; pkg.mkdir(parents=True)
        # Simulate NuGet packages that declare a license but omit the text.
        files = [name.lower()+'.nuspec']
        if name == 'BouncyCastle.Cryptography': files += ['LICENSE.txt', 'THIRD-PARTY-NOTICES.txt']
        for f in files: (pkg / f).write_text('fake notice')
        libraries[name+'/'+version] = {'type':'package','path':path,'files':files}
    (core/'obj').mkdir(); (core/'obj/project.assets.json').write_text(json.dumps({'libraries':libraries,'packageFolders':{str(packages):{}}}))
    (repo / '.env').write_text('NEVER-PACK-ME'); (dlls/'Newtonsoft.Json.dll').write_text('not distributed')
    def run(ok=True):
        r = subprocess.run([sys.executable, str(repo/'tools/unity-package.py'), '--no-build'], capture_output=True, text=True)
        assert (r.returncode == 0) == ok, r.stdout+r.stderr
    run(); output = repo/'dist/jp.takago.gaussiansplat-0.2.11.tgz'; original = output.read_bytes()
    with tarfile.open(output) as tf:
        names = set(tf.getnames()); manifest = json.load(tf.extractfile('package/package.json'))
        assert manifest['version'] == '0.2.11' and manifest['name'] == 'jp.takago.gaussiansplat'
        assert manifest['samples'][0]['path'] == 'Samples~/Examples'
        assert 'package/Samples~/Examples/Runtime/GaussianSummoningExample.cs' in names
        assert 'package/Samples~/Examples/Runtime/GaussianLoadBudgetControls.cs' in names
        assert 'package/Editor/GaussianHubSettingsWindow.cs' in names
        assert 'package/Editor/GaussianHubSettingsWindow.cs.meta' in names
        assert manifest['dependencies']['com.unity.nuget.newtonsoft-json'] == '3.2.2'
        for path in ('Runtime/GaussianSplat.Unity.asmdef', 'Editor/GaussianSplat.Unity.Editor.asmdef', 'Runtime/GaussianSplatPlayer.cs', 'Runtime/GaussianHubClient.cs', 'Shaders/GaussianAnisotropicURP.shader', 'Samples~/Examples/Runtime/GaussianGenerationExample.cs', 'Samples~/Examples/Runtime/GaussianCameraCapture.cs', 'Samples~/Examples/Editor/GaussianAnimationSample.cs', 'Samples~/Examples/Models/robot-animated.glb', 'LICENSE.md', 'CHANGELOG.md'):
            assert 'package/'+path in names, path
        for dll in ('GaussianSplat.Unity.Core.dll', *deps.values()):
            assert 'package/Runtime/Plugins/'+dll in names
            assert 'PluginImporter:' in tf.extractfile('package/Runtime/Plugins/'+dll+'.meta').read().decode()
        assert not any('Newtonsoft.Json.dll' in n or '.env' in n or '/obj/' in n for n in names)
        assert len([n for n in names if n.endswith('.nuspec')]) == 3
        assert len([n for n in names if n.endswith('THIRD-PARTY-NOTICES.txt')]) == 1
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
    next(packages.rglob('*.nuspec')).unlink(); run(ok=False); assert output.read_bytes() == original
print('PASS: mock UPM layout, DLL allowlist, dependency notices, stable GUIDs, reproducible archive, failed builds preserve old package')
