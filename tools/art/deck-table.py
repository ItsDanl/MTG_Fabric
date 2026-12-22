"""Draws the deck editor's stone table as lit relief (height map + light), in parts that fit any screen width: the stone
itself, one carved lane that stretches without distorting its rim, and the engraved numbers and signs above the lanes.

    python tools/art/deck-table.py        (needs numpy, scipy and pillow; writes into the game's Resources/Deck)

Lane and signs hold only light and shadow (white or black, see-through), so the stone shows under them. The files are
pictures named .bytes, so that Unity keeps them exactly as they are."""
import pathlib
import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy.ndimage import gaussian_filter as G
RES=pathlib.Path(__file__).resolve().parents[2]/'unity/Assets/MTGFabric/Resources'
OUT=RES/'Deck'; OUT.mkdir(parents=True,exist_ok=True)
S=2 # picture pixels per layout unit
L=np.array([-.42,-.66,.62]); L/=np.linalg.norm(L)

def stone():
    """A quiet piece of the Eclipse table stone with its broad light and dark patches levelled. Shown mirrored, so it has no seams."""
    im=Image.open(RES/'Mats/EclipseStone.png').convert('RGB'); W,H=im.size
    im=im.crop((int(W*.325),int(H*.27),int(W*.67),int(H*.665))).resize((1024,512),Image.LANCZOS)
    a=np.asarray(im,np.float32)/255; low=np.dstack([G(a[...,i],55,mode='reflect') for i in range(3)])
    a=np.clip(a.mean((0,1))+(a-low)*1.45,0,1)*np.array([.90,.925,.925],np.float32)
    Image.fromarray((np.clip(a,0,1)*255).astype('uint8')).save(OUT/'stone.bytes','JPEG',quality=92)

def shade(H,dark,name): # no grain here: the lane's middle is stretched, and the stone below has its own
    """Light on a height map, as white (brighter than flat stone) or black (darker) with the strength in the alpha."""
    gy,gx=np.gradient(H); nz=1/np.sqrt(gx*gx+gy*gy+1)
    lit=(.30+.70*np.clip((-gx*L[0]-gy*L[1]+L[2])*nz/L[2],0,1.5))*dark
    a=np.where(lit<1,1-lit,(lit-1)*1.5); a=np.where(np.abs(lit-1)<.012,0,a)
    v=np.where(lit<1,0,255).astype('uint8')
    Image.fromarray(np.dstack([v,v,v,(np.clip(a,0,.92)*255).astype('uint8')])).save(OUT/(name+'.bytes'),'PNG')

def lane(w=160,h=160,pad=12,r=12):
    """The sunken lane: a rounded pit with a raised lip. Its 48 unit border keeps its shape, the middle stretches."""
    y,x=np.mgrid[0:h*S,0:w*S].astype(np.float32)+.5; W,Hh=(w-2*pad)*S,(h-2*pad)*S
    qx=np.abs(x-w*S/2)-W/2+r*S; qy=np.abs(y-h*S/2)-Hh/2+r*S
    sd=np.hypot(np.maximum(qx,0),np.maximum(qy,0))+np.minimum(np.maximum(qx,qy),0)-r*S
    k=np.clip(-sd/(8*S)+.5,0,1); k=k*k*(3-2*k); H=-k*8*S+np.exp(-((sd-6*S)/(2.*S))**2)*1.6*S
    inside=np.clip(-sd,0,1)
    wide=np.pad(H,60*S,mode='edge'); soft=G(wide,12*S)[60*S:-60*S,60*S:-60*S]
    ao=np.clip((soft-H)/(9*S),0,1); g=G(H,4*S)
    sh=np.clip((np.roll(np.roll(g,8*S,0),5*S,1)-H)/(9*S),0,1)*inside
    # the middle must be one even tone, or stretching it would show
    shade(H,(1-.40*ao)*(1-.30*sh)*(1-.17*inside),'lane')

F=ImageFont.truetype(str(RES/'Fonts/Cinzel.ttf'),52*S); F.set_variation_by_axes([640])
def engraving(name,w,h,draw):
    im=Image.new('L',(w*S,h*S)); draw(ImageDraw.Draw(im)); e=np.asarray(im,np.float32)/255
    shade(-G(e,1.3*S)*7*S,1-.42*G(e,.8),name)
def sign(name,text): engraving('n'+name,96,72,lambda d:d.text((8*S,60*S),text,font=F,fill=255,anchor='ls'))
def commander(d):
    cx,cy=48*S,38*S
    for r,wd in((25,3),(16,40)): d.ellipse([cx-r*S,cy-r*S,cx+r*S,cy+r*S],outline=255,width=int(min(wd,r)*S))
    for sx in (-1,1): d.line([cx+sx*30*S,cy,cx+sx*44*S,cy],fill=255,width=3*S)
def lands(d): d.line([p*S for p in (8,60,34,18,54,50,68,30,88,60,8,60)],fill=255,width=4*S,joint='curve')

stone(); lane()
for n in range(8): sign(str(n),str(n))
sign('6up','6+'); sign('7up','7+')
engraving('commander',96,72,commander); engraving('lands',96,72,lands)
