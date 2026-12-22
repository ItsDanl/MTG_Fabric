"""Draws the lobby's banner art as lit relief (height map + light + material grain): the portrait borders, the metal edge
between a banner's picture and its panel, and the separators. Our own art, no outside images.

    python tools/art/profile-art.py        (needs numpy, scipy and pillow; writes into the game's Resources/Profile)

The files are PNGs named .bytes, so that Unity keeps them exactly as they are (see ProfileLook.cs)."""
import pathlib
import numpy as np
import scipy.ndimage as nd
from PIL import Image
from scipy.ndimage import gaussian_filter as G
OUT=pathlib.Path(__file__).resolve().parents[2]/'unity/Assets/MTGFabric/Resources/Profile'
OUT.mkdir(parents=True,exist_ok=True)
N=1024; SC=1.6; c=N/2; r=c/SC; w=r*.1
y,x=np.mgrid[0:N,0:N].astype(np.float32)+.5; X=x-c; Y=y-c; d=np.hypot(X,Y); ang=np.arctan2(X,Y) # 0 down
rng=np.random.default_rng(5)
def noise(s): n=G(rng.standard_normal((N,N)),s,mode='wrap'); return (n/n.std()).astype(np.float32)
fine=noise(1.2); mid=noise(6); cloud=noise(28)
sm=lambda v: np.clip(v,0,1)*np.clip(v,0,1)*(3-2*np.clip(v,0,1))
def dome(sd,wd): # sd<0 inside: rounded profile of half width wd
    t=np.clip(-sd/wd,0,1); return np.sqrt(np.clip(1-(1-t)**2,0,1))
def light(h,alb,rough=.5,spec=.5,depth=1.):
    gy,gx=np.gradient(h*depth); n=np.dstack([-gx,-gy,np.ones_like(h)]); n/=np.linalg.norm(n,axis=2,keepdims=True)
    L=np.array([-.45,-.65,.62]);L/=np.linalg.norm(L); H=L+np.array([0,0,1]);H/=np.linalg.norm(H)
    df=np.clip(n@L,0,1); sp=np.clip(n@H,0,1)**(6+50*(1-rough))
    return alb*(.34+.86*df)[...,None]+spec*sp[...,None]*np.array([1,.97,.9])
def save(name,parts):
    img=np.zeros((N,N,4),np.float32)
    for rgb,sd in parts:
        a=np.clip(.5-sd,0,1)[...,None]; img[...,:3]=rgb*a+img[...,:3]*(1-a); img[...,3:]=a+img[...,3:]*(1-a)
    al=img[...,3]; al=al*np.clip(d-(r-3),0,1)
    # contact shadow so it sits on the art
    sh=G(al,9)*.75; sh=np.roll(sh,5,0)*np.clip(d-(r-3),0,1)*(1-al)
    out=np.dstack([img[...,:3]*(al/np.maximum(al+sh,1e-4))[...,None],al+sh])
    Image.fromarray((np.clip(out,0,1)*255).astype('uint8')).resize((640,640),Image.LANCZOS).save(OUT/f'border-{name}.bytes','PNG')
def col(h): return np.array([int(h[i:i+2],16)/255 for i in (1,3,5)],np.float32)
ring=lambda R,hw: np.abs(d-R)-hw
def tint(a,b,t): t=np.clip(t,0,1)[...,None]; return col(a)*(1-t)+col(b)*t
gold=tint('#7d5a26','#d9b26a',.62+.13*cloud+.09*fine); bronze=tint('#4a3a22','#a58a56',.55+.16*cloud+.1*fine)
grain=fine*.35+mid*.5
def part(sd,hw,alb,h,extra=0,**k): return (light(dome(sd,hw)*h+grain*.5+extra,alb,**k),sd)
# ivory: carved bone, two rims and engraved notches
bone=tint('#a8977a','#efe6d2',.72+.1*cloud+.05*fine)
a48=(ang/(2*np.pi)*48)%1-.5; notch=-np.exp(-(a48*2*np.pi*d/48/2.4)**2)*7*sm((w*.42-np.abs(d-(r+w*.85)))/4)
save('ivory',[part(ring(r+w*.85,w*.85),w*.5,bone,10,notch,spec=.18,rough=.8)
 ,part(ring(r+w*.1,w*.16),w*.16,gold,5,spec=.5)])
# jade: polished stone with veins, held by four gold clasps
v=np.exp(-(np.abs(cloud+.5*mid)*4)**2); js=tint('#1c5a40','#5fc797',.5+.2*cloud)+v[...,None]*np.array([.25,.3,.26])*.7
parts=[part(ring(r+w*.8,w*.8),w*.8,js,17,-grain*.45,spec=.75,rough=.2),part(ring(r+w*.02,w*.14),w*.14,gold,5)]
for q in range(4):
    a=q*np.pi/2; u=X*np.sin(a)+Y*np.cos(a); t=X*np.cos(a)-Y*np.sin(a)
    sd=np.maximum(np.abs(t)-w*.95,np.abs(u-(r+w*.8))-w*1.1); parts.append(part(sd,w*.3,gold,8,-np.exp(-((np.abs(t)-w*.45)/2.2)**2)*4))
save('jade',parts)
# laurel: a wreath of overlapping leaves tied at the foot
leaf=tint('#1f6a49','#8fe3b8',.5+.14*cloud+.08*fine); parts=[part(ring(r+w*.25,w*.25),w*.25,bronze,6)]
def lf(a,rad,lean,L,W):
    cx,cy=np.sin(a)*rad,np.cos(a)*rad; px,py=X-cx,Y-cy; s=np.sign(a) or 1
    b=a+s*(np.pi/2-lean); al=px*np.sin(b)+py*np.cos(b); ac=px*np.cos(b)-py*np.sin(b)
    sh=(L*L-W*W)/(2*W); sd=np.hypot(np.abs(ac)+sh,al)-(sh+W)
    rib=-np.exp(-(ac/2.)**2)*5 - np.exp(-(((np.abs(ac)*.9+al)/(w*.42)%1-.5)/.16)**2)*1.3
    return part(sd,W*.9,leaf,11,rib,spec=.35,rough=.55)
for i in range(11,-1,-1):
    for s in(-1,1):
        a=s*(.2+i*.243); parts.append(lf(a,r+w*1.75,.62,w*1.45,w*.52)); parts.append(lf(a+s*.1,r+w*.75,-.12,w*1.25,w*.42))
kn=np.hypot(X/1.5,Y-(r+w*.9))-w*.55; parts.append(part(kn,w*.5,gold,11,-np.exp(-(X/2.4)**2)*4))
save('laurel',parts)
# eclipse: black glass disc edge with hammered gold rays
gl=tint('#050505','#1d1a17',.5+.2*cloud); parts=[]
for k,(n,tip,hf,off) in enumerate([(24,2.7,.5,.5),(12,4.3,.85,0)]):
    st=2*np.pi/n; f=(ang/st-off); f=f-np.round(f); t=f*st*d; foot,tp=r+w*.9,r+w*tip
    half=w*hf*np.clip((tp-d)/(tp-foot),0,1.2); sd=np.maximum((np.abs(t)-half)*.95,np.maximum(foot-w*.5-d,d-tp))
    h=np.clip(half-np.abs(t),0,None)*.8; parts.append((light(h+grain*.6,gold,spec=.6),sd))
parts+=[part(ring(r+w*.65,w*.65),w*.5,gl,11,-grain*.4,spec=.8,rough=.15),part(ring(r+w*1.2,w*.13),w*.13,gold,5),part(ring(r+w*.04,w*.13),w*.13,gold,5)]
save('eclipse',parts)
# steel: the computer's, plates and rivets
stl=tint('#3a4441','#94a19c',.5+.12*cloud+.12*fine); a8=(ang/(2*np.pi)*8+.5)%1-.5
seam=-np.exp(-(a8*2*np.pi*d/8/2.6)**2)*8; a16=((ang/(2*np.pi)*8)%1-.5)*2*np.pi*d/8
riv=dome(np.hypot(a16,d-(r+w*.8))-w*.27,w*.27)*7
save('steel',[part(ring(r+w*.8,w*.8),w*.25,stl,6,seam+riv,spec=.35,rough=.6)])
# the metal edge, laid along a curve by the game: 512 px (192 units) long and repeating, 64 px (24 units) across,
# the metal's middle at 9 units, a soft shadow under it
v=(np.arange(64)+.5)[:,None]*np.ones((1,512)); sd=np.abs(v-24)-9.3
h=dome(sd,9.3)*8; ny=-np.gradient(h,axis=0); nz=1/np.sqrt(1+ny*ny); lit=np.clip((-.72*ny+.69)*nz,0,1); hot=np.clip((-.39*ny+.92)*nz,0,1)**26
for name,m in dict(ivory=bone,jade=js,laurel=bronze,eclipse=gold,steel=stl).items():
    strip=np.asarray(Image.fromarray((np.clip(m[200:264],0,1)*255).astype('uint8')).resize((512,64),Image.LANCZOS))/255
    a=np.clip(.5-sd,0,1); sh=.6*np.exp(-(np.clip(v-31,0,None)/10)**2)*(v>24)*np.clip((63.5-v)/8,0,1)*(1-a)
    c3=strip*(.3+.95*lit)[...,None]+.35*hot[...,None]; al=a+sh
    Image.fromarray((np.clip(np.dstack([c3*(a/np.maximum(al,1e-4))[...,None],al]),0,1)*255).astype('uint8')).save(OUT/f'edge-{name}.bytes','PNG')
# the one separator: a thin line that ends in points, with a small eclipse in the middle
W,Hh=1200,96; yy,xx=np.mgrid[0:Hh,0:W].astype(np.float32)+.5; u=np.abs(xx-W/2); v=yy-Hh/2; dd=np.hypot(u,v)
def sep(name,alb):
    alb=np.tile(alb,(1,2,1))[:Hh,:W]; hl=3.2*np.clip((W/2-8-u)/(W/2-70),0,1)
    line=np.maximum(np.abs(v)-hl,46-u)
    dia=(np.abs(u-64)+np.abs(v)-11)*.7; rg=np.abs(dd-25)-4.5; cr=np.maximum(dd-17,-(np.hypot(xx-W/2+7,v+5)-15))
    sd=np.minimum(np.minimum(line,dia),np.minimum(rg,cr)); 
    h=dome(sd,5)*5; gy,gx=np.gradient(h); n=np.dstack([-gx,-gy,np.ones_like(h)]); n/=np.linalg.norm(n,axis=2,keepdims=True); L=np.array([-.45,-.65,.62]);L/=np.linalg.norm(L)
    c3=alb*(.4+.8*np.clip(n@L,0,1))[...,None]; a=np.clip(.5-sd,0,1)
    Image.fromarray((np.clip(np.dstack([c3,a]),0,1)*255).astype('uint8')).save(OUT/f'rule-{name}.bytes','PNG')
sep('ivory',bone); sep('eclipse',gold); sep('jade',js); sep('steel',stl); sep('laurel',leaf)

