from pathlib import Path
import json,re
from PIL import Image,ImageDraw,ImageFont
root=Path(__file__).resolve().parents[1]/'evidence'
out=root/'renders';out.mkdir(exist_ok=True)
for path in (root/'ui-draws').glob('*.json'):
 if not path.name.startswith(('main-','fixed-','picker-','confirm-','links-','switches-')):continue
 ops=json.loads(path.read_text('utf8'));p=ops[0]['r'];scale=2
 im=Image.new('RGB',(round(p['width']*scale),round(p['height']*scale)),(19,23,29));draw=ImageDraw.Draw(im)
 fontfile=str(Path(__import__('os').environ.get('WINDIR','C:/Windows'))/'Fonts/msyh.ttc') if 'zh' in path.name else str(Path(__import__('os').environ.get('WINDIR','C:/Windows'))/'Fonts/segoeui.ttf')
 for op in ops:
  r=op['r'];x=(r['x']-p['x'])*scale;y=(r['y']-p['y'])*scale;w=r['width']*scale;h=r['height']*scale
  if w<=0 or h<=0:continue
  c=tuple(round(op['color'][k]*255) for k in ('r','g','b'));box=(round(x),round(y),round(x+w),round(y+h))
  if op['kind']=='fill':
   (draw.ellipse if op.get('circle') else draw.rectangle)(box,fill=c);continue
  size=max(1,round(op.get('size',14)*scale));font=ImageFont.truetype(fontfile,size);text=op['text'];lines=[]
  for para in text.split('\n'):
   if not op.get('wrap'):lines.append(para);continue
   tokens=list(para) if 'zh' in path.name else re.findall(r'\S+\s*',para)
   line=''
   for token in tokens:
    if line and draw.textlength(line+token,font=font)>w-4*scale:lines.append(line.rstrip());line=token.lstrip()
    else:line+=token
   lines.append(line.rstrip())
  layer=Image.new('RGBA',(max(1,round(w)),max(1,round(h))));ld=ImageDraw.Draw(layer)
  yy=2*scale if op.get('top') or op.get('wrap') else max(0,(h-size)/2)
  for line in lines:
   xx=(w-draw.textlength(line,font=font))/2 if op.get('center') else 0
   ld.text((xx,yy),line,font=font,fill=c,anchor='lt');yy+=size+4*scale
  im.paste(layer,(round(x),round(y)),layer)
 target=out/(path.stem+'.png');im.save(target);print(target)
print('RENDER PASS production GUI operations, approximate Windows font metrics; game not launched; exit=0')
