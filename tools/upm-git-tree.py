#!/usr/bin/env python3
"""Create a Git commit from the exact prepared UPM tarball, without checkout/push."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import subprocess
import tarfile

MAX_FILE = 95 * 1024 * 1024
REQUIRED = {
    'package.json', 'LICENSE.md', 'README.md', 'CHANGELOG.md',
    'Runtime/GaussianSplat.Unity.asmdef', 'Editor/GaussianSplat.Unity.Editor.asmdef',
    'Runtime/Plugins/GaussianSplat.Unity.Core.dll',
    'Runtime/Plugins/ZstdSharp.dll',
    'Shaders/GaussianAnisotropicURP.shader',
    'Samples~/Examples/Models/robot-animated.glb',
    'Third Party Notices/PROJECT.md',
}


def git(*args, data=None):
    return subprocess.run(['git', *args], input=data, stdout=subprocess.PIPE,
                          check=True).stdout.decode('ascii').strip()


def load(archive, version):
    files = {}
    folded = set()
    with tarfile.open(archive, 'r:gz') as tar:
        for member in tar:
            parts = member.name.split('/')
            if (len(parts) < 2 or parts[0] != 'package' or not member.isfile()
                    or any(p in ('', '.', '..') or p.casefold() == '.git' for p in parts)
                    or any(c in member.name for c in ('\\', '\x00', '\n', '\r', '\t', ':'))
                    or member.size <= 0 or member.size > MAX_FILE):
                raise ValueError(f'Unexpected UPM archive entry: {member.name!r}')
            path = '/'.join(parts[1:])
            # The trusted package generator only stages known package inputs.
            # Refuse common secret/build files even in a malformed archive.
            if any(p.casefold().startswith('.env') or p.casefold() in
                   ('servers.json', 'server-cache', 'obj', 'bin', 'dist') for p in parts[1:]):
                raise ValueError(f'Forbidden UPM archive entry: {path}')
            if path.casefold() in folded:
                raise ValueError(f'Duplicate UPM archive entry: {path}')
            folded.add(path.casefold())
            data = tar.extractfile(member).read()
            if len(data) != member.size:
                raise ValueError(f'Truncated UPM archive entry: {path}')
            files[path] = data
    if missing := REQUIRED - files.keys():
        raise ValueError('Missing UPM files: ' + ', '.join(sorted(missing)))
    manifest = json.loads(files['package.json'])
    if (manifest.get('name') != 'jp.takago.gaussiansplat'
            or manifest.get('version') != version
            or not any(s.get('path') == 'Samples~/Examples' for s in manifest.get('samples', []))):
        raise ValueError('UPM manifest does not match release version/sample contract')
    if version in ('0.3.1', '0.3.2', '0.3.3', '0.3.4', '0.3.5'):
        voice_required = {'Runtime/Voice/GaussianSplat.Unity.Voice.asmdef',
                          'Runtime/Voice/Voice.cs', 'Runtime/Voice/VoiceTools.cs',
                          'Runtime/Plugins/GaussianAIWorld.Shared.dll', 'Runtime/Plugins/GaussianAIWorld.Hub.Unity.dll'}
        if version == '0.3.5':
            voice_required = {p.replace('/Voice.cs','/VoiceDialogue.cs') for p in voice_required}
        elif version != '0.3.4':
            voice_required = {p.replace('/Voice.cs','/GaussianVoiceDialogue.cs').replace('/VoiceTools.cs','/GaussianVoiceTools.cs') for p in voice_required}
        if voice_required - files.keys() or manifest.get('dependencies', {}).get('jp.takago.voiceengine') != '0.4.1':
            raise ValueError('Missing unified voice runtime or dependency')
        if any(p.endswith('/System.Runtime.CompilerServices.Unsafe.dll') or p.endswith('/VoiceEngine.Core.dll') for p in files):
            raise ValueError('VoiceEngine owns its DLLs and Unsafe; duplicate dependency')
    elif 'Runtime/Plugins/System.Runtime.CompilerServices.Unsafe.dll' not in files:
        raise ValueError('Missing Unsafe for legacy UPM')
    if version in ('0.3.3', '0.3.4', '0.3.5'):
        required_editor = {'Editor/World/ConnectionSettingsWindow.cs', 'Editor/World/WorldSceneMenu.cs', 'Editor/World/GaussianSplat.Unity.World.Editor.asmdef'}
        if version == '0.3.3':
            required_editor = {p.replace('/ConnectionSettingsWindow.cs','/GaussianWorldSettingsWindow.cs').replace('/WorldSceneMenu.cs','/GaussianWorldSceneMenu.cs') for p in required_editor}
        if version == '0.3.4':
            required_editor |= {'Runtime/Player.cs', 'Runtime/World/World.cs', 'Runtime/World/Panel.cs'}
        if version == '0.3.5':
            required_editor = {p.replace('Editor/World/','Editor/Content/').replace('/WorldSceneMenu.cs','/ContentSceneMenu.cs') for p in required_editor}
            required_editor |= {'Runtime/Player.cs', 'Runtime/Content/ContentManager.cs', 'Runtime/Content/ContentPanel.cs'}
        if required_editor - files.keys():
            raise ValueError('Missing World Editor setup')
    return files


def tree(files):
    nested = {}
    for name, data in files.items():
        parts = name.split('/')
        node = nested
        for part in parts[:-1]:
            node = node.setdefault(part, {})
            if not isinstance(node, dict):
                raise ValueError(f'Conflicting UPM path: {name}')
        if parts[-1] in node:
            raise ValueError(f'Conflicting UPM path: {name}')
        node[parts[-1]] = data

    def write(node):
        records = []
        for name, data in sorted(node.items()):
            if isinstance(data, dict):
                prefix = '040000 tree ' + write(data)
            else:
                prefix = '100644 blob ' + git('hash-object', '-w', '--stdin', data=data)
            records.append(prefix.encode('ascii') + b'\t' + name.encode('utf-8') + b'\0')
        return git('mktree', '-z', data=b''.join(records))
    return write(nested)


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('archive', type=Path)
    p.add_argument('tag')
    p.add_argument('source_commit')
    p.add_argument('--parent')
    args = p.parse_args()
    if not re.fullmatch(r'v\d+\.\d+\.\d+(?:-preview[1-9]\d*)?', args.tag):
        p.error('Expected vX.Y.Z or vX.Y.Z-previewN')
    if not re.fullmatch(r'[0-9a-f]{40}', args.source_commit):
        p.error('Expected full source commit SHA')
    if args.parent and not re.fullmatch(r'[0-9a-f]{40}', args.parent):
        p.error('Expected full parent commit SHA')
    files = load(args.archive, args.tag[1:])
    oid = tree(files)
    digest = hashlib.sha256(args.archive.read_bytes()).hexdigest()
    message = f'GaussianSplat-DotNet UPM {args.tag}\n\nSource: {args.source_commit}\nArchive-SHA256: {digest}\n'
    cmd = ['commit-tree', oid]
    if args.parent:
        cmd += ['-p', args.parent]
    print(git(*cmd, '-m', message))


if __name__ == '__main__':
    main()
