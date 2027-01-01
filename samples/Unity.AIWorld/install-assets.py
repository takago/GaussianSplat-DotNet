#!/usr/bin/env python3
"""Preflight and install only the managed AI World files; Unity must be closed."""
import json
from pathlib import Path
import shutil
import sys
import tempfile

project = Path(sys.argv[1])
update = sys.argv[2] == 'true'
assets = project / 'Assets'
code = assets / 'GaussianAIWorldDev2'  # retain old folder and script GUID
models = assets / 'StreamingAssets' / 'GaussianSplatDotNet'
files = ('GaussianAIWorldExample.cs', 'GaussianWorldController.cs', 'GaussianWorldPanel.cs', 'GaussianWorldApiSmoke.cs', 'Plugins/GaussianAIWorld.Shared.dll',
         'Plugins/GaussianAIWorld.Hub.Unity.dll')
circle = models / 'summoning-circle-flat.glb'


def fail(message):
    raise SystemExit(message)


def check_path(path, directory=False):
    for part in (path, *path.parents):
        if part == project:
            break
        if part.is_symlink():
            fail(f'Refusing symlinked destination: {part}')
        if part.exists() and part != path and not part.is_dir():
            fail(f'Expected directory: {part}')
    if path.exists() and not (path.is_dir() if directory else path.is_file()):
        fail(f'Unexpected path type: {path}')


for folder in (assets, code, code/'Plugins', models):
    check_path(folder, directory=True)
for path in (code.with_suffix('.meta'), code/'Plugins.meta', circle, circle.with_suffix('.glb.meta'), models/'robot-animated.glb'):
    check_path(path)
for name in files:
    path = code/name
    check_path(path)
    check_path(Path(str(path)+'.meta'))

if update:
    if not (code/'GaussianAIWorldExample.cs').is_file():
        fail('Existing AI World install not found. Omit --update for a fresh installation.')
elif code.exists() or code.with_suffix('.meta').exists():
    fail('AI World already installed. Close Unity and use --update to preserve GUIDs.')
if not (models/'robot-animated.glb').is_file() or not (models/'robot-animated.glb').stat().st_size:
    fail('Import v0.2.13 Examples/model assets before installing AI World.')
if circle.exists() and not circle.stat().st_size:
    fail('Existing flat summoning circle is empty. Restore/remove it before installation.')
deps = json.loads((project/'Packages/manifest.json').read_text())['dependencies']
if 'com.unity.render-pipelines.universal' not in deps:
    fail('Use a Unity 6 URP project.')
source = (assets/'GaussianSplatDotNet'/'Runtime'/'GaussianSplatPlayer.cs').is_file()
upm = 'jp.takago.gaussiansplat' in deps or (project/'Packages'/'jp.takago.gaussiansplat').is_dir()
if source == upm:
    fail('Install exactly one base renderer (v0.2.13 UPM or source installer).')
# Full preview UPM already contains World scripts and DLLs.
if upm:
    dependency = str(deps.get('jp.takago.gaussiansplat', ''))
    if '0.3.3' in dependency or '0.3.2' in dependency or '0.3.1' in dependency or '0.3.0' in dependency or '0.2.14-dev16' in dependency:
        fail('Full preview UPM already includes AI World; do not source-install it.')
    for package in (project/'Packages'/'jp.takago.gaussiansplat', *(project/'Library'/'PackageCache').glob('jp.takago.gaussiansplat@*')):
        if (package/'Runtime'/'World'/'GaussianWorldController.cs').is_file():
            fail('Full preview UPM already includes AI World; use a separate legacy project.')
# Detect duplicate sample files in active project-owned folders. Do not modify package cache.
for root in (assets, project/'Packages'):
    for name in files:
        for path in root.rglob(Path(name).name):
            if code not in path.parents:
                fail(f'Existing AI World file outside managed folder: {path}')

if len(sys.argv) == 3:
    sys.exit(0)
stage = Path(sys.argv[3])
work = [(stage/'code'/name, code/name) for name in files]
if not circle.exists():
    work.append((stage/'summoning-circle-flat.glb', circle))
for src, _ in work:
    if not src.is_file() or not src.stat().st_size:
        fail(f'Missing staged file: {src}')
# Save existing files and their metadata outside Assets. Keep local content and .meta unchanged.
if update:
    backup = Path(tempfile.mkdtemp(prefix='.aiworld-backup.', dir=project))
    shutil.copytree(code, backup/'code', symlinks=True)
    if code.with_suffix('.meta').is_file():
        shutil.copy2(code.with_suffix('.meta'), backup/'code.meta')
    print(f'Previous AI World backed up: {backup}')
for src, dst in work:
    dst.parent.mkdir(parents=True, exist_ok=True)
    shutil.copy2(src, dst)
print(f'Installed {code}; flat summoning asset ready. Existing .meta files preserved.')
