"""Offline sound preparation; run with artifacts/voice-build/venv/Scripts/python.exe.
External MP3 input is downloaded separately from the sources in Assets/CombatEffects/README.md.
"""
from pathlib import Path
import numpy as np
import soundfile as sf

root = Path(__file__).resolve().parents[1]
out = root / 'src/HoverHub.App/Assets/CombatEffects'
rate = 48000
t = np.arange(int(rate * .55)) / rate
ding = (np.sin(2*np.pi*1760*t) + .3*np.sin(2*np.pi*3527*t)) * np.exp(-t*11)
ding *= np.minimum(t/.003, 1) * np.minimum((.55-t)/.03, 1)
sf.write(out/'ding.wav', ding/max(abs(ding))*.72, rate, subtype='PCM_16')
for name in ['cod','bf1']:
    samples, rate = sf.read(root/f'artifacts/combat-sounds/{name}.mp3', dtype='float32')
    if samples.ndim == 2:
        samples = samples.mean(axis=1)
    active = np.flatnonzero(abs(samples) > max(abs(samples))*.006)
    if not len(active):
        raise ValueError(f'{name}: empty audio')
    samples = samples[max(0,active[0]-int(rate*.008)):min(len(samples),active[-1]+int(rate*.04))]
    if len(samples)/rate > 2:
        raise ValueError(f'{name}: source exceeds short effect budget')
    samples *= .72/max(abs(samples))
    sf.write(out/f'{name}.wav', samples, rate, subtype='PCM_16')
    print(name, f'{len(samples)/rate:.3f}s', rate)
