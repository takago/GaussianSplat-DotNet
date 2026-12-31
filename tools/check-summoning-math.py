#!/usr/bin/env python3
"""CPU numerical oracle for the footprint clipping formula, not a GPU test."""
import numpy as np
rng=np.random.default_rng(211)
worst=0.0
for _ in range(5000):
    j=rng.normal(size=(2,3)); d=rng.normal(size=3)
    c=j@j.T
    if np.linalg.cond(c)>1e5: continue
    l=np.linalg.cholesky(c); q=j@d
    k0=q[0]/l[0,0]; k1=(q[1]-l[1,0]*k0)/l[1,1]
    g=rng.normal(size=2); offset=l@g
    expected=d@np.linalg.pinv(j)@offset
    actual=k0*g[0]+k1*g[1]
    worst=max(worst,abs(expected-actual))
    assert np.isclose(expected,actual,atol=1e-9,rtol=1e-9)
    # Within a 3-sigma ellipse, conditional-mean distance cannot exceed
    # the full 3-sigma extent along the plane normal.
    assert np.linalg.norm([k0,k1])<=np.linalg.norm(d)+1e-9
print(f'PASS: projected Gaussian plane oracle (5000 random cases; max error {worst:.3g})')
