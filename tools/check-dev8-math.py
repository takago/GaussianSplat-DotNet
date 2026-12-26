#!/usr/bin/env python3
"""Independent CPU Jacobian math check, not a C# or performance test."""
import numpy as np

rng = np.random.default_rng(81708)
n = 50000
# Quantize source/camera data as in C#; do projection in double precision.
q, _ = np.linalg.qr(rng.normal(size=(n, 3, 3)))
q = q.astype(np.float32).astype(np.float64)
a, _ = np.linalg.qr(rng.normal(size=(n, 3, 3)))
a = (a * np.exp(rng.uniform(-8, 2, (n, 1, 3)))).astype(np.float32).astype(np.float64)
r, d, f = (q[:, :, i] for i in range(3))
rx, ry = rng.uniform(-2, 2, (2, n))
depth = rng.uniform(.2, 200, n)
fx, fy = 510/depth, 465/depth
az = np.einsum('ni,nij->nj', f, a)
u = (np.einsum('ni,nij->nj', r, a)-rx[:, None]*az)*fx[:, None]
v = (np.einsum('ni,nij->nj', d, a)-ry[:, None]*az)*fy[:, None]
old = np.stack((u, v), axis=1)
j = np.stack(((r-rx[:, None]*f)*fx[:, None], (d-ry[:, None]*f)*fy[:, None]), axis=1)
new = j @ a
np.testing.assert_allclose(old, new, rtol=2e-10, atol=1e-11)
co = old @ old.transpose(0, 2, 1)
cn = new @ new.transpose(0, 2, 1)
np.testing.assert_allclose(co, cn, rtol=2e-10, atol=1e-9)
cap = 96.0**2
assert np.array_equal(np.linalg.eigvalsh(co)[:, 1] <= cap, np.linalg.eigvalsh(cn)[:, 1] <= cap)
# Determinant may lose relative accuracy for highly anisotropic ellipses;
# normalize by xx*yy, the scale of the subtraction, instead of the tiny result.
do = co[:, 0, 0]*co[:, 1, 1]-co[:, 0, 1]**2
dn = cn[:, 0, 0]*cn[:, 1, 1]-cn[:, 0, 1]**2
err = np.max(np.abs(do-dn)/np.maximum(co[:, 0, 0]*co[:, 1, 1], 1e-300))
assert err < 1e-10, err
print(f'PASS: {n} rotated/anisotropic CPU Jacobian cases; guard parity; max scaled determinant error={err:.3g} (NumPy only)')
