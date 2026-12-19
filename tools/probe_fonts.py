import sys, os
from PIL import Image, ImageDraw, ImageFont
FD = os.path.expandvars(r"%LOCALAPPDATA%\Microsoft\Windows\Fonts")
cands = [("Galmuri7.ttf",[7,8]),("DungGeunMo.ttf",[12,16]),("NeoDunggeunmoPro-Regular.ttf",[12,16])]
out = Image.new("L",(640,260),0); d=ImageDraw.Draw(out); y=2
for name,sizes in cands:
    for s in sizes:
        f=ImageFont.truetype(os.path.join(FD,name),s)
        txt="아레나 한글 똠방각하 뷁 Arena"
        im=Image.new("1",(400,40),0); ImageDraw.Draw(im).text((0,4),txt,font=f,fill=1)
        bb=im.getbbox(); hb=Image.new("1",(30,40),0); ImageDraw.Draw(hb).text((0,4),"뷁",font=f,fill=1); hbb=hb.getbbox()
        print(name,s,"bbox",bb,"hangul box h=",hbb[3]-hbb[1],"w=",hbb[2]-hbb[0])
        out.paste(im.convert("L").point(lambda v:255 if v else 0),(2,y)); y+= (bb[3]-bb[1])+8
out=out.resize((1280,520),Image.NEAREST); out.save(sys.argv[1])
