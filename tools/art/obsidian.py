"""The big obsidian panel texture (Resources/UI/obsidian.bytes): 2048 wide, so no panel ever shows it twice. Seamless.
Our own, no outside images. python obsidian.py <Resources folder>"""
import sys
import numpy as np
from PIL import Image, ImageFilter
r = np.random.default_rng(11); N = 2048
fx, fy = np.fft.fftfreq(N)[None] * N, np.fft.fftfreq(N)[:, None] * N
def noise(lo, hi, power, lean=1.0):
    f = np.hypot(fx * lean, fy)
    F = np.fft.fft2(r.normal(size=(N, N)).astype(np.float32)) * (((f >= lo) & (f <= hi)) / np.maximum(f, 1) ** power)
    x = np.fft.ifft2(F).real.astype(np.float32); return x / x.std()
cloud = noise(1, 24, 1.6); grain = noise(300, 1024, .3); mottle = noise(24, 160, 1.4)
def veins(width, keep, lo=1, hi=90):
    ridge = np.exp(-np.abs(noise(lo, hi, 1.9, 1.6)) / width)       # thin where the noise crosses zero, on a slant
    mask = np.clip(noise(2, 14, 1.2) - keep, 0, 1) ** 1.3           # most of each vein is swallowed by the stone
    return ridge * mask
n = .55 * cloud + .32 * mottle + .42 * grain + 1.9 * veins(.012, .55) + .8 * veins(.006, .2, 2, 160)
n = np.clip((n - n.mean()) / n.std(), -3, 6)
img = np.clip(np.array([20, 26, 24], np.float32) + n[..., None] * np.float32([3.3, 3.9, 3.7]), 0, 255).round().astype(np.uint8)
im = Image.fromarray(img); im.save(sys.argv[1] + '/UI/obsidian.bytes', 'JPEG', quality=93, subsampling=0)
print('rms %.4f' % (img.mean(-1) / 255).std(), 'brightest', img.mean(-1).max())
