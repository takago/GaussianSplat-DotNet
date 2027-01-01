#!/usr/bin/env python3
"""Check the supplied Sony SDK API surface without extracting or redistributing SDK files.
This is a source compatibility check only, not a C# compiler or hardware test.
"""
import argparse
import re
import tarfile

p = argparse.ArgumentParser(description=__doc__)
p.add_argument('unitypackage')
args = p.parse_args()
with tarfile.open(args.unitypackage, 'r:gz') as archive:
    files = {}
    for member in archive.getmembers():
        if not member.isfile() or not member.name.endswith('/pathname'):
            continue
        name = archive.extractfile(member).read(4096).decode('utf-8').strip()
        if name.endswith(('/Runtime/SRDManager.cs', '/Runtime/Utils/SRDHelper.cs', '/Runtime/SRDEyeViewRenderer.cs')):
            asset = archive.getmember(member.name.rsplit('/', 1)[0] + '/asset')
            assert asset.isfile() and asset.size < 2_000_000
            files[name.rsplit('/', 1)[-1]] = archive.extractfile(asset).read().decode('utf-8-sig')
    assert set(files) == {'SRDManager.cs', 'SRDHelper.cs', 'SRDEyeViewRenderer.cs'}, 'Missing SDK public sources'
manager = files['SRDManager.cs']
assert re.search(r'namespace\s+SRD\.Core', manager) and re.search(r'public\s+class\s+SRDManager\s*:\s*MonoBehaviour', manager)
assert re.search(r'public\s+Utils\.DisplayEdges\s+DisplayEdges\s*\{', manager)
helper = files['SRDHelper.cs']
for edge in ('LeftUp', 'LeftBottom', 'RightUp', 'RightBottom'):
    assert re.search(r'public\s+Transform\s+' + edge + r'\s*\{', helper), edge
assert 'RenderPipelineManager.beginCameraRendering' in files['SRDEyeViewRenderer.cs']
print('PASS: SRDManager and four DisplayEdges Transform properties; URP camera callback found. No SDK extraction, compile or hardware test.')
