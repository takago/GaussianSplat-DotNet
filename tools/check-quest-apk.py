#!/usr/bin/env python3
"""Check APK entries; not a replacement for signature verification or an XR run."""
import pathlib, sys, zipfile
apk, shader = map(pathlib.Path, sys.argv[1:])
with zipfile.ZipFile(apk) as z:
    names = set(z.namelist())
    assert z.testzip() is None, 'ZIP integrity failed'
    for name in ('gaussian.hlsl.sks','torus-face-on.glb','torus-pitch.glb','robot-animated.glb','magic-circle.glb','magic-circle-namuamidabutsu.glb'):
        assert 'assets/'+name in names, f'Missing asset {name}'
    assert z.read('assets/gaussian.hlsl.sks') == shader.read_bytes(), 'Shader asset mismatch'
    for name in ('magic-circle.glb','magic-circle-namuamidabutsu.glb'):
        source = pathlib.Path(__file__).resolve().parents[1]/'samples'/'GLB'/name
        assert z.read('assets/'+name) == source.read_bytes(), f'Sample asset mismatch: {name}'
    libs = sorted(n for n in names if n.startswith('lib/arm64-v8a/') and n.endswith('.so'))
    assert any('stereokit' in n.lower() for n in libs), 'ARM64 StereoKit library missing'
    assert any('openxr_loader' in n.lower() for n in libs), 'ARM64 OpenXR loader missing'
    assert 'AndroidManifest.xml' in names, 'Missing manifest'
    print('PASS: ARM64 native libraries and model/shader assets')
    print('\n'.join(libs))
