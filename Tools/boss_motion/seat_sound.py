"""Render the seat travel and lock cue from noise, resonators and motor harmonics.

Run with Python + NumPy. The zero of the sound design timeline is the film cut.
The WAV starts 480 ms before it. Both sides of the seat lock just after full scale.
"""

from pathlib import Path
import wave

import numpy as np

SR = 48000
LEAD = 0.48
LENGTH = 2.8
DEST = (Path(__file__).resolve().parents[2] / "Game/Assets/_Anseong/Runtime"
        / "Skirmish/Resources/AnseongSeatLock.wav")
rng = np.random.default_rng(121658)
out = np.zeros((round(SR * LENGTH), 2))
tau = 2 * np.pi


def smooth(x):
    u = np.clip(x, 0, 1)
    return u * u * (3 - 2 * u)


def noise(t, low, high, order=2):
    f = np.fft.rfftfreq(t.size, 1 / SR)
    shape = 1 / np.sqrt((1 + (low / np.maximum(f, 1)) ** (order * 2))
                        * (1 + (f / high) ** (order * 2)))
    y = np.fft.irfft(np.fft.rfft(rng.standard_normal(t.size)) * shape, n=t.size)
    return y / np.std(y)


def pan(at, mono, place=0.0):
    # Gentle interaural delay and level differences for close mechanical details.
    for ear, side in enumerate((-1, 1)):
        first = round(SR * (LEAD + at + max(0, -place * side) * .00048))
        count = min(len(mono), len(out) - first)
        out[first:first + count, ear] += mono[:count] * np.sqrt(1 + side * place * .82)


def pulse(at, place, gain, pitch=1, span=1):
    # Short steel and polymer contacts, with different resonances per jaw.
    t = np.arange(round(SR * span * .36)) / SR
    y = (.37 * noise(t, 650, 7100) * np.exp(-t / .005)
         + .13 * noise(t, 190, 2600) * np.exp(-t / .028))
    for f, a, decay in ((163, .56, .047), (316, .37, .031), (528, .23, .056),
                        (847, .17, .032), (1527, .13, .041), (2489, .18, .013),
                        (3761, .07, .012), (5317, .045, .009)):
        phase = tau * (t * f * pitch * rng.uniform(.972, 1.028)
                       + .12 * (1 - np.exp(-t / .003)))
        y += a * np.sin(phase) * np.exp(-t / (decay * span))
    pan(at, gain * y * smooth(t / .00036), place)


def thump(at, gain, key):
    t = np.arange(round(SR * .84)) / SR
    y = .44 * noise(t, 65, 320) * np.exp(-t / .067)
    y += .24 * noise(t, 230, 1830) * np.exp(-t / .016)
    for slope, freq, a, tail in ((104, 55, .93, .158), (80, 103, .38, .10),
                                 (63, 142, .30, .088), (28, 282, .16, .042)):
        y += a * np.cos(tau * key * (freq*t + .023*slope*(1 - np.exp(-t/.023)))) * np.exp(-t/tail)
    pan(at, gain * np.tanh(y * 1.4) * smooth(t / .002))


def air(at, place, duration, gain, release=False):
    t = np.arange(round(duration * SR)) / SR
    u = t / duration
    if release:
        env = smooth(t / .021) * (np.exp(-u * 4.3) + .13 * np.exp(-((u - .33)/.12)**2))
    else:
        env = smooth(u / .33) * smooth((1 - u) / .28)
    y = (.73 * noise(t, 380, 1450) + .36 * noise(t, 2800, 6500)
         + .6 * noise(t, 1200, 3400) * (1 - u))
    env *= np.clip(1 + .13 * noise(t, 6, 23), .5, 1.6)
    pan(at, gain * env * y * smooth((duration - t) / .05), place)


def ride():
    t = np.arange(round(SR * 1.78)) / SR
    # Follow the acceleration of the cockpit frame. Gear speed drops into the hard stop.
    speed = smooth(t/1.50) * smooth((1.78 - t) / .28)
    wobble = .006 * noise(t, 3, 13) + .004 * np.sin(tau * 32 * t)
    phase = tau * np.cumsum((54 + 78 * speed) * (1 + wobble)) / SR
    env = smooth(t / .63) * smooth((1.78-t)/.125) * (.56 + .44 * speed)
    drive = (.019*np.sin(phase) + .009*np.sin(2*phase + .2)
             + .005*np.sin(5.01*phase) + .003*np.sin(7.03*phase))
    pan(-LEAD, drive * env * (1 + .13 * np.sin(.18 * phase)))
    pan(-LEAD, env * (.046 * noise(t, 45, 147) + .018 * noise(t, 108, 415)))
    for side in (-1, 1):
        y = (.012 * noise(t, 170, 770) + .004 * noise(t, 1100, 2900))
        pan(-LEAD, y * env * (1 + .26*np.sin(.33*phase+side)), .79*side)
    for i, a in enumerate((.063, .283, .461, .610, .753, .882, 1.007, 1.141)):
        pulse(a, (-1)**i*.32, .014 + .012*i/7, 1.04+.05*i, .55)


def seat():
    ride()
    # Carriage unlocks and rolls into the cockpit.
    pulse(-.185, -.45, .045, 1.41)
    pulse(-.108, .38, .038, 1.17)
    air(-.132, -.44, .60, .018)
    air(.01, .59, .52, .011)
    thump(.045, .096, 1.31)
    pulse(.064, .26, .084, .86)
    pulse(.105, -.56, .04, 1.28)
    # Brake shoes close, the seat bottoms out and each latch clicks home.
    air(.841, .38, .49, .019)
    pulse(1.117, -.54, .065, .87)
    pulse(1.192, .54, .044, 1.21)
    thump(1.296, .265, .97)
    pulse(1.299, -.1, .145, .72, 1.43)
    pulse(1.330, .1, .076, .83)
    for side, at, pitch in ((-1, 1.416, 1.19), (1, 1.524, 1.36)):
        pulse(at-.021, .71*side, .051, pitch*1.34)
        pulse(at, .69*side, .171, pitch)
        pulse(at+.033, .67*side, .072, pitch*.71)
        air(at+.041, .74*side, .73, .026, True)
    thump(1.525, .087, 1.31)
    # Quiet two-part ready signal as the exterior ambience returns.
    for at, hz, gain in ((1.785, 554.37, .029), (1.898, 830.61, .024)):
        t = np.arange(round(SR*.37))/SR
        tone = np.sin(tau*hz*t) + .19*np.sin(tau*hz*2.008*t)
        pan(at, tone * gain * smooth(t/.009) * np.exp(-t/.096) * smooth((.37-t)/.12))


def render():
    seat()
    # Early reflections off the canopy and short, damped diffusion in a closed cab.
    dry = out.copy()
    for ear in (0, 1):
        rt = np.arange(round(SR*.245))/SR
        ir = noise(rt, 110, 3100) * np.exp(-rt/.041) * smooth((rt-.01)/.012)
        ir *= .053 / np.linalg.norm(ir)
        for delay, strength in ((.0037, .17), (.0075, -.13), (.0116, .10), (.0189, .09)):
            ir[round((delay + rng.uniform(-.0007, .0007))*SR)] += strength
        n = len(ir) + len(out)
        direct = dry[:,ear] * .75 + dry[:,1-ear] * .25
        out[:,ear] += np.fft.irfft(np.fft.rfft(direct, n) * np.fft.rfft(ir, n), n)[:len(out)]
    out[:] = np.tanh(out * 1.28)
    out[:] *= .50 / np.max(abs(out))
    out[-2400:] *= smooth(np.linspace(1, 0, 2400))[:,None]
    with wave.open(str(DEST), 'wb') as f:
        f.setparams((2, 2, SR, 0, 'NONE', 'not compressed'))
        f.writeframes(np.rint(out*32767).astype('<i2').tobytes())
    print(DEST, len(out), 'samples')


if __name__ == '__main__':
    render()
