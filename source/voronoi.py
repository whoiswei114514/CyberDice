# SPDX-License-Identifier: LicenseRef-MITNC-1.1
# Rights-Reserved: TDM reserved under EU 2019/790 Art. 4(3), subject to LICENSE

"""Bake the actual planar facets of equal-area spherical Voronoi dice.

Regenerate with Python 3 + NumPy + SciPy. No solver is needed on the PC
running the dice. Coordinates are packed as binary64, not rounded text.
"""
import os
os.environ['OPENBLAS_NUM_THREADS']='1'
os.environ['MKL_NUM_THREADS']='1'
from pathlib import Path
from collections import Counter
import struct
import itertools
import numpy as np
from scipy.spatial import ConvexHull, cKDTree
from scipy.optimize import minimize


def unit(v):
    return v / np.linalg.norm(v, axis=-1, keepdims=True)


def balance(p):
    """Equal areas on a closed surface require that the unit normals sum to zero."""
    for _ in range(12):
        residual = p.sum(axis=0)
        if np.linalg.norm(residual) < 2e-14:
            break
        step = np.linalg.solve(len(p)*np.eye(3)-p.T@p, residual)
        p = unit(p-step)
    assert np.linalg.norm(p.sum(axis=0)) < 1e-12
    return p


def dual(p, h):
    """Polar hull: vertex xyz for each triangle; two endpoints per cell edge."""
    hull = ConvexHull(p/h[:,None])
    eq = hull.equations
    xyz = -eq[:,:3]/eq[:,3:]
    a, k = np.where(hull.neighbors > np.arange(len(xyz))[:,None])
    b = hull.neighbors[a,k]
    i = hull.simplices[a,(k+1)%3]
    j = hull.simplices[a,(k+2)%3]
    # The segment a -> b is counterclockwise when viewed from exterior site i.
    swap = (np.cross(xyz[a], xyz[b]) * p[i]).sum(axis=1)<0
    a[swap], b[swap] = b[swap], a[swap]
    return xyz, i, j, a, b


def sites(n,phase=0):
    """Space sites using repulsion, then Lloyd relaxation on spherical polygons."""
    if n in (4, 6, 8, 12, 20):
        cube = np.array(list(itertools.product((-1.,1.),repeat=3)))
        if n==4: return unit(cube[cube.prod(axis=1)>0])
        if n==6: return np.vstack((np.eye(3),-np.eye(3)))
        if n==8: return unit(cube)
        phi=(1+np.sqrt(5))/2
        ico=np.array([np.roll([0,x,y*phi],k) for x,y in itertools.product([-1,1],repeat=2) for k in range(3)])
        if n==12: return unit(ico)
        return ConvexHull(ico).equations[:,:3]
    if n==24:
        # Chiral octahedral orbit: 24 congruent pentagonal Voronoi cells.
        t=1.839286755214161
        group=[]
        for perm in itertools.permutations(range(3)):
            parity=np.linalg.det(np.eye(3)[list(perm)])
            for sign in itertools.product((-1,1),repeat=3):
                if np.prod(sign)==parity:
                    group.append(np.array([1,t,1/t])[list(perm)]*sign)
        return unit(np.array(group))
    paired = n%2==0 and phase%2==0
    k = n//2 if paired else n
    t = np.arange(k)*np.pi*(3-np.sqrt(5))
    z = 1-(2*np.arange(k)+1)/n
    r = np.sqrt(1-z*z)
    seed = np.c_[np.cos(t)*r, np.sin(t)*r, z]
    if phase>=2:
        jitter=np.sin((1+np.arange(3*k).reshape(-1,3))*(phase+1)*15.671)
        seed=unit(seed+jitter*(.85/np.sqrt(n)))

    def cost(x):
        v = x.reshape(-1,3)
        p = unit(v)
        if paired: p = np.vstack((p,-p))
        # Riesz energy, with analytic derivative in the tangent space.
        d = 2-2*p@p.T
        np.fill_diagonal(d,np.inf)
        inv = 1/d
        g = 2*(inv*inv)@p
        if paired: g = g[:k]-g[k:]
        u = p[:k]
        g = (g-u*(u*g).sum(axis=1,keepdims=True))/np.linalg.norm(v,axis=1,keepdims=True)
        return inv.sum()/2, g.ravel()

    iters=175 if phase<8 else 9
    fit = minimize(cost,seed.ravel(),jac=True,method="L-BFGS-B",options={"ftol":1e-13,"maxiter":iters})
    p = unit(fit.x.reshape(-1,3))
    if paired: p = np.vstack((p,-p))
    for _ in range(75 if 5<=phase<8 else 16):
        x,i,j,a,b = dual(p,np.ones(n))
        x = unit(x)
        cross = np.cross(x[a],x[b])
        length = np.linalg.norm(cross,axis=1)
        arc = np.arctan2(length,(x[a]*x[b]).sum(axis=1))
        moment = cross*(arc/np.maximum(length,1e-16))[:,None]
        c = np.zeros_like(p)
        np.add.at(c,i,moment)
        np.add.at(c,j,-moment)
        if paired:
            half = unit(c[:k]-c[k:])
            p = np.vstack((half,-half))
        else:
            p = unit(c)
    return balance(p)


def equalize(p):
    """Newton iterations on support distances, using true 3D polygon areas."""
    n=len(p)
    h=np.ones(n)
    for step in range(14):
        x,i,j,a,b = dual(p,h)
        cr = np.cross(x[a],x[b])/2
        area = np.bincount(i,(p[i]*cr).sum(axis=1),minlength=n)
        area -= np.bincount(j,(p[j]*cr).sum(axis=1),minlength=n)
        if step==0: target=area.mean()
        if np.max(abs(area/target-1)) < 5e-13: return x,i,j,a,b
        # Sliding a neighbor by dh moves the common edge by dh/sin(theta).
        cos = (p[i]*p[j]).sum(axis=1)
        w = np.linalg.norm(x[a]-x[b],axis=1)/np.sqrt(1-cos*cos)
        jac = np.zeros((n,n))
        jac[i,j] = jac[j,i] = w
        np.add.at(jac,(i,i),-w*cos)
        np.add.at(jac,(j,j),-w*cos)
        # Fix the three translational null modes without pinning any side.
        h += np.linalg.solve(jac-p@p.T/n,target-area)
        assert min(h)>0
    raise ArithmeticError("area iteration did not converge: D"+str(n))


def mesh(n,phase=0):
    p=sites(n,phase)
    x,i,j,a,b=equalize(p)
    # Coalesce coincident Voronoi vertices where >3 planes meet.
    ids=np.arange(len(x))
    for s,t in cKDTree(x).query_pairs(1e-9):
        ids[ids==ids[t]]=ids[s]
    used, remap=np.unique(ids,return_inverse=True)
    x=x[used]
    x/=np.linalg.norm(x,axis=1).max()
    adj=[set() for _ in p]
    for u,v,r,s in zip(i,j,remap[a],remap[b]):
        adj[u].update((r,s))
        adj[v].update((r,s))
    faces=[]
    for normal,cell in zip(p,adj):
        f=np.array(sorted(cell))
        q=x[f]-x[f].mean(axis=0)
        angle=np.arctan2(q@np.cross(normal,q[0]),q@q[0])
        faces.append(f[np.argsort(angle)])
    return x,faces


def verify(x,faces):
    """Check the actual mesh, independently of solver data and target areas."""
    areas=[]
    edges=Counter()
    for f in faces:
        poly=x[f]
        assert len(f)>=3
        edges.update(zip(f,np.roll(f,-1)))
        triangles=np.cross(poly[1:-1]-poly[0],poly[2:]-poly[0])
        normal=unit(triangles.sum(axis=0))
        assert np.min(triangles@normal)>0
        support=poly@normal
        assert np.ptp(support)<1e-10
        assert support[0]>0 and (x@normal).max()<=support[0]+1e-10
        areas.append(np.linalg.norm(triangles,axis=1).sum()*.5)
    assert all(count==1 and edges[b,a]==1 for (a,b),count in edges.items())
    assert len(x)+len(faces)==len(edges)//2+2
    err = max(abs(np.array(areas)/np.mean(areas)-1))
    assert err<1e-9, (len(faces),err)
    return err


def choose(n):
    """Prefer compact cells with a well resolved edge network."""
    best=None
    phases = [1,0,3,2,5,7] if n%2==0 else [1,3,2,5,7]
    phases.extend((9,11,13,15,17))
    for phase in phases:
        if phase>=8 and best[0]>-.09: break
        x,faces=mesh(n,phase)
        a=np.concatenate(faces)
        b=np.concatenate([np.roll(f,1) for f in faces])
        lengths=np.linalg.norm(x[a]-x[b],axis=1)
        lengths/=lengths.mean()
        shortest=lengths.min()
        score=min(.55,shortest)-lengths.std()-.5*(1-np.linalg.norm(x,axis=1).min())
        if best is None or score>best[0]:
            best=(score,x,faces)
        if shortest>.30 and lengths.std()<.275: break
    return best[1:]


def bake(n):
    x,faces=choose(n)
    err=verify(x,faces)
    block = struct.pack('<HH',n,len(x)) + x.astype('<f8').tobytes()
    for f in faces:
        block+=struct.pack('<B',len(f))+f.astype('<u2').tobytes()
    return block,err


if __name__=='__main__':
    from concurrent.futures import ProcessPoolExecutor
    with ProcessPoolExecutor(max_workers=min(6,os.cpu_count() or 1)) as workers:
        results=list(workers.map(bake,range(4,257)))
    peak=max(e for data,e in results)
    out=Path(__file__).with_name('desktop')/'Voronoi.bin'
    out.write_bytes(b''.join(struct.pack('<I',len(data))+data for data,e in results))
    print('Verified',len(results),'convex Voronoi dice, worst relative face area error',peak)
