#!/usr/bin/env python3
"""Independent arithmetic smoke test, not a Unity/HLSL execution test."""
import numpy as np
rng=np.random.default_rng(42)
reflect=np.diag([1.,1.,-1.,1.])
for _ in range(2000):
    node=np.eye(4);node[:3,:3]=rng.normal(size=(3,3));node[3,:3]=rng.normal(size=3)
    host=np.eye(4);host[:3,:3]=rng.normal(size=(3,3));host[:3,3]=rng.normal(size=3)
    p=np.r_[rng.normal(size=3),1.]; a=np.r_[rng.normal(size=3),0.]
    # CPU row convention vs shader: node rows, Z reflection, Unity column host.
    for v in (p,a):
        np.testing.assert_allclose(v @ node @ reflect @ host.T, host @ reflect @ node.T @ v,rtol=1e-12,atol=1e-12)
    # Derivative of perspective divide vs central finite difference.
    clip=np.r_[rng.normal(size=3),rng.uniform(.5,5)]
    axes=rng.normal(size=(3,4))*.1
    j=np.array([(d[:2]-(clip[:2]/clip[3])*d[3])/clip[3] for d in axes]).T
    eps=1e-5
    def ndc(c): return c[:2]/c[3]
    fd=np.array([(ndc(clip+eps*d)-ndc(clip-eps*d))/(2*eps) for d in axes]).T
    np.testing.assert_allclose(j,fd,rtol=1e-6,atol=1e-8)
    cov=j@j.T
    l=np.linalg.cholesky(cov)
    np.testing.assert_allclose(l@l.T,cov,rtol=1e-12,atol=1e-12)
print('PASS: 2000 row/column, reflected-axis, Jacobian and covariance cases (NumPy math only)')
