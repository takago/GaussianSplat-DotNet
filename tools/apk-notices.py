#!/usr/bin/env python3
"""Collect Quest binary distribution notices from pinned texts and local build inputs.
No network access, no APK changes. Candidate installed runtime packs are identified
as such (not proof of linkage). The maintainer still reviews the exact APK.
"""
import argparse
import hashlib
import json
import os
from pathlib import Path, PurePosixPath
import re
import shutil
import tempfile
import zipfile

ROOT = Path(__file__).resolve().parents[1]
PROJECT = ROOT / 'samples/StereoKit.Viewer.Android'
APK = ROOT / 'dist/GaussianSplat-Viewer-v0.3.0-preview1-arm64.apk'
OUT = ROOT / 'dist/GaussianSplat-Viewer-v0.3.0-preview1-NOTICES.zip'
PINNED = {'stereokit': '0.3.11', 'zstdsharp.port': '0.9.1'}
COMMON = ('ZstdSharp.Port-0.9.1-LICENSE.txt', 'Zstandard-1.6.0-LICENSE.txt',
          'Unsafe-6.1.0-LICENSE.txt', 'Apache-2.0-LICENSE.txt')
NATIVE = ('StereoKit-0.3.11-MIT.txt', 'StereoKit-0.3.11-other.txt',
          'Basis-Zstandard-LICENSE.txt', 'CC0-1.0.txt', 'SOURCES.md')
NOTICE = re.compile(r'licen[cs]e|notice|copyright|third[ ._-]*party|copying', re.I)
RUNTIME = re.compile(r'^(?:Microsoft\.NETCore\.App\.Runtime\.(?:Mono\.)?android-arm64|Microsoft\.Android\.Runtime\..*\.android-arm64|Microsoft\.Android\.Sdk\.Linux)$', re.I)
TEXT = {'.txt', '.md', '.html', '.htm', '.nuspec', '.adoc', '.rst', '.license', '.notice', '.mit', ''}


def file_ok(path):
    return path.is_file() and path.stat().st_size > 0


def safe_rel(value):
    p = PurePosixPath(value)
    if p.is_absolute() or '..' in p.parts or '\\' in value or not p.parts:
        raise SystemExit('Unsafe package metadata path')
    return p


def notice_name(path):
    return (path.suffix.lower() in TEXT and bool(NOTICE.search(path.name))) or path.suffix.lower() == '.nuspec'


def collect(apk, assets_path, output, dotnet_root):
    if not file_ok(apk):
        raise SystemExit('Build Quest APK first (make quest-apk).')
    assets = json.loads(assets_path.read_text())
    files = {}
    digest=hashlib.sha256()
    with apk.open('rb') as stream:
        for block in iter(lambda: stream.read(1024*1024), b''): digest.update(block)
    report = ['Quest APK third-party notice bundle',
              'APK: '+apk.name, 'SHA256: '+digest.hexdigest(),
              '', 'Exact restored NuGet libraries (may include build-only packages):']
    def add(path, destination):
        if not file_ok(path): raise SystemExit(f'Missing or empty license input: {path}')
        name = str(safe_rel(destination))
        if name in files: raise SystemExit(f'Duplicate notice path: {name}')
        files[name] = path.read_bytes()
    add(ROOT/'LICENSE', 'Project/LICENSE.txt')
    for name in ('THIRD-PARTY-NOTICES.md','QUEST-PASSTHROUGH.md','SAMPLE_MODELS.md'):
        add(ROOT/'docs'/name, 'Project/'+name)
    add(ROOT/'samples/GLB/README.md','Project/GLB-SOURCES.md')
    for name in COMMON: add(ROOT/'docs/UPM-NOTICES'/name,'Shared/'+name)
    for name in NATIVE:
        if not file_ok(ROOT/'docs/APK-NOTICES'/name): raise SystemExit('Missing native notice: '+name)
    for src in sorted((ROOT/'docs/APK-NOTICES').rglob('*')):
        if src.is_file():
            if src.is_symlink() or src.suffix.lower() not in TEXT: raise SystemExit('Unexpected APK notice file: '+str(src))
            add(src, 'Native/'+src.relative_to(ROOT/'docs/APK-NOTICES').as_posix())
    packages = [Path(x) for x in assets['packageFolders']]
    selected = {}
    for key, lib in sorted(assets['libraries'].items()):
        if lib['type'] != 'package': continue
        name, version = key.rsplit('/', 1)
        if name.lower() in PINNED:
            if version != PINNED[name.lower()]: raise SystemExit('Unreviewed APK dependency version: '+key)
            selected[name.lower()] = version
        rel = safe_rel(lib['path'])
        directory = next((p/rel for p in packages if (p/rel).is_dir()), None)
        if directory is None: raise SystemExit('Restored package missing: '+key)
        count = 0
        for entry in lib.get('files', []):
            p = safe_rel(entry)
            if notice_name(p):
                add(directory/p, 'NuGet/'+key+'/'+str(p)); count += 1
        report.append(f'- {key}: {count} notice/metadata file(s)')
    if selected != PINNED: raise SystemExit('Missing reviewed StereoKit/ZstdSharp package in APK assets')
    # Runtime packs can be restored as NuGet downloadDependencies or installed
    # with the Android workload. Do not label every installed version as linked.
    report += ['', 'Local runtime pack candidates (verify actual selected versions):']
    candidates = set()
    for root in [dotnet_root/'packs', *packages]:
        if root.is_dir():
            for pack in root.iterdir():
                if pack.is_dir() and RUNTIME.fullmatch(pack.name):
                    for version in pack.iterdir():
                        if version.is_dir(): candidates.add((pack.name.lower(), version.name, version))
    requested = {}
    for framework in assets.get('project', {}).get('frameworks', {}).values():
        for dep in framework.get('downloadDependencies', []):
            if RUNTIME.fullmatch(dep.get('name','')):
                requested[dep['name'].lower()] = dep.get('version','?')
    for name, version in sorted(requested.items()): report.append(f'  Restore requested: {name} {version}')
    seen = set(); runtime_text = False
    for name, version, directory in sorted(candidates):
        key = (name, version)
        if key in seen: continue
        seen.add(key); count = 0
        for src in sorted(directory.rglob('*')):
            if file_ok(src) and notice_name(src) and src.suffix.lower() != '.nuspec':
                add(src, f'Runtime-candidates/{name}/{version}/'+src.relative_to(directory).as_posix()); count += 1
                if 'runtime.' in name: runtime_text = True
        report.append(f'- {name}/{version}: {count} notice file(s)')
    for name in ('LICENSE.txt','LICENSE.TXT','ThirdPartyNotices.txt','THIRD-PARTY-NOTICES.TXT','THIRD-PARTY-NOTICES.txt'):
        src=dotnet_root/name
        if file_ok(src): add(src,'SDK-root/'+name)
    if not runtime_text:
        report += ['', 'WARNING: Runtime-pack license text not found automatically. Obtain the exact .NET/Android runtime license and third-party notices, add under docs/APK-NOTICES, and rerun prepare before attesting license review.']
    report += ['', 'Review actual native binaries, runtime packs, NDK/other linked code, and asset rights. This inventory is not a complete SBOM or legal certification.']
    with zipfile.ZipFile(apk) as z:
        report += ['', 'APK entries (verify native and managed dependencies):'] + sorted(z.namelist())
    files['REVIEW.txt'] = ('\n'.join(report)+'\n').encode()
    output.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=output.parent, prefix='apk-notices-') as tmp:
        path=Path(tmp)/'notices.zip'
        with zipfile.ZipFile(path, 'w', compression=zipfile.ZIP_DEFLATED) as z:
            for name, data in sorted(files.items()):
                info=zipfile.ZipInfo(name); info.compress_type=zipfile.ZIP_DEFLATED; info.external_attr=0o644<<16
                z.writestr(info,data)
        os.replace(path,output)
    if not runtime_text:
        print('WARNING: local runtime notices need manual review; see REVIEW.txt in bundle.')
    print('APK notices: '+str(output))


def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('--apk', type=Path, default=APK)
    p.add_argument('--assets', type=Path, default=PROJECT/'obj/project.assets.json')
    p.add_argument('--output', type=Path, default=OUT)
    p.add_argument('--dotnet-root', type=Path)
    a=p.parse_args()
    dotnet=shutil.which(os.environ.get('DOTNET','dotnet')) or str(Path.home()/'.dotnet/dotnet')
    collect(a.apk,a.assets,a.output,a.dotnet_root or Path(dotnet).resolve().parent)

if __name__ == '__main__': main()
