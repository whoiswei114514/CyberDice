# SPDX-License-Identifier: LicenseRef-MITNC-1.1
# Rights-Reserved: TDM reserved under EU 2019/790 Art. 4(3), subject to LICENSE

import sys,subprocess as sp,decimal as d,json,csv,tempfile
from pathlib import Path
from collections import Counter
sys.stdout.reconfigure(encoding='utf-8')
exe=Path(__file__).resolve().parents[1]/'CyberDice.exe'
def run(*args,ok=True):
    r=sp.run([exe,*map(str,args)],capture_output=True,encoding='utf8',timeout=60)
    if ok and r.returncode: raise RuntimeError((args,r.returncode,r.stderr))
    if not ok: assert r.returncode and not r.stdout,(args,r)
    return r.stdout.strip()
def data(*args):
    return json.loads(run(*args,'--format','json'))
print(run('status'),flush=True)
for n in (2,4,6,20,24,32767,32768,2147483647):
    count=3600 if n==6 else 121
    result=[int(x) for x in data('roll',n,'-n',count)]
    assert len(result)==count and min(result)>=1 and max(result)<=n and len(set(result))>1
    print('D',n,count,(Counter(result) if n==6 else [min(result),max(result)]),flush=True)
    if n==6: assert len(set(result))==6
for lo,hi,p in [('-0.00049','0.00050',4),('17','23',2),('1.19999','1.20001',4),('1e-49','1e-48',30),('-2e28','1e29',2)]:
    nums=data('random','--min',lo,'--max',hi,'--digits',p,'-n',43)
    for text in nums:
        x=d.Decimal(text)
        assert d.Decimal(lo)<=x<=d.Decimal(hi),(text,lo,hi)
        assert not x or len(x.as_tuple().digits)==p,(text,p)
    print('precision',p,nums[:3],flush=True)
nums=data('random','--min','-1.0029','--max','.0001','--places',3,'-n',129)
assert all(d.Decimal('-1.002')<=d.Decimal(s)<=0 and d.Decimal(s).as_tuple().exponent==-3 for s in nums)
assert data('random','--min','-2.001','--max','-1.2','-n','3')==['-2']*3
assert len(bytes.fromhex(run('raw',481)))==481
for args in [('D1',),('random','--min',3,'--max',2),('random','--min','1.21','--max','1.22','--digits',2),('D20','-n',0),('random','--places',-1),('D6','--reader','NO-READER'),('random','--places',1,'--digits',2),('random','--max','NaN')]:
    run(*args,ok=False)
with tempfile.TemporaryDirectory() as folder:
    path=Path(folder)/'batch.csv'
    run('D12','-n',499,'--out',path)
    with path.open(encoding='utf8') as f:
        rows=list(csv.DictReader(f))
    assert len(rows)==499 and all(int(r['index'])==i+1 and 1<=int(r['value'])<=12 for i,r in enumerate(rows))
    run('D20','--out',path,ok=False)
print('PASS: bounds, precision, rejection, multi-APDU, length, error exit codes, CSV format and file protection')
