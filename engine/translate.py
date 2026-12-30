"""Local only: one UTF-8 JSON request on stdin, one UTF-8 response on stdout."""
from pathlib import Path
import re, sys, json
import sentencepiece as spm
import ctranslate2 as ct
root=Path(__file__).resolve().parent/"models"

def parts(line):
    current=""
    for chunk in re.split(r'(?<=[。！？])|(?<=[.!?])\s+',line):
        if not chunk.strip(): continue
        while len(chunk)>190:
            n=max(chunk.rfind(c,80,190) for c in " ,;，；")
            n=n+1 if n>0 else 180
            yield chunk[:n].strip()
            chunk=chunk[n:]
        if chunk.strip(): yield chunk.strip()

def convert(lines,src,dst):
    folder=root/(src+"_"+dst)
    vocab=spm.SentencePieceProcessor(model_file=str(folder/"sentencepiece.model"))
    net=ct.Translator(str(folder/"model"),device="cpu",compute_type="int8",intra_threads=3,inter_threads=1)
    chunks=[(i,part) for i,line in enumerate(lines) for part in parts(line)]
    results=net.translate_batch([vocab.encode(x,out_type=str) for _,x in chunks],
        beam_size=3,max_batch_size=6,max_decoding_length=320,repetition_penalty=1.08)
    outputs=[[] for _ in lines]
    for (idx,_),entry in zip(chunks,results):
        text=''.join(entry.hypotheses[0]).replace('▁',' ').strip()
        outputs[idx].append(text)
    return [('' if dst in ('zh','ja') else ' ').join(x) for x in outputs]

def translate(text,source,target):
    if source not in ('zh','en','auto') or target not in ('en','zh','ja','ko','fr'): raise ValueError("language")
    if source=='auto':
        source='zh' if len(re.findall(r'[\u3400-\u9fff]',text))*3>len(re.findall('[A-Za-z]',text)) else 'en'
    lines=text.splitlines()
    if source!=target:
        if source=='zh':lines=convert(lines,'zh','en')
        if target!='en': lines=convert(lines,'en',target)
    return '\n'.join(lines).strip()
if __name__=='__main__':
    req=json.loads(sys.stdin.buffer.read().decode("utf-8-sig"))
    output=translate(req['text'],req['source'],req['target'])
    sys.stdout.buffer.write(output.encode('utf-8'))
