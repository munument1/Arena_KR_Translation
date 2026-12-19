import sys, os
from PIL import Image, ImageDraw, ImageFont
D=sys.argv[1]
cands=[("Galmuri7.ttf",8),("Galmuri9.ttf",10),("Galmuri11.ttf",12),("Galmuri11-Condensed.ttf",12),("Galmuri11-Bold.ttf",12),("Galmuri14.ttf",15),(os.path.expandvars(r"%LOCALAPPDATA%\Microsoft\Windows\Fonts\DungGeunMo.ttf"),12)]
txt="몇 시간 쉬겠습니까? 덮어쓸까요 뷁똠 Arena"
out=Image.new("RGB",(320,140),(40,30,20)); y=2
for n,s in cands:
    f=ImageFont.truetype(os.path.join(D,n),s)
    im=Image.new("1",(320,30),0); ImageDraw.Draw(im).text((0,2),txt,font=f,fill=1)
    hb=Image.new("1",(30,30),0); ImageDraw.Draw(hb).text((0,2),"뷁",font=f,fill=1); b=hb.getbbox()
    bb=im.getbbox(); print(os.path.basename(n),s,"hangul h=",b[3]-b[1],"w=",b[2]-b[0],"line w=",bb[2])
    crop=im.crop((0,bb[1],320,bb[3])); out.paste((230,200,120),(2,y),crop); y+=crop.height+4
out.resize((1280,560),Image.NEAREST).save(sys.argv[2])
