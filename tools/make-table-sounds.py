"""Rebuild the original MTG Fabric table effects with Python 3 (standard library only).

Nothing is sampled from other games. The sources are noise, physical modal ratios,
contact envelopes and a little room reflection. No audio hardware is required.
"""
import math
import random
import struct
import uuid
import wave
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1] / "unity/Assets/MTGFabric/Resources/Audio"
OUT = ROOT / "Table"
RATE = 44100
TAU = 2 * math.pi


class Sound:
    def __init__(self, seed):
        self.rng = random.Random(seed)
        self.data = [0.] * (RATE * 2)
        self.scale = self.rng.uniform(.965, 1.035)

    def brush(self, start, length, gain, low, high, rise=.12, sweep=0):
        # Subtract two one-pole lowpasses to make a moving friction band.
        a = b = smoothed = 0
        n = int(length * RATE)
        for i in range(n):
            x = i / n
            wind = self.rng.uniform(-1, 1)
            k = -TAU / RATE * (1 + sweep * x)
            a += (wind - a) * (1 - math.exp(low * k))
            amount = 1 - math.exp(high * k)
            b += (wind - b) * amount
            smoothed += (b - a - smoothed) * amount
            env = math.sin(math.pi / 2 * min(x / rise, (1 - x) / (1 - rise))) ** 2
            self.data[int(start * RATE) + i] += gain * smoothed * env

    def strike(self, start, freq, decay, gain, bend=.0, glass=False):
        # The upper modes decay first and detune slightly from impact pressure.
        ratios = (1, 2.71, 4.02, 5.43, 7.94) if glass else (1, 1.52, 2.36, 3.8, 5.27)
        for j, ratio in enumerate(ratios):
            f = freq * ratio * self.scale * self.rng.uniform(.99, 1.01)
            phase = self.rng.uniform(0, TAU)
            amp = gain / (j + 1)
            tau = decay / (1 + .47 * j)
            for i in range(int(6 * tau * RATE)):
                t = i / RATE
                cycles = f * (t + bend * .02 * (1 - math.exp(-t / .02)))
                env = min(t / .0015, 1) * math.exp(-t / tau)
                self.data[int(start * RATE) + i] += amp * env * math.sin(TAU * cycles + phase)

    def fragments(self, start, length, count, gain, bright=False):
        # Unevenly spaced paper fibres, grit or shards with individual damping.
        for _ in range(count):
            x = self.rng.random() ** 1.7
            t = start + length * x
            self.brush(t, self.rng.uniform(.003, .023), gain * (1 - x), 1300, 7900)
            if bright:
                self.strike(t, self.rng.uniform(860, 2250), .016, gain * .17 * (1 - x), glass=True)

    def render(self, file):
        # Small early reflections avoid the metallic ringing of a long feedback delay.
        count = max(i for i, x in enumerate(self.data) if abs(x) > .00015) + 1
        y = [0.] * (count + int(.054 * RATE))
        for delay, amount in ((0, 1), (.0137, .105), (.0213, -.06), (.0437, .037)):
            offset = int(delay * RATE)
            for i, v in enumerate(self.data[:count]):
                y[i + offset] += amount * v
        highpass = 0.
        for i, v in enumerate(y):
            highpass += (v - highpass) * .004
            y[i] = math.tanh(v - highpass)
        # Limit transient peaks and align the loudest 60 ms window between takes.
        window = int(.06 * RATE)
        energy = best = 0
        for i, val in enumerate(y):
            energy += val * val
            if i >= window:
                energy -= y[i - window] ** 2
            best = max(best, energy)
        gain = min(.70 / max(map(abs, y)), .15 / math.sqrt(best / window))
        pcm = [round(32767 * x * gain) for x in y]
        assert not pcm[0] and not pcm[-1] and max(map(abs, pcm)) < 23000
        with wave.open(str(file), 'wb') as output:
            output.setparams((1, 2, RATE, 0, 'NONE', 'not compressed'))
            output.writeframes(struct.pack(f'<{len(pcm)}h', *pcm))


def design(s, cue):
    if cue in ('draw', 'play', 'tap', 'untap', 'hover'):
        length = dict(draw=.182, play=.112, tap=.074, untap=.108, hover=.053)[cue]
        s.brush(0, length, .76, 430, 5200, .37, -.63)
        s.fragments(.004, length, 18, .29)
        if cue != 'hover':
            t = length * (.76 if cue in ('play', 'tap') else .2)
            s.strike(t, 136 if cue == 'play' else 262, .027, .43, .45)
            s.brush(t, .068, .78, 130, 1350)
        if cue == 'untap':
            s.strike(.066, 570, .037, .12, glass=True)
    elif cue in ('click', 'select', 'target', 'confirm', 'open', 'error'):
        s.strike(.0, 345, .014, .4, .22)
        s.brush(0, .035, 1.1, 750, 7200)
        if cue == 'open':
            s.brush(.008, .194, .8, 160, 2900, .26, -.83)
        elif cue == 'error':
            s.strike(.061, 127, .054, .54, .23)
            s.fragments(.04, .12, 16, .5)
        elif cue != 'click':
            s.strike(.009, 674 if cue == 'target' else 450, .052, .26, glass=True)
            if cue == 'confirm':
                s.strike(.065, 674, .076, .19, glass=True)
    elif cue in ('spell', 'summon', 'turn'):
        # Flame rushing inward, a deep body arriving, then glass dust.
        t = dict(spell=.128, summon=.045, turn=.208)[cue]
        s.brush(0, t + .22, 1.34, 115, 1900, t / (t + .22), -.7)
        s.strike(t, 83 if cue == 'summon' else 146, .094, .46, .76)
        s.fragments(t, .32, 28, .21, True)
        s.strike(t, 392, .112, .149, glass=True)
        if cue == 'turn':
            s.strike(.30, 587, .173, .15, glass=True)
    elif cue in ('trigger', 'ability', 'copy', 'resolve'):
        # Different gestures: upward pair, latch, two reflections, falling release.
        s.brush(0, .165, .97, 470, 4300, .23, -.75)
        s.fragments(0, .138, 9, .23)
        notes = dict(trigger=(524, 784), ability=(220, 438), copy=(632, 624), resolve=(440, 219))[cue]
        s.strike(0, notes[0], .052, .29, glass=True)
        s.strike(.095 if cue == 'copy' else .047, notes[1], .084, .19, glass=True)
        if cue == 'ability':
            s.strike(.011, 141, .034, .4, .67)
    elif cue in ('counter', 'destroy'):
        s.brush(0, .215, 1.22, 120, 5200, .12, -.89)
        s.strike(.014, 101, .084, .43, 1.1)
        s.fragments(.024, .34, 47, .51, cue == 'counter')
    elif cue == 'swing':
        s.brush(0, .207, 1.68, 130, 2400, .57, -.86)
        s.brush(.014, .135, 1.15, 210, 610, .68, 1.85)
    elif cue in ('hit', 'damage'):
        s.strike(0, 73 if cue == 'hit' else 98, .072, .81, 1.16)
        s.brush(0, .112, 1.9, 190, 3400, .042, -.79)
        s.fragments(.003, .125, 20, .47)
        if cue == 'hit':
            s.strike(.008, 352, .061, .23, .4, True)


def meta(path, template):
    dest = Path(str(path) + '.meta')
    if not dest.exists():
        lines = template.read_text(encoding='utf8').splitlines()
        lines[1] = 'guid: ' + uuid.uuid5(uuid.NAMESPACE_URL, 'mtgfabric/audio/' + path.name).hex
        dest.write_text('\n'.join(l.rstrip() for l in lines) + '\n', encoding='utf8')


if __name__ == '__main__':
    OUT.mkdir(exist_ok=True)
    meta(OUT, ROOT / 'coinflip.meta')
    for cue in ('hover click select target confirm open error draw play tap untap spell summon turn '
                'trigger ability copy resolve counter destroy swing hit damage').split():
        count = 2 if cue in 'draw play tap spell summon trigger ability swing hit damage'.split() else 1
        for take in range(count):
            path = OUT / f'{cue}-{take}.wav'
            sound = Sound(path.stem)
            design(sound, cue)
            sound.render(path)
            meta(path, ROOT / 'coinflip/coinflip-000.ogg.meta')
