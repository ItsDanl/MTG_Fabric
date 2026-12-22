"""Makes the quiet stone textures (obsidian-quiet = Resources/UI/obsidian.bytes) and prints how readable text stays on them.
Our own, no outside images. Writes into the current folder; needs numpy and pillow."""
import numpy as np
from PIL import Image
r=np.random.default_rng(4);N=512
f=np.hypot(np.fft.fftfreq(N)[:,None],np.fft.fftfreq(N)[None])*N
def band(lo,hi,p=0):
    F=np.fft.fft2(r.normal(size=(N,N)));m=((f>=lo)&(f<=hi))/np.maximum(f,1)**p
    x=np.fft.ifft2(F*m).real;return x/x.std()
def lin(c):
    c=c/255;return np.where(c<=.04045,c/12.92,((c+.055)/1.055)**2.4)
def L(c):return lin(np.asarray(c,float))@[.2126,.7152,.0722]
def cr(a,b):
    a,b=np.maximum(a,b),np.minimum(a,b);return (a+.05)/(b+.05)
cloud=band(1,6,1);grain=band(100,256);v=band(2,12,1.2)
vein=np.exp(-(v/.035)**2)
def make(name,base,amp,texts):
    n=.55*cloud+.6*grain+vein*1.6;n=(n-n.mean())/n.std()
    img=np.clip(np.array(base,float)+n[...,None]*amp,0,255).round().astype('uint8')
    Image.fromarray(img).save(name+'.png');g=img.mean(-1)/255
    for t,c in texts.items():
        k=cr(L(np.array(c)),L(img));print(name,'rms(sRGB 0-1)=%.4f'%g.std(),t,'flat %.1f worst %.1f'%(cr(L(np.array(c)),L(np.array(base))),k.min()))
iv={'ivory':(244,239,227),'dim':(189,183,168)}
make('obs',(20,26,24),4,iv);make('obs_heavy',(20,26,24),16,iv)
make('stone',(230,223,208),3.2,{'ink':(20,26,24),'deepjade':(31,94,69)})
