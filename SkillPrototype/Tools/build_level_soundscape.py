"""Render the original Blade Lab level music and air bed as stereo, loop-ready Ogg files."""
from argparse import ArgumentParser
from array import array
from math import cos, exp, pi, sin, sqrt
from pathlib import Path
from random import Random
import shutil
import subprocess


RATE = 32000
BEAT = .95
FRAMES = round(64 * BEAT * RATE)
TAU = 2 * pi

HILLS = (
    ((45, 52, 59, 64), ((.2, 69), (2.4, 71))),
    ((41, 48, 55, 60), ((1.5, 67),)),
    ((48, 55, 62, 64), ((.5, 64), (2.8, 67))),
    ((43, 50, 57, 62), ()),
    ((45, 52, 59, 64), ((.7, 69), (2.6, 76))),
    ((40, 47, 54, 59), ((1.9, 71),)),
    ((41, 48, 55, 64), ((.6, 67), (2.7, 64))),
    ((43, 50, 57, 62), ()),
    ((45, 52, 59, 64), ((.7, 62), (2.3, 64))),
    ((48, 55, 62, 67), ((1.5, 67),)),
    ((42, 49, 57, 62), ((.4, 69), (2.9, 66))),
    ((41, 48, 55, 60), ()),
    ((45, 52, 60, 64), ((.9, 64), (2.4, 69))),
    ((40, 47, 54, 59), ((1.8, 71),)),
    ((41, 48, 55, 64), ((.5, 67), (2.8, 64))),
    ((43, 50, 57, 62), ()),
)

STONE = (
    ((43, 50, 57, 62), ((.8, 67), (2.2, 69))),
    ((46, 53, 60, 65), ((1.4, 65),)),
    ((48, 55, 62, 63), ((.5, 63), (2.9, 67))),
    ((45, 52, 57, 60), ()),
    ((43, 50, 57, 62), ((.5, 62), (2.3, 67))),
    ((46, 53, 57, 60), ((1.0, 65),)),
    ((48, 55, 62, 63), ((.6, 70), (2.5, 67))),
    ((41, 48, 55, 57), ()),
    ((43, 50, 57, 62), ((.4, 60), (2.2, 62))),
    ((46, 53, 60, 65), ((1.2, 65),)),
    ((44, 51, 58, 63), ((.65, 63), (2.8, 70))),
    ((48, 55, 60, 67), ()),
    ((43, 50, 57, 62), ((.45, 67), (2.34, 74))),
    ((46, 53, 60, 65), ((1.2, 72),)),
    ((48, 55, 62, 63), ((.5, 70), (2.7, 67))),
    ((45, 52, 57, 60), ()),
)


def stereo(frames):
    return array("f", [0.0]) * frames, array("f", [0.0]) * frames


def note(bus, beat, key, amplitude, pan, felt):
    freqs = (1, 2.001, 3.005, 4.011, 5.020) if felt else (1, 2, 3, 4.004, 5.014)
    gains = (1, .32, .19, .08, .025) if felt else (1, .43, .20, .075, .04)
    decays = (1.0, 2.1, 3.7, 5.6, 8) if felt else (1.65, 2.9, 4.4, 7, 10)
    frequency = 440 * 2 ** ((key - 69) / 12)
    velocities = [TAU * frequency * multiplier / RATE for multiplier in freqs]
    rings = [exp(-decay / RATE) for decay in decays]
    envelopes = list(gains)
    # Short contact, gradually damped partials and a quiet second string on felt keys.
    attack = round(RATE * (.014 if felt else .009))
    count = round(RATE * (4.0 if felt else 2.65))
    tail = round(RATE * .23)
    sound = array("f", [0.0]) * count
    for i in range(count):
        sample = sum(envelopes[h] * sin(velocities[h] * i + h * .56) for h in range(5))
        if felt:
            sample += .12 * envelopes[0] * sin(velocities[0] * i * 1.0018)
        for h in range(5):
            envelopes[h] *= rings[h]
        sound[i] = amplitude * sample * min(1.0, i / attack, (count - i) / tail)
    start = round(beat * BEAT * RATE)
    # Early reflections leave the attacks centred and place the decaying notes around the listener.
    for delay, level, position in ((0, 1, pan), (.036, .13, -pan * .7),
                                   (.079, .09, pan * .8), (.153, .068, -.65), (.233, .045, .7)):
        index = start + round(RATE * delay)
        left = level * cos((position + 1) * pi / 4)
        right = level * sin((position + 1) * pi / 4)
        for i, sample in enumerate(sound):
            frame = (index + i) % FRAMES
            bus[0][frame] += left * sample
            bus[1][frame] += right * sample


def music(score, seed):
    rng = Random(seed)
    bus = stereo(FRAMES)
    for bar, (chord, melody) in enumerate(score):
        at = bar * 4
        if melody or bar in (3, 11):
            note(bus, at + .06, chord[0], .21, -.13, True)
        if bar % 4 != 3:
            note(bus, at + 1.11 + rng.uniform(-.06, .06), chord[1], .085, .24, False)
            note(bus, at + 3.18 + rng.uniform(-.07, .07), chord[2 + bar % 2], .064, -.20, False)
        for index, (beat, key) in enumerate(melody):
            note(bus, at + beat + rng.uniform(-.025, .025), key, rng.uniform(.215, .28),
                 .13 + .09 * index, True)
    return bus


def air():
    bus = stereo(FRAMES)
    rng = Random(63019)
    source = []
    low = slow = texture = 0
    for i in range(FRAMES + RATE * 2):
        noise = rng.uniform(-1, 1)
        texture += .060 * (noise - texture)
        slow += .0011 * (texture - slow)
        low += .009 * (texture - low)
        source.append(.48 * (low - slow) + .16 * (texture - low))
    # Overlap the first and last seconds to keep continuous air across repeat.
    overlap = 2 * RATE
    for i in range(FRAMES):
        sample = source[i]
        if i < overlap:
            alpha = .5 - .5 * cos(pi * i / overlap)
            sample = source[FRAMES + i] * (1 - alpha) + alpha * sample
        cycle = TAU * i / FRAMES
        breeze = .62 + .16 * sin(cycle * 3) + .15 * sin(cycle * 7 + .7)
        pan = .09 * sin(cycle * 2)
        bus[0][i] = sample * breeze * (1 + pan)
        bus[1][i] = sample * breeze * (1 - pan)
    return bus


def encode(path, ffmpeg, bus, target):
    peak = max(max(map(abs, channel)) for channel in bus)
    gain = target / peak
    samples = array("h", (round(value * gain * 32767) for pair in zip(*bus) for value in pair))
    subprocess.run([ffmpeg, "-hide_banner", "-loglevel", "error", "-y", "-f", "s16le", "-ar", str(RATE),
                    "-ac", "2", "-i", "-", "-c:a", "libvorbis", "-q:a", "5", str(path)],
                   input=samples.tobytes(), check=True)
    rms = gain * sqrt(sum(value * value for channel in bus for value in channel) / (2 * FRAMES))
    print(f"{path.name}: {FRAMES / RATE:.1f} s, peak {target:.3f}, RMS {rms:.4f}")


if __name__ == "__main__":
    parser = ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path)
    parser.add_argument("--ffmpeg", default=shutil.which("ffmpeg"))
    args = parser.parse_args()
    if args.ffmpeg is None:
        from imageio_ffmpeg import get_ffmpeg_exe
        args.ffmpeg = get_ffmpeg_exe()
    args.output.mkdir(parents=True, exist_ok=True)
    encode(args.output / "HillsAtDawn.ogg", args.ffmpeg, music(HILLS, 51170), .52)
    encode(args.output / "StoneAndRain.ogg", args.ffmpeg, music(STONE, 8187), .52)
    encode(args.output / "CourtyardAir.ogg", args.ffmpeg, air(), .24)
