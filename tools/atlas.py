# SPDX-License-Identifier: LicenseRef-MITNC-1.1
# Rights-Reserved: TDM reserved under EU 2019/790 Art. 4(3), subject to LICENSE

"""Flat, common-scale view of the actual D100 polygons."""
from pathlib import Path
from collections import Counter
from struct import unpack_from
import numpy as np
from PIL import Image, ImageDraw, ImageFont

out = Path(__file__).resolve().parents[1]
data = (out/"source/desktop/Voronoi.bin").read_bytes()
pos = 0
for n in range(4, 101):
    size, sides, nv = unpack_from("<IHH", data, pos)
    assert n == sides
    if n == 100:
        break
    pos += size+4
pos += 8
vertices = np.frombuffer(data, dtype="<f8", offset=pos, count=nv*3).reshape(nv,3)
pos += nv*24
def unit(v):
    return v/np.linalg.norm(v)

flat, normals, areas = [], [], []
for _ in range(sides):
    k = data[pos]
    p = vertices[np.frombuffer(data, dtype="<u2", offset=pos+1, count=k)]
    pos += 1+2*k
    tris = np.cross(p[1:-1]-p[0],p[2:]-p[0])
    w = np.linalg.norm(tris,axis=1)
    c = np.average((p[0]+p[1:-1]+p[2:])/3,weights=w,axis=0)
    normal = unit(tris.sum(axis=0))
    up = unit(p[0]-c)
    right = np.cross(up,normal)
    q = (p-c)@np.stack((right, -up),axis=1)
    x,y = q.T
    area = abs(x@np.roll(y,1)-y@np.roll(x,1))/2
    assert abs(area-w.sum()/2)<1e-12
    areas.append(area)
    normals.append(normal)
    flat.append(q)
# This die lacks an antipodal pairing: Mesh assigns labels in file order.
assert np.max(np.min(np.array(normals)@np.array(normals).T,axis=1))>=-.999999
assert Counter(map(len,flat)) == {5:12,6:88}
assert max(areas)/min(areas)-1 < 1e-12

ss = 3
canvas = Image.new("RGB",(1440*ss,1620*ss),"#101325")
draw = ImageDraw.Draw(canvas)
fonts = Path("C:/Windows/Fonts")
def text(x,y,msg,size,color,font="msyh.ttc",anchor="lm"):
    f = ImageFont.truetype(str(fonts/font),size*ss)
    draw.text((x*ss,y*ss),msg,fill=color,font=f,anchor=anchor)

text(72,74,"D100",56,"#F7F7FF","segoeuib.ttf")
text(249,76,"等面积泰森多面体",38,"#E8E9FF","msyhbd.ttc")
text(1366,73,"CyberDice    /    J3R180",24,"#A6ABD1","segoeui.ttf","rm")
text(74,145,"每个面单独正视，所有面使用同一比例。",25,"#B9C1E3")
for x,stroke,msg in [(951,"#7FE7D6","五边形 × 12"), (1172,"#B2ADFF","六边形 × 88")]:
    draw.ellipse(((x-8)*ss,137*ss,(x+8)*ss,153*ss),fill=stroke)
    text(x+22,145,msg,24,stroke)
draw.line((74*ss,192*ss,1366*ss,192*ss),fill="#333855",width=ss)
scale = 57/max(np.linalg.norm(p,axis=1).max() for p in flat)
for i,p in enumerate(flat):
    cx,cy = 135+130*(i%10), 278+130*(i//10)
    fill,edge = ("#17525D","#7FE7D6") if len(p)==5 else ("#38397D","#B2ADFF")
    xy = [tuple(v) for v in np.rint(((cx,cy)+p*scale)*ss).astype(int)]
    draw.polygon(xy,fill=fill)
    draw.line(xy+xy[:1],fill=edge,width=2*ss,joint="curve")
    text(cx,cy-1,str(i+1),27,"#FAFAFF","seguisb.ttf","mm")
draw.line((74*ss,1543*ss,1366*ss,1543*ss),fill="#333855",width=ss)
text(74,1581,"每面占总表面积的 1%",23,"#BBBFE3")
text(1366,1581,"编号与骰面对应  ·  按编号排列",22,"#A6ABD1",anchor="rm")
canvas.resize((1440,1620),Image.Resampling.LANCZOS).save(out/"D100-faces.png")
print("Verified D100 plane areas and labels; common scale:",scale)
