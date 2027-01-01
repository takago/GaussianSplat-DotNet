#!/usr/bin/env python3
"""Derive a coplanar summoning effect from the bundled original GLB."""
import json
import struct
from pathlib import Path

root = Path(__file__).resolve().parent
source = (root / 'magic-circle.glb').read_bytes()
magic, version, length, size, kind = struct.unpack_from('<4sIII4s', source)
assert (magic, version, length, kind) == (b'glTF', 2, len(source), b'JSON')
doc = json.loads(source[20:20+size])
raw = bytearray(source[28+size:])
for mesh in doc['meshes']:
    for primitive in mesh['primitives']:
        a = doc['accessors'][primitive['attributes']['POSITION']]
        v = doc['bufferViews'][a['bufferView']]
        assert a['type'] == 'VEC3' and a['componentType'] == 5126 and not a.get('byteOffset') and not v.get('byteStride')
        offset = v['byteOffset']
        for i in range(a['count']):
            struct.pack_into('<f', raw, offset+12*i+4, 0.0)
        rows = list(struct.iter_unpack('<fff', raw[offset:offset+12*a['count']]))
        a['min'] = [min(row[i] for row in rows) for i in range(3)]
        a['max'] = [max(row[i] for row in rows) for i in range(3)]
for node in doc['nodes']:
    if 'translation' in node:
        node['translation'][1] = 0
for anim in doc['animations']:
    channels, samplers = [], []
    for channel in anim['channels']:
        if channel['target']['path'] == 'translation':
            continue
        samplers.append(anim['samplers'][channel['sampler']])
        channel['sampler'] = len(samplers)-1
        channels.append(channel)
    anim['channels'], anim['samplers'] = channels, samplers
# Retain unused accessors and all Gaussian covariance/opacity/color attributes.
encoded = json.dumps(doc, separators=(',', ':')).encode()
encoded += b' ' * (-len(encoded) % 4)
out = struct.pack('<4sII', b'glTF', 2, 28+len(encoded)+len(raw))
out += struct.pack('<I4s', len(encoded), b'JSON') + encoded
out += struct.pack('<I4s', len(raw), b'BIN\0') + raw
(root / 'summoning-circle-flat.glb').write_bytes(out)
