# SPDX-License-Identifier: LicenseRef-MITNC-1.1
# Rights-Reserved: TDM reserved under EU 2019/790 Art. 4(3), subject to LICENSE

from pathlib import Path
from PIL import Image,ImageDraw
im=Image.new('RGBA',(512,512))
d=ImageDraw.Draw(im)
d.rounded_rectangle((8,8,504,504),115,'#191c36',outline='#444970',width=8)
p=[(256,58),(435,157),(435,355),(256,454),(77,355),(77,157)]
d.polygon(p,fill='#6663ce')
for idx,clr in [(0,'#acabff'),(2,'#4646be'),(4,'#5a52a9')]:
    d.polygon([p[idx],p[idx+1],p[(idx+2)%6]],clr)
for pts in [p+[p[0]],[p[0],(123,320),(389,320),p[0]],[p[1],p[5],(123,320),p[3],(389,320),p[1]]]:
    d.line(pts,fill='#e2e6ff',width=14,joint='curve')
im.save(Path(__file__).resolve().parents[1]/'source/desktop/Dice.ico',sizes=[(s,s) for s in [16,24,32,48,64,128,256]])
