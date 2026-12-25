#!/usr/bin/env python3
"""Independent numeric checks of the DEV7 Jacobian, conservative cull and cost model.
Not a shader/compiler test. Uses double precision NumPy as the mathematical oracle."""
import numpy as np
rng=np.random.default_rng(707)
n=10000
world=rng.normal(size=(n,4,4));world[:, :, 3]=[0,0,0,1]
vp=rng.normal(size=(n,4,4));m=world@vp
centers=rng.normal(size=(n,4));centers[:,3]=1
clip=np.einsum('ni,nij->nj',np.einsum('ni,nij->nj',centers,world),vp)
valid=clip[:,3]>.1
world,vp,m,clip=(x[valid] for x in (world,vp,m,clip))
axes=rng.normal(size=(len(clip),3,4));axes[:,:,3]=0
old_d=(axes@world)@vp
inv=1/clip[:,3];ndc=clip[:,:2]*inv[:,None]
old=(old_d[:,:,:2]-ndc[:,None,:]*old_d[:,:,3:4])*inv[:,None,None]
j=(m[:,:3,:2]-m[:,:3,3:4]*ndc[:,None,:])*inv[:,None,None]
new=axes[:,:,:3]@j
np.testing.assert_allclose(old,new,rtol=1e-9,atol=1e-10)
# For guard-accepted covariance, each marginal extent is bounded by largest eigenvalue.
a=rng.normal(size=(n,2,3));c=a@a.transpose(0,2,1);cap=4.;radius=2.
accepted=np.linalg.eigvalsh(c)[:,1]<=cap
cx=rng.uniform(-10,20,(n,2));size=np.array([10.,8.]);margin=.15*size
extent=radius*np.sqrt(np.diagonal(c,axis1=1,axis2=2));max_extent=radius*np.sqrt(cap)+1e-6
visible=np.all((cx+extent>-margin)&(cx-extent<size+margin),axis=1)
early=np.any((cx+max_extent<-margin)|(cx-max_extent>size+margin),axis=1)
assert not np.any(accepted&visible&early)
# Cost example mirrors the C# smoke test.
root=np.array([625.,25.]);alpha=np.array([.1,1.]);score=alpha*root
cost=score/(1+4*radius**2*root/(.0005*640*480))
assert np.argmax(score)==0 and np.argmax(cost)==1
print(f'PASS: {len(clip)} Jacobian cases, {n} covariance/cull cases, cost ranking (NumPy math only)')
