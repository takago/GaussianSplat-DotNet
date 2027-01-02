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
    run(); output = repo/'dist/jp.takago.gaussiansplat-0.3.5.tgz'; original = output.read_bytes()
    with tarfile.open(output) as tf:
        names = set(tf.getnames()); manifest = json.load(tf.extractfile('package/package.json'))
        assert manifest['version'] == '0.3.5' and manifest['name'] == 'jp.takago.gaussiansplat'
        assert manifest['samples'][0]['path'] == 'Samples~/Examples'
        assert 'package/Samples~/Examples/Runtime/Summon.cs' in names
        assert tf.extractfile('package/Samples~/Examples/Models/README.md').read() == (repo/'samples/GLB/README.md').read_bytes()
        assert b'Copyright (c) 2025 Adobe Inc.' in tf.extractfile('package/Third Party Notices/PROJECT.md').read()
        assert 'package/Samples~/Examples/Runtime/LoadBudgetControls.cs' in names
        assert 'package/Editor/HubSettingsWindow.cs' in names
        assert 'package/Editor/HubSettingsWindow.cs.meta' in names
        assert manifest['dependencies'] == {'com.unity.nuget.newtonsoft-json':'3.2.2','jp.takago.voiceengine':'0.4.1'}
        for path in ('Runtime/GaussianSplat.Unity.asmdef', 'Editor/GaussianSplat.Unity.Editor.asmdef', 'Runtime/Player.cs', 'Runtime/HubClient.cs', 'Shaders/GaussianAnisotropicURP.shader', 'Samples~/Examples/Runtime/GenerationDemo.cs', 'Samples~/Examples/Runtime/CameraCapture.cs', 'Samples~/Examples/Editor/AnimationMenu.cs', 'Samples~/Examples/Models/robot-animated.glb', 'LICENSE.md', 'CHANGELOG.md'):
            assert 'package/'+path in names, path
        for dll in ('GaussianSplat.Unity.Core.dll', 'ZstdSharp.dll', 'GaussianAIWorld.Shared.dll', 'GaussianAIWorld.Hub.Unity.dll'):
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
    preview=repo/'dist/jp.takago.gaussiansplat-0.3.5.tgz'
    with tarfile.open(preview) as tf:
        names=set(tf.getnames());assert 'package/Runtime/Content/ContentManager.cs' in names
        assert 'package/Runtime/Plugins/GaussianAIWorld.Shared.dll' in names
        assert manifest['displayName'] == 'GSdnt (GaussianSplat-DotNet)'
        for path, cls in (('Runtime/Player.cs','Player'), ('Runtime/Content/ContentManager.cs','ContentManager'), ('Runtime/Content/ContentPanel.cs','ContentPanel'), ('Runtime/Voice/VoiceDialogue.cs','VoiceDialogue')):
            source=tf.extractfile('package/'+path).read().decode()
            assert 'namespace GSdnt' in source and 'class '+cls in source and 'AddComponentMenu("GSdnt/'+cls+'")' in source, path
        for asmdef in ('Runtime/GaussianSplat.Unity.asmdef','Runtime/Voice/GaussianSplat.Unity.Voice.asmdef'):
            assert json.load(tf.extractfile('package/'+asmdef))['rootNamespace']=='GSdnt'
        assert 'package/Samples~/Content/API.ja.md' in names
        assert not any(n.startswith(('package/Runtime/World/', 'package/Editor/World/')) for n in names)
        assert not any(n.endswith(('/World.cs','/Panel.cs','/Voice.cs')) for n in names)
        assert 'GSdnt/Demos/Summoning' in tf.extractfile('package/Samples~/Examples/Editor/AnimationMenu.cs').read().decode()
        assert 'GSdnt/Samples/Content Retrieval' in tf.extractfile('package/Samples~/Examples/Editor/AnimationMenu.cs').read().decode()
        assert not any(n.endswith(('/GaussianSplatPlayer.cs','/GaussianWorldController.cs','/GaussianVoiceDialogue.cs')) for n in names)
        for name in ('ConnectionSettingsWindow.cs','ContentSceneMenu.cs','GaussianSplat.Unity.World.Editor.asmdef'):
            assert 'package/Editor/Content/'+name in names
            assert 'package/Editor/Content/'+name+'.meta' in names
        editor_asm=json.load(tf.extractfile('package/Editor/Content/GaussianSplat.Unity.World.Editor.asmdef'))
        assert editor_asm['includePlatforms']==['Editor'] and 'GaussianSplat.Unity.Voice' in editor_asm['references']
        scene_menu=tf.extractfile('package/Editor/Content/ContentSceneMenu.cs').read().decode()
        assert 'GSdnt/Demos/Text Interaction' in scene_menu and 'GSdnt/Demos/Voice Interaction' in scene_menu
        assert 'SaveCurrentModifiedScenesIfUserWantsTo' in scene_menu
        assert 'SRD.Core' not in scene_menu and 'SRD.Core' not in tf.extractfile('package/Editor/Content/ConnectionSettingsWindow.cs').read().decode()

        assert 'package/Samples~/SRD/Runtime/LocalProbe.cs' in names
        flat_path = 'package/Samples~/Examples/Models/summoning-circle-flat.glb'
        assert tf.extractfile(flat_path).read() == (repo/'samples/GLB/summoning-circle-flat.glb').read_bytes()
        for source in ('Runtime/Content/ContentManager.cs', 'Samples~/Examples/Runtime/Summon.cs'):
            assert b'GaussianSplatDotNet/summoning-circle-flat.glb' in tf.extractfile('package/'+source).read()
        sample_menu = tf.extractfile('package/Samples~/Examples/Editor/AnimationMenu.cs').read().decode()
        assert '"magic-circle.glb", "magic-circle-namuamidabutsu.glb", "summoning-circle-flat.glb"' in sample_menu
        assert 'Circle() => Create("magic-circle.glb")' in sample_menu
        for name in ('VoiceDialogue.cs','VoiceTools.cs','GaussianSplat.Unity.Voice.asmdef'):
            assert 'package/Runtime/Voice/'+name in names
            assert 'package/Runtime/Voice/'+name+'.meta' in names
        asm=json.load(tf.extractfile('package/Runtime/Voice/GaussianSplat.Unity.Voice.asmdef'))
        assert asm['references']==['GaussianSplat.Unity','VoiceEngine.Runtime'] and asm['autoReferenced']
        assert 'package/Samples~/SRDVoice/Runtime/VoiceDemo.cs' in names
        # Sony distributes its SDK as a unitypackage, not a guaranteed UPM
        # dependency. All sample source must preprocess to no code by default.
        srd_sources = sorted(n for n in names if n.startswith(('package/Samples~/SRD/', 'package/Samples~/SRDVoice/')) and n.endswith('.cs'))
        assert len(srd_sources) == 3
        for name in srd_sources:
            lines = [line.strip() for line in tf.extractfile(name).read().decode().splitlines() if line.strip() and not line.strip().startswith('//')]
            assert lines[0] == '#if GAUSSIANSPLAT_SRD' and lines[-1] == '#endif', name
            assert not any(line.startswith('#') for line in lines[1:-1]), name
        for name in ('package/Samples~/SRD/README.md', 'package/Samples~/SRDVoice/README.md'):
            assert b'GAUSSIANSPLAT_SRD' in tf.extractfile(name).read()
        assert all('GAUSSIANSPLAT_SRD' in s['description'] for s in manifest['samples'] if s['path'] in ('Samples~/SRD', 'Samples~/SRDVoice'))
        assert not any(n.endswith('/System.Runtime.CompilerServices.Unsafe.dll') or n.endswith('/VoiceEngine.Core.dll') or n.endswith('/System.Text.Json.dll') for n in names)
        assert not any('SRDisplayUnityPlugin' in n or 'Samples~/Voice/' in n for n in names)
    assert list((repo/'dist').glob('*.tgz'))==[output]
    run(False,'--voice-package','unused.tgz'); assert output.read_bytes()==original
    manifest=repo/'src/GaussianSplat.Unity/UPM/package.json'; old=manifest.read_text()
    manifest.write_text(old.replace('0.4.1','0.4.0')); run(ok=False); assert output.read_bytes()==original; manifest.write_text(old)
    next(packages.rglob('*.nuspec')).unlink(); run(ok=False); assert output.read_bytes() == original
print('PASS: single mock UPM layout, voice runtime, shared dependency policy, DLL allowlist, dependency notices, stable GUIDs, reproducible archive, failed builds preserve old package')
