"""Edit the credited raw recordings to short mono WAVs and a stereo audition reel."""
from argparse import ArgumentParser
from array import array
from dataclasses import dataclass
from functools import lru_cache
from math import cos, floor, pi, sin, sqrt, tanh
from pathlib import Path
import shutil
import subprocess
import wave


RATE = 48000


@dataclass(frozen=True)
class Layer:
    file: str
    start: float
    length: float
    gain: float = 1
    offset: float = 0
    speed: float = 1
    highpass: float = 50
    lowpass: float = 14000


def nearby(file, start, gain=1, speed=1, length=.18, offset=0, highpass=55, lowpass=13000):
    return Layer(file, start, length, gain, offset, speed, highpass, lowpass)


def gel(number, start, **kwargs):
    return nearby(f"impsplat/impactsplat{number:02}.mp3.flac", start, **kwargs)


def wood(number, start, crack=False, **kwargs):
    file = f"wood_impact/{'crack' if crack else 'impactwood'}{number:02}.mp3.flac"
    return nearby(file, start, **kwargs)


def recipes():
    # Each variant uses a different transient or a different recording; the engine adds small pitch/gain changes.
    sword = [nearby("sword.wav", .055, length=.27), nearby("bamboo.wav", .165, length=.28),
             nearby("tube.wav", .28, length=.30), nearby("rope.wav", .24, length=.34)]
    wood_taps = [(1, .191), (7, .131), (9, .099)]
    wood_cracks = [(1, .291), (2, .12), (7, .156)]
    wets = [(1, .078), (3, .189), (6, .032)]
    rinses = [.45, .95, 1.25]
    pistol = [.273, 2.797, 4.048]
    rifle = [.339, 2.296, 7.681]

    def sway(layer, gain=1, speed=1, offset=0, highpass=90, lowpass=12500):
        return Layer(layer.file, layer.start, layer.length, gain, offset, speed, highpass, lowpass)

    return {
        "Horizontal": (.58, [[sway(sword[i]), sway(sword[3], .29, 1.14, .011, 150)] for i in (0, 1, 2)]),
        "Vertical": (.66, [[sway(sword[i], 1, .85, lowpass=9600), sway(sword[3], .45, .83, .026, 96, 6400)] for i in (1, 2)]),
        "Thrust": (.56, [[sway(sword[i], 1, 1.44, highpass=480), sway(sword[2], .23, 1.66, .017, 620)] for i in (0, 1)]),
        "Wave": (.68, [[sway(sword[3], 1, speed, highpass=75), sway(sword[2], .54, 1.35, .042, 160),
                        nearby("suction.wav", at, .19, .57, .19, .125, 145, 3200)] for speed, at in ((.76,.45),(.83,.95))]),
        "SpinTurn": (.57, [[sway(sword[3], .78, 1.26), sway(sword[i], .59, 1.11, .048, 120)] for i in (0, 1, 2)]),
        "SpinSlam": (.78, [[wood(n,t,crack=True,length=.27), nearby("report.wav", .018,.32,.76,.32,.016,55,270),
                             nearby("punch.wav", .027,.32,.72,.18,.008,65,950)] for n,t in wood_cracks]),
        "WoodLight": (.62, [[wood(n,t,length=.17), wood(3,.155,crack=True,gain=.21,length=.103,offset=.025,highpass=1100)] for n,t in wood_taps]),
        "WoodHeavy": (.73, [[wood(n,t,crack=True,length=.23), wood(7,.13,gain=.65,speed=.79,length=.21,offset=.005,lowpass=2500),
                             nearby("punch.wav",.025,.38,.74,.16,.006,65,1250)] for n,t in wood_cracks]),
        "GelLight": (.57, [[gel(n,t,length=.20,speed=.97,lowpass=4400), nearby("splash.wav",.058,.23,.94,.17,.024,275,4700)] for n,t in wets]),
        "GelHeavy": (.72, [[gel(n,t,length=.27,speed=.81,lowpass=9200), nearby("punch.wav",.024,.36,.80,.14,.008,50,1100),
                            nearby("splash.wav",.065,.19,.88,.19,.050,235,9200)] for n,t in wets]),
        "BodyLight": (.60, [[nearby("punch.wav",.027,1,speed,.17,0,65,7100),
                             nearby("rope.wav",.279,.20,1.35,.16,.026,350,4900)] for speed in (1.08,1.17)]),
        "BodyHeavy": (.75, [[nearby("punch.wav",.025,1,speed,.24,0,58,6900),
                             wood(n,t,gain=.27,speed=.76,length=.17,offset=.007,lowpass=2900)] for speed,(n,t) in zip((.78,.89),wood_taps)]),
        "BulletWood": (.57, [[wood(n,t,crack=True,speed=1.11,length=.112,highpass=330,lowpass=5700),
                              wood(7,.131,gain=.37,speed=1.03,length=.11,offset=.005,lowpass=2700)] for n,t in wood_cracks]),
        "PistolShot": (.79, [[nearby("sounds/cz.wav",t,.91,1.02,.225,0,72,7600),
                               nearby("report.wav",.022,.24,1.14,.24,.011,72,365),
                               nearby("bolt.wav",.345,.16,1.12,.11,.019,400,6350)] for t in pistol]),
        "MachineShot": (.73, [[nearby("sounds/sks.wav",t,.84,1.10,.120,0,115,7300),
                               nearby("reload-assaultriflereload1_0.wav",.267,.28,1.20,.085,.012,500,6200),
                               nearby("report.wav",.022,.22,1.33,.16,.006,93,460)] for t in rifle]),
        "PistolRemove": (.47, [[nearby("reload-gunreload1.wav",.139,1,speed,.22,0,190,10700)] for speed in (.91,1.06)]),
        "PistolSeat": (.56, [[nearby("load.wav",.515,1,1.06,.168,0,125,12100),
                              nearby("reload-gunreload1.wav",1.265,.38,1.17,.149,.012,145,8000)],
                             [nearby("reload-gunreload1.wav",1.265,1,1.12,.21,0,120,11100)]]),
        "PistolReady": (.51, [[nearby("bolt.wav",t,1,1.02,.118,0,165,4800),
                               nearby("load.wav",.514,.21,.86,.11,.009,180,2900)] for t in (.068,.318)]),
        "MachineRemove": (.54, [[nearby("reload-assaultriflereload1_0.wav",.212,1,speed,.245,0,94,10500)] for speed in (.84,.93)]),
        "MachineSeat": (.61, [[nearby("reload-assaultriflereload1_0.wav",1.216,1,speed,.23,0,85,12300),
                                nearby("load.wav",.514,.26,.78,.14,.017,103,8100)] for speed in (.93,1.04)]),
        "MachineReady": (.59, [[nearby("reload-shotguncock_0.wav",t,1,1.20,.18,0,220,11900)] for t in (.130,.185)]),
        "SlimeHop": (.54, [[nearby("suction.wav",t,.67,1.22,.15,0,260,7600), gel(n,p,gain=.43,length=.135,speed=1.22,offset=.022,lowpass=4300)]
                            for t,(n,p) in zip(rinses,wets)]),
        "SlimeLand": (.57, [[gel(n,t,length=.172,speed=.95,lowpass=4600),
                             wood(7,.136,gain=.16,length=.13,speed=.91,lowpass=1900)] for n,t in wets]),
        "SlimeWarn": (.59, [[nearby("suction.wav",t,1,.68,.36,0,145,4000), sway(sword[3],.26,.58,.012,85,4600)] for t in rinses]),
        "SlimeRush": (.64, [[sway(sword[i],1,.92,highpass=105,lowpass=9200),
                             gel(6,.035,gain=.24,length=.17,speed=.86,offset=.052,lowpass=5300)] for i in (1,3)]),
        "SlimeSpit": (.64, [[nearby("splash.wav",t,1,1.20,.23,0,235,12600),
                             nearby("suction.wav",p,.52,1.19,.16,.016,195,9500)] for t,p in ((.057,.45),(.557,.95))]),
        "GooImpact": (.60, [[gel(n,t,length=.25,speed=1.03,lowpass=8200),
                             nearby("splash.wav",.066,.40,1.08,.23,.017,115,11600)] for n,t in wets]),
        "SlimeDefeat": (.70, [[gel(n,t,length=.25,speed=.69,lowpass=7700), nearby("suction.wav",p,.35,.59,.26,.111,145,6900),
                               nearby("splash.wav",.067,.24,.77,.20,.206,190,8000)] for (n,t),p in zip(wets,rinses)]),
    }


def biquad(values, frequency, highpass):
    omega = 2 * pi * frequency / RATE
    cosine = cos(omega)
    alpha = sin(omega) / sqrt(2)
    base = (1 + cosine if highpass else 1 - cosine) / (2 * (1 + alpha))
    middle = (-2 if highpass else 2) * base
    a1, a2 = -2 * cosine / (1 + alpha), (1 - alpha) / (1 + alpha)
    x1 = x2 = y1 = y2 = 0.0
    for index, value in enumerate(values):
        sample = base * (value + x2) + middle * x1 - a1 * y1 - a2 * y2
        x2, x1, y2, y1 = x1, value, y1, sample
        values[index] = sample


def write_wave(file, channels, samples):
    pcm = array("h", (round(max(-1, min(1, x)) * 32767) for x in samples))
    with wave.open(str(file), "wb") as output:
        output.setparams((channels, 2, RATE, 0, "NONE", "not compressed"))
        output.writeframes(pcm.tobytes())


def tighten_attack(cue, mix):
    # The blade motion cues have a predictable lead into their accent; launch cues start on the frame.
    head = {"Horizontal": .065, "Vertical": .065, "Thrust": .055, "Wave": .05, "SpinTurn": .045,
            "SlimeRush": .05, "SlimeHop": .045, "SlimeSpit": .065}.get(cue)
    if head is None:
        return mix
    energy = [sum(sample * sample for sample in mix[i:i + 240]) for i in range(0, len(mix), 240)]
    peak = energy.index(max(energy)) * 240
    shift = max(0, peak - round(head * RATE))
    trimmed = mix[shift:]
    for i in range(min(130, len(trimmed))):
        trimmed[i] *= i / 130
    return trimmed


def master(cue, mix, target):
    # Let blade air and wood texture stay audible while rounding the sharpest mechanical/wet accents.
    cutoff, attack = {
        "BulletWood": (5400, .0024), "PistolReady": (5200, .0032), "PistolShot": (6300, .0024),
        "MachineShot": (5900, .0027), "MachineSeat": (5900, .0025), "MachineReady": (5700, .0025),
        "GelLight": (4500, .0028), "GelHeavy": (4800, .0028), "GooImpact": (4600, .0031),
        "SlimeLand": (5500, .0032), "SlimeDefeat": (5300, .0032),
    }.get(cue, (7600, .0020))
    biquad(mix, cutoff, False)
    rise = round(RATE * attack)
    for i in range(min(rise, len(mix))):
        mix[i] *= .5 - .5 * cos(pi * i / rise)
    for i in range(min(120, len(mix))):
        mix[-1-i] *= .5 - .5 * cos(pi * i / 120)
    peak = max(map(abs, mix))
    if peak < .015:
        raise ValueError(f"Silent sample {cue}")
    # Reserve space for music and several simultaneous effects. Compression rounds the peaks
    # without bringing up layer tails as aggressively as hard peak normalization.
    gain = .81 * target / peak
    return [tanh(sample * gain) for sample in mix]


def make_bank(source, output, ffmpeg):
    output.mkdir(parents=True, exist_ok=True)

    @lru_cache(maxsize=None)
    def load(file):
        result = subprocess.check_output([ffmpeg, "-v", "error", "-i", str(source / file), "-f", "f32le",
                                          "-ar", str(RATE), "-ac", "1", "-"])
        return array("f", result)

    voices = {}
    for cue, (level, variants) in recipes().items():
        for index, layers in enumerate(variants, 1):
            mix = [0.0] * round(RATE * max(layer.offset + layer.length / layer.speed for layer in layers))
            for layer in layers:
                samples = load(layer.file)
                first = round(layer.start * RATE)
                count = min(round(layer.length * RATE), len(samples) - first - 1)
                part = samples[first:first + count + 1]
                stretch = [part[k] * (1 - fraction) + part[k + 1] * fraction
                           for i in range(int(count / layer.speed))
                           for k in [floor(i * layer.speed)] for fraction in [i * layer.speed - k]]
                biquad(stretch, layer.highpass, True)
                biquad(stretch, layer.lowpass, False)
                peak = max(map(abs, stretch))
                for i, sample in enumerate(stretch):
                    fade = min(1, (i + 1) / 90, (len(stretch) - i) / 1600)
                    mix[round(layer.offset * RATE) + i] += fade * layer.gain * sample / max(peak, .04)
            output_audio = master(cue, tighten_attack(cue, mix), level)
            write_wave(output / f"{cue}-{index}.wav", 1, output_audio)
            voices[cue, index] = output_audio
    return voices


def audition_mix(voices):
    # An A/B-friendly series of short encounters, ending with the three reload contacts and wet creature cues.
    events = [(0, "Horizontal", 1, .60), (.092, "WoodLight", 1, .67), (.8, "Vertical", 1, .65),
              (.88, "WoodHeavy", 1, .71), (1.65, "Thrust", 1, .60), (1.73, "GelLight", 1, .65),
              (2.43, "Wave", 1, .65), (2.76, "GelHeavy", 1, .66), (3.53, "SpinTurn", 1, .58),
              (4.25, "SpinTurn", 2, .54), (4.98, "SpinSlam", 1, .72), (5.95, "PistolShot", 1, .82),
              (6.35, "PistolShot", 2, .79), (6.62, "BulletWood", 2, .53), (7.19, "PistolRemove", 1, .64),
              (7.78, "PistolSeat", 2, .64), (8.01, "PistolReady", 1, .62), (9.15, "MachineRemove", 1, .65),
              (9.92, "MachineSeat", 2, .66), (10.15, "MachineReady", 1, .68), (11.50, "SlimeHop", 1, .57),
              (11.87, "SlimeLand", 1, .57), (12.32, "SlimeWarn", 1, .65), (12.98, "SlimeRush", 1, .68),
              (13.21, "BodyHeavy", 1, .67), (13.80, "SlimeWarn", 2, .58), (14.36, "SlimeSpit", 1, .62),
              (14.75, "GooImpact", 1, .59), (15.32, "GelHeavy", 2, .66), (15.45, "SlimeDefeat", 2, .66)]
    events += [(8.50 + shot * .090, "MachineShot", 1 + shot % 3, .60) for shot in range(6)]
    stereo = [0.0] * (17 * RATE * 2)
    for at, cue, take, volume in events:
        pan = -.37 if cue in ("SlimeRush", "SlimeHop", "SlimeLand") else .34 if cue.startswith("Slime") else 0
        left, right = cos((pan + 1) * pi / 4), sin((pan + 1) * pi / 4)
        start = round(at * RATE) * 2
        for i, sample in enumerate(voices[cue, take]):
            stereo[start + 2 * i] += sample * volume * left
            stereo[start + 2 * i + 1] += sample * volume * right
    return stereo


def load_reference(folder):
    clips = {}
    for cue, (_, variants) in recipes().items():
        for index in range(1, len(variants) + 1):
            with wave.open(str(folder / f"{cue}-{index}.wav"), "rb") as wav:
                if (wav.getnchannels(), wav.getsampwidth(), wav.getframerate()) != (1, 2, RATE):
                    raise ValueError(f"Invalid A/B reference format: {cue}-{index}")
                clips[cue, index] = [value / 32768 for value in array("h", wav.readframes(wav.getnframes()))]
    return clips


def compare(file, before, after):
    # Match integrated RMS across the identical sequence of events, including the same pauses.
    def rms(samples):
        return sqrt(sum(sample * sample for sample in samples) / len(samples))

    before_level, after_level = rms(before), rms(after)
    target = min(before_level, after_level)
    combined = ([sample * target / before_level for sample in before] + [0.0] * RATE * 2
                + [sample * target / after_level for sample in after])
    write_wave(file, 2, combined)


if __name__ == "__main__":
    parser = ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("reel", type=Path)
    parser.add_argument("--ffmpeg", default=shutil.which("ffmpeg"))
    parser.add_argument("--reference", type=Path, help="Original WAV bank for the level-matched comparison")
    parser.add_argument("--comparison", type=Path, help="Write a reel with the original first and the remaster second")
    arguments = parser.parse_args()
    if bool(arguments.reference) != bool(arguments.comparison):
        parser.error("--reference and --comparison must be used together")
    if arguments.ffmpeg is None:
        from imageio_ffmpeg import get_ffmpeg_exe
        arguments.ffmpeg = get_ffmpeg_exe()
    reference = load_reference(arguments.reference) if arguments.reference else None
    remaster = audition_mix(make_bank(arguments.source, arguments.output, arguments.ffmpeg))
    write_wave(arguments.reel, 2, remaster)
    if reference is not None:
        compare(arguments.comparison, audition_mix(reference), remaster)
