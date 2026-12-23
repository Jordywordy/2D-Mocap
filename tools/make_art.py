# Draws the template and the practice puppet (same places as Runtime/Drawing.cs). Usage: make_art.py <Art folder>
import sys
from PIL import Image, ImageDraw, ImageFont, ImageFilter, ImageChops
import numpy as np
out=sys.argv[1]; S=2048; K=2
P={'hips':(1080,150,420,340),'chest':(580,90,440,480),'head':(80,70,440,480)}
for s,y in(('N',640),('F',1240)):
    P.update({s+'ua':(80,y,220,400),s+'la':(350,y,220,400),s+'ha':(620,y,220,260),s+'ul':(890,y,280,480),s+'ll':(1220,y,260,480),s+'fo':(1530,y,400,260)})
T={'hips':'HIPS','chest':'CHEST','head':'HEAD, facing right','ua':'UPPER ARM','la':'FOREARM','ha':'HAND','ul':'THIGH','ll':'SHIN','fo':'FOOT'}
def curve(pts,n=14):
    # smooth closed line through the points
    p=np.array(pts,float); m=len(p); o=[]
    for i in range(m):
        a,b,c,d=p[i-1],p[i],p[(i+1)%m],p[(i+2)%m]
        for t in np.linspace(0,1,n,endpoint=False):
            o.append(tuple(.5*((2*b)+(c-a)*t+(2*a-5*b+4*c-d)*t*t+(3*b-a-3*c+d)*t**3)))
    return o
def limb(x,y0,y1,r0,r1,bulge=0,side=0):
    m=(y0+y1)/2
    return curve([(x-r0*.7,y0-r0*.7),(x,y0-r0),(x+r0*.7,y0-r0*.7),(x+r0,y0+r0*.3),(x+(r0+r1)/2+bulge+side,m-20),(x+r1,y1),(x+r1*.7,y1+r1*.7),(x,y1+r1),(x-r1*.7,y1+r1*.7),(x-r1,y1),(x-(r0+r1)/2-bulge+side,m-20),(x-r0,y0+r0*.3)])
def shapes():
    d={}
    d['hips']=curve([(1190,205),(1290,190),(1392,205),(1412,300),(1395,395),(1335,440),(1290,425),(1235,440),(1172,390),(1165,300)])
    d['chest']=curve([(800,132),(872,150),(912,220),(915,320),(885,430),(880,505),(800,530),(722,505),(715,420),(690,320),(695,215),(730,150)])
    d['head']=curve([(285,90),(385,112),(430,190),(432,255),(452,300),(428,325),(425,370),(390,408),(335,415),(338,492),(285,515),(235,490),(228,405),(165,350),(140,240),(178,140)])
    for s,y in(('N',640),('F',1240)):
        d[s+'ua']=limb(190,y+80,y+320,47,36,3)
        d[s+'la']=limb(460,y+80,y+310,37,28,4)
        x=730; d[s+'ha']=curve([(x-26,y+38),(x,y+30),(x+26,y+38),(x+34,y+90),(x+56,y+120),(x+60,y+150),(x+38,y+158),(x+36,y+200),(x+10,y+222),(x-24,y+212),(x-38,y+160),(x-36,y+90)])
        d[s+'ul']=limb(1030,y+100,y+390,68,46,2,4)
        d[s+'ll']=limb(1350,y+90,y+385,47,31,9,-8)
        x=1640; d[s+'fo']=curve([(x-32,y+62),(x,y+50),(x+34,y+62),(x+48,y+105),(x+120,y+128),(x+196,y+158),(x+214,y+186),(x+196,y+200),(x+80,y+200),(x-30,y+200),(x-52,y+186),(x-46,y+120)])
    return d
J={'hips':[(1290,320,'middle'),(1290,225,'waist'),(1265,375,''),(1320,375,'legs')],'chest':[(800,490,'waist'),(800,165,'neck'),(770,235,''),(840,235,'shoulders')],'head':[(285,470,'neck')]}
for s,y in(('N',640),('F',1240)):
    J.update({s+'ua':[(190,y+80,'shoulder'),(190,y+320,'elbow')],s+'la':[(460,y+80,'elbow'),(460,y+310,'wrist')],s+'ha':[(730,y+60,'wrist')],s+'ul':[(1030,y+100,'hip'),(1030,y+390,'knee')],s+'ll':[(1350,y+90,'knee'),(1350,y+385,'ankle')],s+'fo':[(1640,y+90,'ankle')]})
D=shapes()
def font(n,b=False): return ImageFont.truetype('/usr/share/fonts/truetype/dejavu/DejaVuSans%s.ttf'%('-Bold' if b else ''),n)
def template():
    im=Image.new('RGBA',(S*K,S*K),(255,255,255,255)); g=ImageDraw.Draw(im)
    blue=(150,195,235); pale=(228,240,250); text=(120,160,200)
    k=lambda *v:[c*K for c in v]
    for n,(x,y,w,h) in P.items():
        g.rounded_rectangle(k(x,y,x+w,y+h),24*K,outline=pale,width=3*K)
        g.polygon([(a*K,b*K) for a,b in D[n]],fill=pale)
        side='' if n in T else ('NEAR ' if n[0]=='N' else 'FAR ')
        g.text(((x+w/2)*K,(y+h+20)*K),side+T.get(n,T.get(n[1:])),font=font(20*K,True),fill=text,anchor='mm')
        if n[1:]=='fo': g.line(k(x+30,y+200,x+w-20,y+200),fill=blue,width=2*K); g.text(((x+w-24)*K,(y+216)*K),'ground',font=font(15*K),fill=text,anchor='rm')
        for a,b,t in J[n]:
            r=20; g.ellipse(k(a-r,b-r,a+r,b+r),outline=blue,width=3*K); g.line(k(a-r,b,a+r,b),fill=blue,width=2*K); g.line(k(a,b-r,a,b+r),fill=blue,width=2*K)
            if t: g.text((min(a+28,x+w-8)*K,b*K),t,font=font(15*K),fill=text,anchor='lm')
    for a in(30,S-30):
        for b in(30,S-30): g.line(k(a-18,b,a+18,b),fill=(90,90,90),width=4*K); g.line(k(a,b-18,a,b+18),fill=(90,90,90),width=4*K)
    t=['Paint each part over its shape, on a new layer above this one. Stay inside the frames.',
       'The circles are where parts turn. Paint a little past them, so that no gap opens when an arm bends.',
       'Hide this layer and save as PNG with a see-through background. For a pencil sketch on paper, keep the four corner crosses in the photo.']
    for i,l in enumerate(t): g.text((90*K,(1830+i*42)*K),l,font=font(24*K),fill=(90,120,150),anchor='lm')
    g.text((1540*K,90*K),'2D MOCAP',font=font(40*K,True),fill=text,anchor='lm')
    for i,l in enumerate(['NEAR = the side you see','FAR = the side behind the body','The character faces right']): g.text((1540*K,(150+i*36)*K),l,font=font(21*K),fill=(90,120,150),anchor='lm')
    im.save(out+'/Drawing template.png')
def paint(mask,base,dark,light,seed=0,lx=-14,ly=-18):
    """A painted look: soft light from the top left, a darker edge, brush grain."""
    m=mask.filter(ImageFilter.GaussianBlur(1.2)); a=np.asarray(m)/255.
    def shift(dx,dy,blur): return np.asarray(ImageChops.offset(mask,dx,dy).filter(ImageFilter.GaussianBlur(blur)))/255.
    sh=np.clip(1-shift(lx,ly,14),0,1)          # far from the light
    hl=np.clip(1-shift(-lx,-ly,16),0,1)*.75
    rng=np.random.default_rng(seed); g=Image.fromarray((rng.random((S//4,S//24))*255).astype('uint8')).resize((S,S),Image.BICUBIC)
    n=(np.asarray(g)/255.-.5)*.10
    b,d,l=[np.array(c,float) for c in(base,dark,light)]
    c=b*(1-sh[...,None])+d*sh[...,None]; c=c*(1-hl[...,None])+l*hl[...,None]; c=c*(1+n[...,None])
    edge=np.clip(1-np.asarray(mask.filter(ImageFilter.MinFilter(7)).filter(ImageFilter.GaussianBlur(1.5)))/255.,0,1)[...,None]
    c=c*(1-edge*.72)+np.array([24,20,34])*edge*.72
    return Image.fromarray(np.dstack([np.clip(c,0,255),a*255]).astype('uint8'),'RGBA')
def poly(pts,smooth=True):
    m=Image.new('L',(S,S),0); ImageDraw.Draw(m).polygon(curve(pts) if smooth else [tuple(p) for p in pts],fill=255); return m
def shape(n): m=Image.new('L',(S,S),0); ImageDraw.Draw(m).polygon(D[n],fill=255); return m
def both(a,b): return ImageChops.multiply(a,b)
def box(x0,y0,x1,y1): m=Image.new('L',(S,S),0); ImageDraw.Draw(m).rectangle((x0,y0,x1,y1),fill=255); return m
def puppet():
    im=Image.new('RGBA',(S,S),(0,0,0,0))
    def put(l): im.alpha_composite(l)
    cloth=((74,92,128),(34,40,72),(136,158,190)); skin=((222,176,146),(150,98,96),(250,220,190)); lea=((112,74,58),(56,34,40),(172,124,92)); red=((168,52,58),(88,22,44),(222,104,88)); pants=((78,72,92),(38,34,56),(126,120,144)); gold=((206,162,84),(120,80,48),(250,222,150))
    far=lambda c:tuple(tuple(int(v*.68+f) for v,f in zip(x,(8,10,22))) for x in c)
    put(paint(shape('hips'),*pants,1)); put(paint(both(shape('hips'),box(1080,240,1500,282)),*lea,2)); put(paint(poly([(1352,238),(1396,238),(1396,286),(1352,286)],False),*gold,3))
    put(paint(poly([(1170,275),(1290,285),(1415,275),(1432,390),(1385,455),(1345,410),(1290,468),(1235,412),(1185,458),(1148,385)]),*cloth,4))
    put(paint(shape('chest'),*cloth,5)); put(paint(poly([(735,140),(800,126),(880,150),(925,205),(860,235),(780,245),(700,225)]),*red,6)); put(paint(poly([(706,330),(760,300),(908,398),(905,436)],False),*lea,7))
    put(paint(shape('head'),*skin,8))
    d=ImageDraw.Draw(im)
    put(paint(poly([(285,78),(390,98),(438,170),(420,205),(372,172),(330,190),(300,240),(290,330),(250,392),(190,392),(140,330),(112,235),(160,130)]),*red,9))
    put(paint(poly([(130,215),(105,300),(96,390),(118,440),(140,380),(170,430),(182,350)]),*red,10))
    d=ImageDraw.Draw(im); d.ellipse((374,238,398,280),fill=(34,26,44,255)); d.ellipse((382,244,390,254),fill=(255,255,255,255)); d.line((362,222,408,230),fill=(92,30,44,255),width=9); d.line((388,358,420,352),fill=(130,64,70,255),width=7)
    for s,y in(('N',640),('F',1240)):
        f=(lambda c:c) if s=='N' else far
        put(paint(shape(s+'ua'),*f(cloth),11)); put(paint(poly([(140,y+60),(190,y+24),(242,y+60),(246,y+140),(190,y+165),(134,y+140)]),*f(lea),12))
        put(paint(shape(s+'la'),*f(skin),13)); put(paint(both(shape(s+'la'),box(350,y+170,570,y+300)),*f(lea),14))
        put(paint(shape(s+'ha'),*f(skin),15))
        put(paint(shape(s+'ul'),*f(pants),16)); put(paint(shape(s+'ll'),*f(pants),17)); put(paint(both(shape(s+'ll'),box(1220,y+200,1480,y+480)),*f(lea),18))
        put(paint(shape(s+'fo'),*f(lea),19))
    im.save(out+'/Practice puppet.png')
def extra(name,w,h,parts):
    """A small picture on its own, painted in the middle of the big sheet with the same brush."""
    im=Image.new('RGBA',(S,S),(0,0,0,0))
    for pts,col,smooth,seed in parts: im.alpha_composite(paint(poly([(1024-w/2+x,1024-h/2+y) for x,y in pts],smooth),*col,seed,-7,-9))
    im.crop((1024-w//2,1024-h//2,1024+w//2,1024+h//2)).save(out+'/'+name+'.png')
def extras():
    steel=((176,186,200),(92,98,124),(238,244,250)); lea=((112,74,58),(56,34,40),(172,124,92)); gold=((206,162,84),(120,80,48),(250,222,150)); red=((158,44,54),(80,20,42),(214,96,84))
    extra('Practice sword',200,900,[([(78,690),(76,120),(100,24),(124,120),(122,690)],steel,False,21),([(97,680),(97,130),(100,110),(103,130),(103,680)],((130,140,160),(80,86,110),(190,200,214)),False,22),
        ([(84,700),(116,700),(114,850),(86,850)],lea,False,23),([(24,676),(100,690),(176,676),(180,704),(100,722),(20,704)],gold,True,24),([(100,836),(122,856),(100,882),(78,856)],gold,True,25)])
    extra('Practice cape',480,900,[([(180,30),(300,30),(340,200),(392,460),(436,760),(380,836),(330,790),(276,866),(222,800),(160,858),(110,790),(44,820),(70,560),(118,300)],red,True,26)])
if len(sys.argv)<3 or sys.argv[2]!='extras': template(); puppet()
extras()
