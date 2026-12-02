#!/usr/bin/env python3
"""Synthesises AVALeaderboard's sound effects and tunes into ../src/AVALeaderboard/Sounds as 16-bit mono WAV.

Nothing is sampled: every effect is built here from square, triangle and
noise voices, and the tunes are new compositions. Run it from anywhere:
    python3 tools/make_sounds.py
"""
import math
import os
import random
import struct
import wave

RATE = 22050
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "src", "AVALeaderboard", "Sounds")
RNG = random.Random(2026)


def write(name, samples, volume=0.7):
    peak = max(1e-9, max(abs(s) for s in samples))
    with wave.open(os.path.join(OUT, name), "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(RATE)
        w.writeframes(b"".join(struct.pack("<h", int(s / peak * volume * 32767)) for s in samples))


def voice(kind, phase):
    p = phase % 1.0
    if kind == "square":
        return 1.0 if p < 0.5 else -1.0
    if kind == "pulse":
        return 1.0 if p < 0.25 else -1.0
    if kind == "tri":
        return 4 * p - 1 if p < 0.5 else 3 - 4 * p
    if kind == "saw":
        return 2 * p - 1
    return RNG.uniform(-1, 1)


def tone(seconds, f0, f1=None, kind="square", attack=0.004, release=1.0, vibrato=0.0, vib_rate=8.0, gain=1.0):
    """A note gliding from f0 to f1 (exponentially), with a short attack and a shaped decay."""
    n = int(RATE * seconds)
    f1 = f1 or f0
    out, phase, held = [], 0.0, 0.0
    for i in range(n):
        t = i / RATE
        f = f0 * (f1 / f0) ** (i / max(1, n - 1))
        if vibrato:
            f *= 1 + vibrato * math.sin(2 * math.pi * vib_rate * t)
        phase += f / RATE
        if kind == "noise":
            # Noise re-sampled at the voice's rate: a lower 'pitch' sounds rougher.
            if int(phase) != int(phase - f / RATE):
                held = RNG.uniform(-1, 1)
            s = held
        else:
            s = voice(kind, phase)
        env = min(1.0, t / attack) * (1 - i / n) ** release
        out.append(s * env * gain)
    return out


def silence(seconds):
    return [0.0] * int(RATE * seconds)


def cat(*parts):
    out = []
    for p in parts:
        out.extend(p)
    return out


def mix(*parts):
    n = max(len(p) for p in parts)
    out = [0.0] * n
    for p in parts:
        for i, v in enumerate(p):
            out[i] += v
    return out


NOTES = {"C": 0, "D": 2, "E": 4, "F": 5, "G": 7, "A": 9, "B": 11}


def hz(note):
    n = NOTES[note[0]]
    rest = note[1:]
    while rest and rest[0] in "#b":
        n += 1 if rest[0] == "#" else -1
        rest = rest[1:]
    return 440.0 * 2 ** ((12 * (int(rest) + 1) + n - 69) / 12)


def tune(bpm, lead, bass, kind="pulse"):
    """Two voices: a lead and a bass line, as (note, beats) lists; '-' is a rest."""
    beat = 60.0 / bpm

    def line(notes, k, gain, release):
        out = []
        for note, beats in notes:
            d = beats * beat
            out.extend(silence(d) if note == "-" else tone(d, hz(note), kind=k, release=release, gain=gain))
        return out

    return mix(line(lead, kind, 0.55, 0.6), line(bass, "tri", 0.6, 0.3))


def applause(seconds, density):
    """Many hands: short noise claps scattered at random, swelling and fading."""
    n = int(RATE * seconds)
    out = [0.0] * n
    for _ in range(int(seconds * density)):
        start = RNG.randrange(0, n - 2000)
        clap = tone(0.02 + RNG.random() * 0.02, RNG.uniform(1200, 4000), None, "noise", attack=0.001, release=2.5, gain=RNG.uniform(0.3, 1))
        env = math.sin(math.pi * start / n) ** 0.6
        for i, v in enumerate(clap):
            if start + i < n:
                out[start + i] += v * env
    return out


def main():
    os.makedirs(OUT, exist_ok=True)
    write("Select.wav", tone(0.035, 1300, 1200, "pulse", release=1.2), 0.3)
    write("Swing.wav", tone(0.3, 300, 1400, "noise", attack=0.15, release=0.8), 0.3)
    # The strike: a driver's crack, an iron's click, a putter's tap.
    write("Drive.wav", cat(mix(tone(0.03, 3000, 2000, "noise", release=1.5), tone(0.05, 1400, 900, "square", release=2, gain=0.5)), tone(0.35, 900, 3000, "noise", attack=0.05, release=1.0, gain=0.25)), 0.7)
    write("Iron.wav", cat(mix(tone(0.02, 4000, 3000, "noise", release=1.5), tone(0.04, 2200, 1800, "tri", release=1.5, gain=0.6)), tone(0.3, 700, 2200, "noise", attack=0.05, release=1.0, gain=0.2)), 0.6)
    write("Putt.wav", mix(tone(0.05, 1800, 1700, "tri", release=2), tone(0.03, 900, 800, "square", release=2, gain=0.3)), 0.45)
    # Where it lands: turf, water, sand, a tree.
    write("Land.wav", tone(0.08, 220, 120, "noise", release=1.8), 0.4)
    write("Splash.wav", mix(tone(0.5, 2500, 500, "noise", attack=0.01, release=0.8), tone(0.25, 300, 120, "tri", release=1.2, gain=0.4)), 0.55)
    write("Sand.wav", tone(0.25, 5000, 2500, "noise", attack=0.01, release=1.2), 0.35)
    write("Tree.wav", cat(tone(0.05, 600, 400, "square", release=1.6), silence(0.05), tone(0.2, 3000, 1500, "noise", release=1.2, gain=0.5)), 0.5)
    # The cup: a hollow rattle.
    write("Cup.wav", cat(*[tone(0.04, f, f * 0.9, "tri", release=1.4) for f in (900, 1100, 800, 1000)], tone(0.12, 700, 600, "tri", release=1.6)), 0.5)
    write("Applause.wav", applause(2.2, 260), 0.45)
    write("Bogey.wav", cat(tone(0.18, hz("E4"), kind="tri", release=0.5), tone(0.35, hz("C4"), kind="tri", release=0.8)), 0.4)
    write("Penalty.wav", cat(tone(0.15, hz("A3"), kind="square", release=0.4), tone(0.3, hz("F3"), kind="square", release=0.8)), 0.4)

    # Tunes, written for this game. A birdie or better: a bright little phrase over applause.
    phrase = tune(160, [("C5", 0.5), ("E5", 0.5), ("G5", 0.5), ("C6", 1.5)], [("C3", 1), ("G2", 1), ("C3", 1)], kind="pulse")
    write("Birdie.wav", mix(phrase, [v * 0.5 for v in applause(2.4, 300)]), 0.6)
    # The round over: a stroll home.
    write("RoundOver.wav", tune(112,
        [("G4", 0.5), ("A4", 0.5), ("B4", 0.5), ("D5", 1), ("B4", 0.5), ("C5", 0.5), ("A4", 0.5), ("G4", 2)],
        [("G2", 1), ("D3", 1), ("C3", 1), ("D3", 1), ("G2", 2)], kind="tri"), 0.6)
    print("sounds written to", os.path.normpath(OUT))


if __name__ == "__main__":
    main()
