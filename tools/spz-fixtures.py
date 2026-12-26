#!/usr/bin/env python3
"""Independent synthetic SPZ v4 test vectors; zstd CLI, no C# encoder.
Optional official oracle: import the pinned Niantic Python binding and decode to RDF.
"""
import argparse
import math
from pathlib import Path
import struct
import subprocess


def compress(data):
    return subprocess.run(['zstd', '-q', '-3', '-c'], input=data, stdout=subprocess.PIPE, check=True).stdout


def spz(streams, count, degree, flags=0, fractional=12):
    frames = [compress(x) for x in streams]
    header = struct.pack('<III4BI12x', 0x5053474e, 4, count, degree, fractional, flags, len(frames), 32)
    toc = b''.join(struct.pack('<QQ', len(f), len(x)) for f, x in zip(frames, streams))
    return header + toc + b''.join(frames)


def covariance(q, scales):
    x, y, z, w = q
    r = [[1-2*(y*y+z*z), 2*(x*y-z*w), 2*(x*z+y*w)],
         [2*(x*y+z*w), 1-2*(x*x+z*z), 2*(y*z-x*w)],
         [2*(x*z-y*w), 2*(y*z+x*w), 1-2*(x*x+y*y)]]
    return [sum(r[i][k]*r[j][k]*scales[k]**2 for k in range(3)) for i,j in ((0,0),(0,1),(0,2),(1,1),(1,2),(2,2))]


def rgb(dc):
    return max(0., min(1., .5 + .28209479177387814 * dc))


def ref_write(path, count, rows):
    with path.open('wb') as f:
        f.write(struct.pack('<II', count, len(rows)))
        for row in rows:
            f.write(struct.pack('<13f', *row))


def make(out):
    out.mkdir(parents=True, exist_ok=True)
    positions = [(4096,-8192,12288),(-8388608,8388607,-1),(73,100,-999),(-100,-200,-300),(1,2,3)]
    alphas = [255,1,128,0,240]
    colors = [(0,128,255),(100,140,170),(127,128,129),(70,80,90),(255,0,145)]
    scales = [(144,160,176),(96,112,128),(112,120,124),(140,150,160),(128,144,160)]
    # Omitted component indices 0,1,2,3, with signed components in increasing index order.
    rotations = [(3,[0,0,0]),(0,[100,-70,160]),(1,[-110,140,50]),(2,[20,30,-40]),(2,[80,-170,200])]
    rot = []
    rows = []
    for p,a,c,s,(largest, codes) in zip(positions,alphas,colors,scales,rotations):
        packed = largest
        for code in codes:
            packed = (packed << 10) | abs(code) | (512 if code < 0 else 0)
        rot.append(struct.pack('<I', packed))
        q = [0.] * 4
        for index, code in zip([i for i in range(4) if i != largest], codes):
            q[index] = code / (511*math.sqrt(2))
        q[largest] = math.sqrt(1-sum(v*v for v in q))
        q[1], q[2] = -q[1], -q[2]
        if a:
            rows.append([p[0]/4096,-p[1]/4096,-p[2]/4096]+covariance(q,[math.exp(v/16-10) for v in s])+[rgb((v/255-.5)/.15) for v in c]+[a/255])
    streams = [b''.join(v.to_bytes(3,'little',signed=True) for p in positions for v in p), bytes(alphas),
               bytes(v for c in colors for v in c), bytes(v for s in scales for v in s), b''.join(rot)]
    count = len(positions)
    for degree in range(5):
        parts = streams + ([bytes((i*13+128)%256 for i in range(count*3*((degree+1)**2-1)))] if degree else [])
        data = spz(parts,count,degree, flags=degree%2)
        (out/f'sh{degree}.spz').write_bytes(data)
    ref_write(out/'expected.bin',count,rows)
    valid = (out/'sh0.spz').read_bytes()
    def mutate(name, offset, val):
        data = bytearray(valid); data[offset:offset+len(val)] = val
        (out/f'bad-{name}.spz').write_bytes(data)
    mutate('magic',0,b'BAD!')
    mutate('version',4,struct.pack('<I',5))
    mutate('count',8,struct.pack('<I',2097153))
    mutate('degree',12,b'\x05')
    mutate('fraction',13,b'\x1f')
    mutate('extensions',14,b'\x02')
    mutate('streams',15,b'\x06')
    mutate('toc',16,struct.pack('<I',0xffffffff))
    mutate('size',40,struct.pack('<Q',0xffffffffffffffff))
    mutate('compressed',32,struct.pack('<Q',0xffffffffffffffff))
    mutate('zstdmagic',112,b'BAD!')
    mutate('checksum', len(valid)-1, bytes([valid[-1]^128]))
    (out/'bad-truncated.spz').write_bytes(valid[:-1])
    (out/'bad-trailing.spz').write_bytes(valid+b'x')
    badrot = streams[:4]+[struct.pack('<I',0x3fffffff)+streams[4][4:]]
    (out/'bad-rotation.spz').write_bytes(spz(badrot,count,0))
    (out/'bad-alpha.spz').write_bytes(spz([streams[0], bytes(count)]+streams[2:],count,0))
    # Concatenated ordinary frame in first TOC entry must not be silently accepted.
    data = bytearray(valid); clen = struct.unpack_from('<Q',data,32)[0]; extra = compress(b'')
    struct.pack_into('<Q',data,32,clen+len(extra)); data[112+clen:112+clen] = extra
    (out/'bad-concatenated.spz').write_bytes(data)
    # A frame whose content-size field disagrees with the required output.
    data = bytearray(spz([streams[0]+b'x']+streams[1:],count,0))
    struct.pack_into('<Q',data,40,len(streams[0]))
    (out/'bad-output-length.spz').write_bytes(data)
    # Non-single-segment header with enormous requested window (not decompressed).
    data = bytearray(valid); data[116] = 0; data[117] = 0xff
    (out/'bad-window.spz').write_bytes(data)
    print(f'Generated {len(list(out.glob("*.spz")))} SPZ fixtures in {out}')


def official(path, expected, from_ply=None):
    import numpy as np
    import spz
    opts = spz.UnpackOptions(); opts.to_coord = spz.CoordinateSystem.RDF
    if from_ply is not None:
        cloud = spz.load_splat_from_ply(str(from_ply), opts)
        pack = spz.PackOptions(); pack.from_coord = spz.CoordinateSystem.RDF; pack.version = 4
        if not spz.save_spz(cloud,pack,str(path)):
            raise RuntimeError('Official SPZ encode failed')
    cloud = spz.load_spz(str(path),opts)
    n = int(cloud.num_points)
    if n <= 0: raise RuntimeError('Official SPZ decode failed')
    p = np.asarray(cloud.positions).reshape(n,3)
    q = np.asarray(cloud.rotations).reshape(n,4)
    scale = np.asarray(cloud.scales).reshape(n,3)
    colors = np.asarray(cloud.colors).reshape(n,3)
    a = np.asarray(cloud.alphas).reshape(n)
    alpha = np.exp(-np.logaddexp(0.,-a.astype(np.float64)))
    keep = alpha >= .5/255
    kept = int(keep.sum())
    with expected.open('wb') as f:
        f.write(struct.pack('<II', n, kept))
        # Chunked covariance oracle avoids a Python list of millions of objects.
        for start in range(0,n,65536):
            end = min(start+65536,n)
            selected = keep[start:end]
            r = q[start:end][selected].astype(np.float64)
            r /= np.linalg.norm(r,axis=1)[:,None]
            x,y,z,w = r.T
            sigma = np.exp(scale[start:end][selected].astype(np.float64))
            matrix = np.stack([1-2*(y*y+z*z),2*(x*y-z*w),2*(x*z+y*w),
                               2*(x*y+z*w),1-2*(x*x+z*z),2*(y*z-x*w),
                               2*(x*z-y*w),2*(y*z+x*w),1-2*(x*x+y*y)],axis=1).reshape(-1,3,3)
            axes = matrix*sigma[:,None,:]
            cov = axes @ axes.transpose(0,2,1)
            c = np.clip(.5 + .28209479177387814*colors[start:end][selected],0,1)
            values = np.column_stack([p[start:end][selected],cov[:,0,0],cov[:,0,1],cov[:,0,2],
                                      cov[:,1,1],cov[:,1,2],cov[:,2,2],c,alpha[start:end][selected]])
            f.write(values.astype('<f4').tobytes())
    print(f'Official reference: {n} source / {kept} retained, {expected}')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    sub = parser.add_subparsers(dest='mode',required=True)
    p = sub.add_parser('generate'); p.add_argument('out',type=Path)
    p = sub.add_parser('official'); p.add_argument('spz',type=Path); p.add_argument('expected',type=Path); p.add_argument('--from-ply',type=Path)
    args = parser.parse_args()
    if args.mode == 'generate': make(args.out)
    else: official(args.spz,args.expected,args.from_ply)
