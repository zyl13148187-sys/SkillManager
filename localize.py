from pathlib import Path
import sys,json,time,re,os
sys.path.insert(0,'checks/py')
import ctranslate2 as ct, sentencepiece as spm
root=Path("checks/zh")
model=ct.Translator(str(root),device="cpu",compute_type="int8",inter_threads=3,intra_threads=3)
sp=spm.SentencePieceProcessor(model_file=str(root/'sentencepiece.model'))
a=json.loads(Path('checks/index.json').read_bytes())
def excerpt(x):
 s=x['description'].strip()
 s=re.sub('^(Use this skill (?:when |to )|Use when |Use to )','',s,flags=re.I)
 s=re.sub(r'https?://\S+', '',s)
 if len(s)>125:
  part=re.split(r'(?<=[.!?])\s+(?=[A-Z])',s)[0]
  if len(part)>49:s=part
 return s if len(s)<=180 else s[:180].rsplit(' ',1)[0]+'.'
work={excerpt(x):[] for x in a}
for x in a:work[excerpt(x)].append(x['id'])
dest=Path("checks/refined.jsonl")
prior={}
if dest.exists():prior={k:v for k,v in map(json.loads,dest.read_text('utf8').splitlines())}
items=sorted(((s,sp.encode(s,out_type=str)) for s in work if work[s][0] not in prior),key=lambda row:len(row[1]))
start=time.time()
with dest.open("a",encoding="utf-8") as f:
 for n in range(0,len(items),96):
  group=items[n:n+96]
  responses=model.translate_batch([x[1] for x in group],beam_size=3,max_batch_size=32,max_decoding_length=88,repetition_penalty=1.03)
  for (s,_),r in zip(group,responses):
   zh=''.join(r.hypotheses[0]).replace('▁',' ').strip()
   for k in work[s]:f.write(json.dumps([k,zh],ensure_ascii=False)+'\n')
  f.flush()
  if n%480==0:print(n+len(group),round(time.time()-start,2),flush=True)
