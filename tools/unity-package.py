#!/usr/bin/env python3
"""Build a local Unity Package Manager tarball from source and restored DLLs.
No Git or registry writes. Review exact upstream notices before redistribution.
"""
import argparse
import gzip
import hashlib
import json
import os
from pathlib import Path, PurePosixPath
import re
import shutil
import subprocess
import tarfile
import tempfile
import uuid
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
UNITY = ROOT / 'src/GaussianSplat.Unity'
CORE = ROOT / 'src/GaussianSplat.Unity.Core'
UNSAFE = 'System.Runtime.CompilerServices.Unsafe.dll'
AIWORLD_DLLS = ('GaussianAIWorld.Shared', 'GaussianAIWorld.Hub.Unity')
MODELS = ('robot-animated', 'torus-animated', 'torus-static', 'magic-circle', 'magic-circle-namuamidabutsu')
SAMPLES = ('Animation', 'Simple', 'Object', 'Hub', 'TextTo3D', 'ImageTo3D')
DEPENDENCIES = {'ZstdSharp.Port': 'ZstdSharp.dll', 'System.Runtime.CompilerServices.Unsafe': 'System.Runtime.CompilerServices.Unsafe.dll'}
# Supplemental texts are version-specific, not a generic SPDX declaration.
EXPECTED_VERSIONS = {'ZstdSharp.Port': '0.9.1', 'System.Runtime.CompilerServices.Unsafe': '6.1.0'}
REQUIRED_NOTICES = ('ZstdSharp.Port-0.9.1-LICENSE.txt', 'Zstandard-1.6.0-LICENSE.txt',
                    'Unsafe-6.1.0-LICENSE.txt',
                    'Apache-2.0-LICENSE.txt', 'SOURCES.md')
# Stable package asset identifiers, independent of checkout path and release version.
NAMESPACE = uuid.UUID('19c22272-781a-42de-bb7a-041089c94441')


def copy(src, dst):
    if not src.is_file() or not src.stat().st_size:
        raise SystemExit(f'Missing or empty package input: {src}')
    if dst.exists():
        raise SystemExit(f'Duplicate package path: {dst}')
    dst.parent.mkdir(parents=True, exist_ok=True)
    shutil.copyfile(src, dst)


def copy_glob(source, pattern, destination):
    for src in sorted(source.glob(pattern)):
        copy(src, destination / src.name)


def collect_notices(package):
    # The build's lock file determines exact versions and package roots. Do not
    # guess the transitive Unsafe version or fetch newer notices from the web.
    assets = json.loads((CORE / 'obj/project.assets.json').read_text())
    for name in DEPENDENCIES:
        matches = [(key, value) for key, value in assets['libraries'].items()
                   if key.split('/')[0].lower() == name.lower() and value['type'] == 'package']
        if len(matches) != 1:
            raise SystemExit(f'Expected exactly one restored package for {name}')
        key, lib = matches[0]
        if key.split('/', 1)[1] != EXPECTED_VERSIONS[name]:
            raise SystemExit(f'Unreviewed dependency version: {key}; update the pinned license texts and version policy.')
        directory = next((Path(folder) / lib['path'] for folder in assets['packageFolders']
                          if (Path(folder) / lib['path']).is_dir()), None)
        if directory is None:
            raise SystemExit(f'NuGet package directory missing: {key}')
        dest = package / 'Third Party Notices' / key.replace('/', '-')
        files = []
        for rel in lib['files']:
            p = PurePosixPath(rel)
            if p.is_absolute() or '..' in p.parts:
                raise SystemExit('Unsafe package metadata path')
            base = p.name.lower()
            if (base.endswith('.nuspec') or re.search(r'license|licence|notice|copyright|third.party|copying|readme', base)
                    and not base.endswith(('.dll', '.pdb'))):
                copy(directory / rel, dest / rel)
                files.append(rel)
        if not any(s.lower().endswith('.nuspec') for s in files):
            raise SystemExit(f'Package license metadata missing: {key}')
        print(f'Notices: {key}: {len(files)} restored file(s), plus version-specific supplemental texts.')


def metadata(package):
    # Samples~ are ignored by UPM until imported. Let Unity assign fresh sample
    # GUIDs on import, avoiding collisions with previous imported sample versions.
    for p in sorted(package.rglob('*')):
        rel = p.relative_to(package)
        if rel.parts[0].endswith('~') or p.name.endswith('.meta'):
            continue
        guid = uuid.uuid5(NAMESPACE, rel.as_posix()).hex
        body = f'fileFormatVersion: 2\nguid: {guid}\n'
        common = '  userData: \n  assetBundleName: \n  assetBundleVariant: \n'
        if p.is_dir():
            body += 'folderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n' + common
        elif p.suffix == '.cs':
            body += ('MonoImporter:\n  externalObjects: {}\n  serializedVersion: 2\n'
                     '  defaultReferences: []\n  executionOrder: 0\n  icon: {instanceID: 0}\n') + common
        elif p.suffix == '.asmdef':
            body += 'AssemblyDefinitionImporter:\n  externalObjects: {}\n' + common
        elif p.suffix == '.shader':
            body += ('ShaderImporter:\n  externalObjects: {}\n  defaultTextures: []\n'
                     '  nonModifiableTextures: []\n  preprocessorOverride: 0\n') + common
        elif p.suffix == '.dll':
            body += ('PluginImporter:\n  externalObjects: {}\n  serializedVersion: 2\n'
                     '  iconMap: {}\n  executionOrder: {}\n  defineConstraints: []\n'
                     '  isPreloaded: 0\n  isOverridable: 0\n  isExplicitlyReferenced: 0\n'
                     '  validateReferences: 1\n  platformData:\n  - first:\n      Any: \n'
                     '    second:\n      enabled: 1\n      settings: {}\n'
                     '  - first:\n      Editor: Editor\n    second:\n      enabled: 1\n'
                     '      settings:\n        DefaultValueInitialized: true\n') + common
        else:
            body += 'DefaultImporter:\n  externalObjects: {}\n' + common
        p.with_name(p.name + '.meta').write_text(body, encoding='utf-8')


def stage(package):
    manifest = json.loads((UNITY / 'UPM/package.json').read_text())
    version = ET.parse(ROOT / 'Directory.Build.props').findtext('.//Version')
    if manifest['version'] != version:
        raise SystemExit('Unity manifest version differs from .NET version')
    if manifest['dependencies'].get('jp.takago.voiceengine') != '0.4.1':
        raise SystemExit('Expected VoiceEngine 0.4.1 dependency')
    manifest['description'] += ' Includes content management, tool and voice APIs.'
    manifest['documentationUrl'] = 'https://github.com/takago/GaussianSplat-DotNet'
    manifest['samples'].extend([
        {'displayName':'Content Guide','description':'Content API and setup instructions.','path':'Samples~/Content'},
        {'displayName':'SRD Local','description':'Safe to import without Sony SDK. To use: install SDK 2.6.0 and enable GAUSSIANSPLAT_SRD.','path':'Samples~/SRD'},
        {'displayName':'SRD Voice','description':'Safe to import without Sony SDK. To use: import SRD Local and enable GAUSSIANSPLAT_SRD. Experimental.','path':'Samples~/SRDVoice'},
    ])
    (package/'package.json').write_text(json.dumps(manifest,indent=2)+'\n')
    for folder in ('Runtime', 'Editor', 'Shaders'):
        copy_glob(UNITY / folder, '*.shader' if folder == 'Shaders' else '*.cs', package / folder)
    copy(UNITY / 'UPM/GaussianSplat.Unity.asmdef', package / 'Runtime/GaussianSplat.Unity.asmdef')
    copy(UNITY / 'UPM/GaussianSplat.Unity.Editor.asmdef', package / 'Editor/GaussianSplat.Unity.Editor.asmdef')
    dlls = CORE / 'bin/Release/netstandard2.1'
    for dll in ('GaussianSplat.Unity.Core.dll', *DEPENDENCIES.values()):
        # VoiceEngine owns the single Unsafe DLL in the Unity project.
        if dll != UNSAFE:
            copy(dlls / dll, package / 'Runtime/Plugins' / dll)
    copy(ROOT / 'LICENSE', package / 'LICENSE.md')
    copy(ROOT / 'docs/THIRD-PARTY-NOTICES.md', package / 'Third Party Notices/PROJECT.md')
    copy(ROOT / 'docs/UNITY.md', package / 'README.md')
    copy(ROOT / 'RELEASE_NOTES.md', package / 'CHANGELOG.md')
    collect_notices(package)
    # Maintainers can include additional reviewed upstream license text (not
    # binaries) here if NuGet packages omit required third-party notices.
    supplemental = ROOT / 'docs/UPM-NOTICES'
    for name in REQUIRED_NOTICES:
        if not (supplemental / name).is_file() or not (supplemental / name).stat().st_size:
            raise SystemExit(f'Missing required supplemental license text: {name}')
    if supplemental.is_dir():
        for src in sorted(supplemental.rglob('*')):
            if src.is_file():
                if src.is_symlink() or src.suffix.lower() not in ('.txt', '.md'):
                    raise SystemExit(f'Unexpected supplemental notice: {src}')
                copy(src, package / 'Third Party Notices/Supplemental' / src.relative_to(supplemental))
    examples = package / 'Samples~/Examples'
    for sample in SAMPLES:
        for folder in ('Runtime', 'Editor'):
            copy_glob(ROOT / f'samples/Unity.{sample}' / folder, '*.cs', examples / folder)
        copy(ROOT / f'samples/Unity.{sample}/README.md', examples / 'Guides' / f'{sample}.md')
    copy(ROOT / 'samples/GLB/README.md', examples / 'Models/README.md')
    for model in MODELS:
        copy(ROOT / f'samples/GLB/{model}.glb', examples / 'Models' / f'{model}.glb')
    for assembly in AIWORLD_DLLS:
        copy(ROOT / f'samples/{assembly}/bin/Release/netstandard2.1/{assembly}.dll',package / 'Runtime/Plugins' / (assembly+'.dll'))
    copy_glob(ROOT/'samples/Unity.AIWorld/Runtime','*.cs',package/'Runtime/Content')
    copy_glob(ROOT/'samples/Unity.AIWorld/Voice','*.cs',package/'Runtime/Voice')
    copy_glob(ROOT/'samples/Unity.AIWorld/Editor','*.cs',package/'Editor/Content')
    copy(ROOT/'samples/Unity.AIWorld/Editor/GaussianSplat.Unity.World.Editor.asmdef',package/'Editor/Content/GaussianSplat.Unity.World.Editor.asmdef')
    copy(UNITY/'UPM/GaussianSplat.Unity.Voice.asmdef',package/'Runtime/Voice/GaussianSplat.Unity.Voice.asmdef')
    copy(ROOT/'samples/Unity.AIWorld/DEV16.ja.md',package/'Samples~/Content/README.ja.md')
    copy(ROOT/'samples/Unity.AIWorld/API.ja.md',package/'Samples~/Content/API.ja.md')
    copy(ROOT/'samples/GLB/summoning-circle-flat.glb',examples/'Models/summoning-circle-flat.glb')
    for name in ('Placement.cs','LocalProbe.cs'):
        copy(ROOT/'samples/Unity.SRD/Runtime'/name,package/'Samples~/SRD/Runtime'/name)
    copy(ROOT/'samples/Unity.SRD/README.md',package/'Samples~/SRD/README.md')
    copy(ROOT/'samples/Unity.SRD/Runtime/VoiceDemo.cs',package/'Samples~/SRDVoice/Runtime/VoiceDemo.cs')
    copy(ROOT/'samples/Unity.SRD/README.md',package/'Samples~/SRDVoice/README.md')
    copy(ROOT/'samples/Unity.AIWorld/DEV16.ja.md',package/'Documentation~/Content.ja.md')
    metadata(package)
    return manifest


def archive(package, output):
    # Standard npm/UPM tarball root; normalize archive metadata, never package
    # the working tree, caches, .env, keys, or external user models.
    with output.open('wb') as raw, gzip.GzipFile(filename='', fileobj=raw, mode='wb', mtime=0) as gz, tarfile.open(fileobj=gz, mode='w') as tar:
        for path in sorted(package.rglob('*')):
            if not path.is_file():
                continue
            info = tar.gettarinfo(str(path), 'package/' + path.relative_to(package).as_posix())
            info.uid = info.gid = info.mtime = 0
            info.uname = info.gname = ''
            info.mode = 0o644
            with path.open('rb') as f:
                tar.addfile(info, f)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--no-build', action='store_true', help='Use an already-built compatibility assembly (developer test only).')
    parser.add_argument('--aiworld-preview', action='store_true', help='Compatibility flag; Content APIs are included by default.')
    args = parser.parse_args()
    if not args.no_build:
        dotnet = os.environ.get('DOTNET', 'dotnet')
        if not shutil.which(dotnet):
            dotnet = str(Path.home() / '.dotnet/dotnet')
        subprocess.run([dotnet, 'build', '-c', 'Release', str(CORE / 'GaussianSplat.Unity.Core.csproj')], cwd=ROOT, check=True)
        subprocess.run([dotnet,'build','-c','Release',str(ROOT/'samples/GaussianAIWorld.Hub.Unity/GaussianAIWorld.Hub.Unity.csproj')],cwd=ROOT,check=True)
    dist = ROOT / 'dist'; dist.mkdir(exist_ok=True)
    with tempfile.TemporaryDirectory(prefix='unity-package-', dir=dist) as tmp:
        package = Path(tmp) / 'package'; package.mkdir()
        manifest = stage(package)
        output = dist / f"{manifest['name']}-{manifest['version']}.tgz"
        temp = Path(tmp) / 'output.tgz'
        archive(package, temp)
        os.replace(temp, output)
    print(f'Local UPM package: {output}\nRequires Unity Editor import and license review before publication.')


if __name__ == '__main__':
    main()
