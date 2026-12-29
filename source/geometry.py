# SPDX-License-Identifier: LicenseRef-MITNC-1.1
# Rights-Reserved: TDM reserved under EU 2019/790 Art. 4(3), subject to LICENSE

"""Rebuild the optional mesh catalogue (Python + NumPy + SciPy)."""
import itertools as it
from pathlib import Path
import numpy as np
from scipy.spatial import ConvexHull

def norm(a):
    return np.linalg.norm(a,axis=-1,keepdims=True)

def hull(points):
    p=np.array(points,float)
    h=ConvexHull(p)
    assert len(h.vertices)==len(p)
    faces=[]
    seen=set()
    for plane in h.equations:
        n=plane[:3]
        idx=np.where(np.abs(p@n+plane[3])<1e-6)[0]
        if tuple(idx) in seen: continue
        seen.add(tuple(idx))
        q=p[idx]-p[idx].mean(axis=0)
        u=q[0]/norm(q[0])
        angles=np.arctan2(q@np.cross(n,u),q@u)
        faces.append(idx[np.argsort(angles)])
    return faces

def polar(p):
    return np.array([np.linalg.lstsq(p[f],np.ones(len(f)),rcond=None)[0] for f in hull(p)])

def edges(p):
    return sorted({tuple(sorted((x,y))) for f in hull(p) for x,y in zip(f,np.roll(f,1))})

def cut(p,r):
    e=edges(p)
    if r==.5: return np.array([(p[x]+p[y])/2 for x,y in e])
    return np.array([p[x]*(1-r)+p[y]*r for a,b in e for x,y in ((a,b),(b,a))])

def orbit(xyz,td=False):
    return np.array(sorted({tuple(a*b for a,b in zip(perm,signs))
        for perm in it.permutations(xyz) for signs in it.product([-1,1],repeat=3)
        if not td or np.prod(signs)==1}),float)

catalogue=[]
def add(n,name,pts):
    p=pts/norm(pts).max()
    faces=hull(p)
    assert len(faces)==n, (name,len(faces))
    assert len(p)+n==len(edges(p))+2
    assert all(np.dot(np.cross(p[f[1]]-p[f[0]],p[f[2]]-p[f[1]]),p[f[0]])>0 for f in faces)
    catalogue.append('|'.join([name,';'.join(','.join('%.17g'%v for v in pt) for pt in p),
                               ';'.join(','.join(map(str,f)) for f in faces)]))

cube=orbit([1,1,1])
tet=orbit([1,1,1],True)
octa=polar(cube)
phi=(1+np.sqrt(5))/2
ico=np.array([np.roll([0,x,y*phi],k) for x,y in it.product([-1,1],repeat=2) for k in range(3)])
dod=polar(ico)
co=cut(cube,.5)
io=cut(ico,.5)
add(4,'正四面体',tet)
add(6,'正六面体',cube)
add(8,'正八面体',octa)
add(8,'截角四面体',cut(tet,1/3))
add(10,'五角偏方体',polar(np.array([(np.cos(t*np.pi/5),np.sin(t*np.pi/5),(-1)**t*.44) for t in range(10)])))
add(12,'正十二面体',dod)
add(12,'菱形十二面体',polar(co))
add(12,'三四面体',polar(cut(tet,1/3)))
add(14,'截半立方体',co)
add(14,'截角八面体',cut(octa,1/3))
add(14,'截角立方体',cut(cube,1/(2+np.sqrt(2))))
add(20,'正二十面体',ico)
add(24,'六四面体',polar(orbit([1,.55,.16],True)))
add(24,'三八面体',polar(cut(cube,1/(2+np.sqrt(2)))))
add(24,'四六面体',polar(cut(octa,1/3)))
add(24,'偏方二十四面体',polar(orbit([1,1,1+np.sqrt(2)])))
add(26,'小斜方截半立方体',orbit([1,1,1+np.sqrt(2)]))
add(26,'大斜方截半立方体',orbit([1,1+np.sqrt(2),1+2*np.sqrt(2)]))
add(30,'菱形三十面体',polar(io))
add(32,'截半二十面体',io)
add(32,'截角二十面体',cut(ico,1/3))
add(32,'截角十二面体',cut(dod,1/(2+phi)))
add(48,'六八面体',polar(orbit([1,1+np.sqrt(2),1+2*np.sqrt(2)])))
add(60,'五角化十二面体',polar(cut(ico,1/3)))
add(60,'三角化二十面体',polar(cut(dod,1/(2+phi))))
flags=[]
for f in hull(ico):
    for x,y in zip(f,np.roll(f,1)):
        for vertex in [x,y]:
            flags.append(sum(v/norm(v) for v in (ico[vertex],ico[x]+ico[y],ico[f].sum(axis=0))))
add(62,'全截角二十面体',np.array(flags))
add(120,'六角化二十面体',polar(np.array(flags)))
Path(__file__).with_name('desktop').joinpath('Shapes.txt').write_text('\n'.join(catalogue),encoding='utf8')
print('Verified convex meshes:',len(catalogue))
