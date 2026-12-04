"""
Builds every sound effect and music track of the game from real recordings (CC0 / public domain / free to use),
replacing the old synthesised sounds of make_sounds.py. The monsters' voices (the user's own recordings) are not
touched.

    python3 -I GameTools/make_audio.py [--cache DIR] [name ...]

Sources are downloaded once into the cache (default GameTools/out/audio_src) and listed in Game/CREDITS.md.
Effects go to Game/Assets/Resources/Audio/<name>.ogg (mono), music to Game/Assets/Resources/Music/<name>.ogg
(stereo). Each effect is matched to the loudness of the clip it replaces (GameTools/audio_levels.json) so the mix
stays where it was.
"""
import json
import os
import subprocess
import sys
import time
import urllib.parse
import zipfile

import numpy as np
from scipy import signal

SR = 44100
HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, ".."))
SFX_OUT = os.path.join(ROOT, "Game", "Assets", "Resources", "Audio")
MUS_OUT = os.path.join(ROOT, "Game", "Assets", "Resources", "Music")
CREDITS = os.path.join(ROOT, "Game", "CREDITS.md")
LEVELS = json.load(open(os.path.join(HERE, "audio_levels.json")))
KEEP = {"pig_voice", "yang_voice_1", "yang_voice_2", "yang_voice_3", "birth", "scream"}   # the user's recordings
RETIRED = {"scratch"}                                                                       # no longer used

OGA = "https://opengameart.org"
OGF = OGA + "/sites/default/files/"
COMMONS_UA = "JeongHouseSoundSearch/1.0 (game asset research)"


def oga(slug, title, author, files, license="CC0"):
    return dict(page=f"{OGA}/content/{slug}", title=title, author=author, license=license, urls=[OGF + f for f in files])


SOURCES = {
    "50-rpg-sound-effects": oga("50-rpg-sound-effects", "50 RPG sound effects", "Kenney", ["RPGsounds_Kenney.zip"]),
    "51-ui-sound-effects-buttons-switches-and-clicks": oga("51-ui-sound-effects-buttons-switches-and-clicks", "51 UI sound effects", "Kenney", ["UI_SFX_Set.zip"]),
    "75-cc0-breaking-falling-hit-sfx": oga("75-cc0-breaking-falling-hit-sfx", "75 CC0 breaking / falling / hit sfx", "rubberduck", ["sfx_breaking_and_falling.zip"]),
    "100-cc0-metal-and-wood-sfx": oga("100-cc0-metal-and-wood-sfx", "100 CC0 metal and wood SFX", "rubberduck", ["100-CC0-wood-metal-SFX.zip"]),
    "100-cc0-sfx": oga("100-cc0-sfx", "100 CC0 SFX", "rubberduck", ["100-CC0-SFX_0.zip"]),
    "100-cc0-sfx-2": oga("100-cc0-sfx-2", "100 CC0 SFX #2", "rubberduck", ["sfx_100_v2.zip"]),
    "80-cc0-rpg-sfx": oga("80-cc0-rpg-sfx", "80 CC0 RPG SFX", "rubberduck", ["80-CC0-RPG-SFX_0.zip"]),
    "80-cc0-creature-sfx": oga("80-cc0-creature-sfx", "80 CC0 creature SFX", "rubberduck", ["80-CC0-creature-SFX_0.zip"]),
    "40-cc0-water-splash-slime-sfx": oga("40-cc0-water-splash-slime-sfx", "40 CC0 water / splash / slime SFX", "rubberduck", ["water-splash-slime-sfx.zip"]),
    "30-cc0-sfx-loops": oga("30-cc0-sfx-loops", "30 CC0 SFX loops", "rubberduck", ["sfx_loops.zip"]),
    "35-wooden-crackshitsdestructions": oga("35-wooden-crackshitsdestructions", "35 wooden cracks/hits/destructions", "qubodup", ["independent_nu_ljudbank-wood_crack_hit_destruction.7z"]),
    "door-open-door-close-set": oga("door-open-door-close-set", "Door Open, Door Close Set", "qubodup", ["qubodup-DoorSet.7z"]),
    "door-open-door-close": oga("door-open-door-close", "Door open, door close", "qubodup", ["door.7z"]),
    "rain-loopable": oga("rain-loopable", "Rain (loopable)", "Ylmir", ["Rain%20OGG.zip"]),
    "rain-long-thunder": oga("rain-long-thunder", "Rain + Long Thunder", "WuxiaScrub", ["rain-thunder.ogg"]),
    "fireplace-sound-loop": oga("fireplace-sound-loop", "Fireplace Sound loop", "PagDev", ["fire.wav"]),
    "ticking-clock": oga("ticking-clock", "Ticking clock", "bart", ["ticking_clock.wav"]),
    "dripping-water-loop": oga("dripping-water-loop", "Dripping water loop", "qubodup", ["atmosbasement.mp3_.flac"]),
    "fridge-loop-1": oga("fridge-loop-1", "Fridge Loop 1", "Kresiek The Furry", ["amb_fridge_loop_1.wav"]),
    "15-vocal-male-strainhurtpainjump-sounds": oga("15-vocal-male-strainhurtpainjump-sounds", "15 vocal male strain/hurt/pain/jump sounds", "qubodup", ["slightscreams.7z"]),
    "7-eating-crunches": oga("7-eating-crunches", "7 Eating Crunches", "StarNinjas", ["crunch_-_tito.zip"]),
    "fleshy-bone-breaksnap-sfx": oga("fleshy-bone-breaksnap-sfx", "Fleshy Bone Break/Snap SFX", "Zane Little Music", ["wet_breaks.zip"]),
    "squeaky-rat": oga("squeaky-rat", "Squeaky Rat", "qubodup", ["qubodupSqueakyRat.7z"]),
    "swishes-sound-pack": oga("swishes-sound-pack", "Swishes Sound Pack", "artisticdude", ["swishes.zip"]),
    "glass-break": oga("glass-break", "Glass Break", "TinyWorlds", ["glass_breaking.wav"]),
    "jump-landing": oga("jump-landing", "Jump Landing", "Macro", ["Jump%201.wav", "Jump%202.wav", "Jump%203.wav"]),
    "chain-winch-sounds": oga("chain-winch-sounds", "Chain winch sounds", "bart", ["winch.zip"]),
    "sound-effects-pack": oga("sound-effects-pack", "Sound Effects Pack", "OwlishMedia", ["Owlish%20Media%20Sound%20Effects.zip"]),
    "202-more-sound-effects": oga("202-more-sound-effects", "202 More Sound Effects", "OwlishMedia", ["MoreSounds.zip"]),
    "tree-creaking": oga("tree-creaking", "Tree Creaking", "AntumDeluge", ["tree_creak.flac"]),
    "thwack-sounds": oga("thwack-sounds", "Thwack Sounds", "AntumDeluge", ["thwack-1.0.zip"]),
    "battle-sound-effects": oga("battle-sound-effects", "Battle Sound Effects (bow)", "artisticdude / Ogrebane", ["battle_sound_effects_0.zip"], "CC0, chosen from the offered licenses"),
    "footsteps-0": oga("footsteps-0", "Footsteps", "GboxMikeFozzy", [f"0{i}-footstep{'_0' if i == 1 else ''}.ogg" for i in range(1, 7)]),
    "horror-atmosphere": oga("horror-atmosphere", "Post Apocalyptic Wastelands [Loop Ready]", "Juhani Junkala (SubspaceAudio)",
                             ["Juhani%20Junkala%20-%20Post%20Apocalyptic%20Wastelands%20%5BLoop%20Ready%5D.ogg"]),
    "eyes-in-the-shadows": oga("eyes-in-the-shadows", "Eyes in the Shadows", "Tsorthan Grove", ["eyes_in_the_shadows_loop.flac"]),
    "the-free-firearm-sound-library": oga("the-free-firearm-sound-library", "The Free Firearm Sound Library", "bart (The Free Firearm Sound Library team)", ["Prepared%20SFX%20Library.7z"]),
    "gunshot-sounds": oga("gunshot-sounds", "Gunshot Sounds", "Tabasco", ["sounds.zip"]),
    "shotgun-reload-sound-effects": oga("shotgun-reload-sound-effects", "Shotgun Reload Sound effects", "zer0_sol", ["shotgunsounds.zip"]),
    "commons": dict(page="https://commons.wikimedia.org/", title="Wikimedia Commons", author="", license="", urls=[]),
    "uiowa": dict(page="https://theremin.music.uiowa.edu/MISpiano.html", title="University of Iowa Musical Instrument Samples: Steinway piano",
                  author="University of Iowa Electronic Music Studios", license="free to use for any project, without restrictions", urls=[]),
}

COMMONS = {   # file name on Commons -> (author, license)
    "Howling wind.ogg": ("Tvabutzku1234", "CC0"),
    "Thunder and rain on a v.ogg": ("ezwa", "Public domain"),
    "Church bells - Leverkusen, 2007.oga": ("natalie", "Public domain"),
    "Erik Satie - gymnopedies - la 1 ere. lent et douloureux.ogg": ("Robin Alciatore (piano), Erik Satie", "Public domain"),
}

USED = set()


# ====================================================================== fetching

def fetch(key):
    cache = CACHE
    s = SOURCES[key]
    d = os.path.join(cache, key)
    os.makedirs(d, exist_ok=True)
    for url in s["urls"]:
        name = urllib.parse.unquote(url.split("/")[-1])
        out = os.path.join(d, name)
        if not os.path.exists(out) or os.path.getsize(out) == 0:
            subprocess.run(["curl", "-sL", "-m", "600", "-o", out, url], check=True)
        x = os.path.join(d, "x")
        if os.path.isdir(x) and os.listdir(x) and name.lower().endswith((".zip", ".7z")):
            continue
        if name.lower().endswith(".zip"):
            with zipfile.ZipFile(out) as z:
                for m in z.namelist():
                    if ".." not in m and not m.startswith("/"):
                        z.extract(m, x)
        elif name.lower().endswith(".7z"):
            import py7zr
            with py7zr.SevenZipFile(out, "r") as z:
                z.extract(path=x, targets=[n for n in z.getnames() if ".." not in n and not n.startswith("/")])


def src(key, rel):
    """Path of a file of a source (inside its archive when it has one)."""
    USED.add(key)
    if key == "commons":
        return commons_file(rel)
    if key == "uiowa":
        return piano_file(rel)
    fetch(key)
    for p in (os.path.join(CACHE, key, "x", rel), os.path.join(CACHE, key, rel)):
        if os.path.exists(p):
            return p
    raise FileNotFoundError(f"{key}: {rel}")


def commons_file(name):
    d = os.path.join(CACHE, "commons")
    os.makedirs(d, exist_ok=True)
    local = os.path.join(d, name.replace(",", "_").replace("'", "_"))
    if not os.path.exists(local) or os.path.getsize(local) < 20000:
        url = "https://commons.wikimedia.org/wiki/Special:FilePath/" + urllib.parse.quote(name.replace(" ", "_"))
        time.sleep(5)
        subprocess.run(["curl", "-sL", "-m", "600", "-A", COMMONS_UA, "-o", local, url], check=True)
    USED.add("commons:" + name)
    return local


def piano_file(note):
    d = os.path.join(CACHE, "uiowa")
    os.makedirs(d, exist_ok=True)
    local = os.path.join(d, f"Piano.{note}.aiff")
    if not os.path.exists(local):
        url = "https://theremin.music.uiowa.edu/sound%20files/MIS/Piano_Other/piano/" + f"Piano.{note}.aiff"
        subprocess.run(["curl", "-sL", "-m", "300", "-o", local, url], check=True)
    return local


# ====================================================================== processing

def load(path, stereo=False):
    r = subprocess.run(["ffmpeg", "-v", "error", "-i", path, "-ac", "2" if stereo else "1", "-ar", str(SR), "-f", "f32le", "-"],
                       capture_output=True, check=True)
    x = np.frombuffer(r.stdout, np.float32).astype(np.float64)
    return x.reshape(-1, 2) if stereo else x


def S(key, rel, stereo=False):
    return load(src(key, rel), stereo)


def P(note):
    """A real Steinway note, e.g. 'ff.C1'."""
    return load(src("uiowa", note))


def cut(x, t0=0.0, t1=None):
    return x[int(t0 * SR): None if t1 is None else int(t1 * SR)]


def env(x, frame=0.01):
    a = np.abs(x) if x.ndim == 1 else np.abs(x).max(1)
    n = max(1, int(frame * SR))
    m = len(a) // n
    return a[: m * n].reshape(m, n).max(1), n


def trim(x, db=-45.0, pre=0.004, post=0.08):
    e, n = env(x, 0.002)
    if len(e) == 0 or e.max() <= 0:
        return x
    idx = np.nonzero(e > e.max() * 10 ** (db / 20))[0]
    a = max(0, idx[0] * n - int(pre * SR))
    b = min(len(x), (idx[-1] + 1) * n + int(post * SR))
    return x[a:b]


def fade(x, fin=0.002, fout=0.03):
    x = x.copy()
    a, b = min(int(fin * SR), len(x)), min(int(fout * SR), len(x))
    if a > 0:
        w = np.linspace(0, 1, a)
        x[:a] *= w[:, None] if x.ndim > 1 else w
    if b > 0:
        w = np.linspace(1, 0, b)
        x[-b:] *= w[:, None] if x.ndim > 1 else w
    return x


def filt(x, kind, f, order=2):
    sos = signal.butter(order, f, kind, fs=SR, output="sos")
    return signal.sosfilt(sos, x, axis=0)


def lp(x, f, order=2):
    return filt(x, "lowpass", f, order)


def hp(x, f, order=2):
    return filt(x, "highpass", f, order)


def pitch(x, ratio):
    """Resample: ratio > 1 is higher and shorter (like a tape sped up)."""
    n = int(len(x) / ratio)
    t = np.arange(n) * ratio
    if x.ndim == 1:
        return np.interp(t, np.arange(len(x)), x)
    return np.stack([np.interp(t, np.arange(len(x)), x[:, c]) for c in range(x.shape[1])], 1)


def db(x, g):
    return x * 10 ** (g / 20)


def mix(*parts):
    """parts: (signal, start seconds, gain dB)."""
    end = max(int(t * SR) + len(s) for s, t, g in parts)
    out = np.zeros(end)
    for s, t, g in parts:
        a = int(t * SR)
        out[a: a + len(s)] += db(s, g)
    return out


def events(x, thresh_db=-28.0, gap=0.08, min_len=0.06, pre=0.01, post=0.12):
    """Separate takes in one recording (several gasps, several steps ...)."""
    e, n = env(x, 0.005)
    on = e > e.max() * 10 ** (thresh_db / 20)
    res, i, m = [], 0, len(on)
    g = int(gap / 0.005)
    while i < m:
        if not on[i]:
            i += 1
            continue
        j, quiet = i, 0
        while j < m and quiet < g:
            quiet = 0 if on[j] else quiet + 1
            j += 1
        a = max(0, i * n - int(pre * SR))
        b = min(len(x), (j - quiet) * n + int(post * SR))
        if (b - a) / SR >= min_len:
            res.append(x[a:b])
        i = j
    return res


def loop(x, xf=0.6):
    """Crossfade the tail into the head so the clip loops seamlessly."""
    n = int(xf * SR)
    w = np.linspace(0, 1, n)
    if x.ndim > 1:
        w = w[:, None]
    y = x[:-n].copy()
    y[:n] = x[:n] * w + x[-n:] * (1 - w)
    return y


def vibrato(x, rate=0.7, depth=0.02):
    t = np.arange(len(x)) / SR
    pos = np.cumsum(1 + depth * np.sin(2 * np.pi * rate * t))
    pos = pos[pos < len(x) - 1]
    return np.interp(pos, np.arange(len(x)), x)


def active_rms(x):
    e = x if x.ndim == 1 else x.mean(1)
    fr = SR // 50
    m = len(e) // fr
    if m == 0:
        return float(np.sqrt((e ** 2).mean()))
    r = np.sqrt((e[: m * fr].reshape(m, fr) ** 2).mean(1))
    a = r[r > r.max() * 10 ** (-30 / 20)]
    return float(np.sqrt((a ** 2).mean()))


def level(name, x, rms=None, peak=0.97):
    ref = LEVELS.get(name) or LEVELS.get(name.rsplit("_", 1)[0] + "_0") or {}
    target = rms if rms is not None else ref.get("rms", 0.12)
    r = active_rms(x)
    if r > 0:
        x = x * (target / r)
    pk = np.abs(x).max()
    if pk > peak:
        x = x * (peak / pk)
    return x


# ====================================================================== writing

def write(name, x, music=False, quality=6, keep_level=False, loopclip=False):
    x = np.asarray(x, np.float64)
    if not keep_level and not music:
        x = level(name, x)
    if not loopclip and not music:
        x = fade(x, 0.002, 0.02)
    out_dir = MUS_OUT if music else SFX_OUT
    os.makedirs(out_dir, exist_ok=True)
    ch = 2 if x.ndim > 1 else 1
    pcm = np.clip(x, -1, 1).astype(np.float32).tobytes()
    path = os.path.join(out_dir, name + ".ogg")
    subprocess.run(["ffmpeg", "-v", "error", "-y", "-f", "f32le", "-ar", str(SR), "-ac", str(ch), "-i", "-",
                    "-c:a", "libvorbis", "-q:a", str(quality), path], input=pcm, check=True)
    old = os.path.join(SFX_OUT, name + ".bytes")
    if os.path.exists(old) and name not in KEEP:
        os.remove(old)
    print(f"  {name:20s} {len(x) / SR:6.2f}s  peak {20 * np.log10(np.abs(x).max() + 1e-9):5.1f} dB")


# ====================================================================== recipes

K = "50-rpg-sound-effects"
UI = "51-ui-sound-effects-buttons-switches-and-clicks"
BF = "75-cc0-breaking-falling-hit-sfx"
MW = "100-cc0-metal-and-wood-sfx"
C1 = "100-cc0-sfx"
C2 = "100-cc0-sfx-2"
RPG = "80-cc0-rpg-sfx"
CR = "80-cc0-creature-sfx"
WS = "40-cc0-water-splash-slime-sfx"
LP = "30-cc0-sfx-loops"
WC = "35-wooden-crackshitsdestructions"
DS = "door-open-door-close-set"
DR = "door-open-door-close"
OW = "sound-effects-pack"
OM = "202-more-sound-effects"


def steps():
    for i in range(6):   # an old wooden floor: Kenney's footsteps, a little duller
        write(f"step_wood_{i}", lp(trim(S(K, f"OGG/footstep0{i}.ogg")), 6500))
    shoes = [e for e in events(S(OW, "Footsteps/running-shoes-1.wav"), -24, 0.12) if 0.08 < len(e) / SR < 0.6]
    shoes = shoes or [hp(trim(S(K, f"OGG/footstep0{i}.ogg")), 400) for i in range(6)]
    for i in range(6):   # kitchen and bathroom tiles: rubber soles on a hard floor
        write(f"step_tile_{i}", hp(shoes[(i * 2 + 1) % len(shoes)], 120))
    for i in range(6):   # rugs: the same steps, muffled
        write(f"step_carpet_{i}", lp(trim(S(K, f"OGG/footstep0{i + 4}.ogg")), 1100, 3))
    for i in range(6):   # the basement: footsteps recorded in a subway
        write(f"step_concrete_{i}", hp(trim(S("footsteps-0", f"0{i + 1}-footstep{'_0' if i == 0 else ''}.ogg")), 90))


def house():
    write("creak_0", lp(trim(S(K, "OGG/creak1.ogg")), 5000))
    write("creak_1", lp(trim(S(K, "OGG/creak2.ogg")), 5000))
    write("creak_2", lp(trim(S(MW, "wood_squeak_01.ogg")), 4500))
    write("creak_3", lp(trim(cut(S("tree-creaking", "tree_creak.flac"), 0, 2.2)), 4000))
    write("rocker_creak", trim(S(MW, "wood_squeak_02.ogg")))
    write("chandelier", mix((trim(S(RPG, "chain_01.ogg")), 0, -4), (trim(S(K, "OGG/creak3.ogg")), 0.05, 0)))


def doors():
    write("door_open_0", trim(S(DS, "qubodup-DoorSet/flac/qubodup-DoorOpen03.flac")))
    write("door_open_1", trim(S(DS, "qubodup-DoorSet/flac/qubodup-DoorOpen04.flac")))
    write("door_open_2", trim(S(K, "OGG/doorOpen_2.ogg")))
    write("door_close_0", trim(S(K, "OGG/doorClose_1.ogg")))
    write("door_close_1", trim(S(DS, "qubodup-DoorSet/flac/qubodup-DoorClose01.flac")))
    write("door_close_2", trim(S(K, "OGG/doorClose_3.ogg")))
    heavy = pitch(trim(S(DS, "qubodup-DoorSet/flac/qubodup-DoorOpen04.flac")), 0.72)
    write("door_heavy", mix((heavy, 0, 0), (pitch(trim(S(K, "OGG/creak2.ogg")), 0.6), 0.15, -6)))
    write("door_locked", mix((trim(S(DR, "door/door-03.flac")), 0, 0), (trim(S(K, "OGG/metalLatch.ogg")), 0.18, -3)))
    rattle = trim(S(DR, "door/door-05.flac"))
    write("door_rattle", mix((rattle, 0, 0), (rattle, 0.22, -2), (rattle, 0.41, -4), (trim(S(RPG, "chain_02.ogg")), 0.05, -6)))
    write("cabinet_open", trim(S(C1, "wooded_box_open.ogg")))
    write("cabinet_close", trim(S(MW, "wood_close_01.ogg")))
    write("drawer_open", trim(S(MW, "wood_misc_03.ogg")))
    write("drawer_close", trim(S(MW, "wood_close_02.ogg")))


def locks():
    write("lock_rattle", mix((trim(S(RPG, "chain_01.ogg")), 0, 0), (trim(S(MW, "keys_02.ogg")), 0.05, -5)))
    write("lock_turn", trim(S(MW, "lock_open_01.ogg")))
    write("lock_clunk", trim(S(RPG, "lock_01.ogg")))
    write("chain_fall", mix((trim(S(RPG, "chain_03.ogg")), 0, 0), (trim(S(MW, "metal_falling_01.ogg")), 0.08, -4)))
    write("plank_pry", mix((trim(S(MW, "wood_cracking_02.ogg")), 0, 0), (trim(S(MW, "wood_breaking_01.ogg")), 0.55, -2)))
    write("plank_knock", trim(S(MW, "wood_hit_03.ogg"), -35))


def items():
    for i, f in enumerate(("keys_01", "keys_03", "keys_05")):
        write(f"key_drop_{i}", trim(S(MW, f + ".ogg")))
    for i in range(3):
        write(f"metal_drop_{i}", trim(S(BF, f"bfh1_metal_falling_0{i + 1}.ogg")))
    for i, (k, f) in enumerate(((BF, "bfh1_wood_falling_01"), (BF, "bfh1_wood_falling_02"), (MW, "wood_falling_01"))):
        write(f"wood_drop_{i}", trim(S(k, f + ".ogg")))
    for i in range(3):
        write(f"ceramic_knock_{i}", trim(S(C1, f"dishes_0{i + 1}.ogg")))
    write("soft_drop_0", trim(S(K, "OGG/dropLeather.ogg")))
    write("soft_drop_1", lp(trim(S(K, "OGG/bookPlace2.ogg")), 3000))
    write("soft_drop_2", lp(trim(S(OM, "Cloth/Cloth_03.wav")), 4000))
    for i, f in enumerate(("slime_01", "slime_05", "slime_09")):
        write(f"splat_{i}", trim(S(WS, f + ".ogg")))
    for i in range(3):
        write(f"ceramic_break_{i}", trim(S(BF, f"bfh1_breaking_0{i + 1}.ogg")))
    write("glass_break_0", trim(S(BF, "bfh1_glass_breaking_01.ogg")))
    write("glass_break_1", trim(S(BF, "bfh1_glass_breaking_03.ogg")))
    write("glass_break_2", trim(S("glass-break", "glass_breaking.wav")))
    write("squeak", pitch(trim(S(CR, "cute_01.ogg")), 1.25))
    write("pickup", trim(S(K, "OGG/handleSmallLeather.ogg")))
    write("put_down", trim(S(K, "OGG/bookPlace1.ogg")))
    write("whoosh", trim(S("swishes-sound-pack", "swishes/swish-3.wav")))
    write("flash_click", trim(S(UI, "switch2.wav")))
    static = fade(cut(S(LP, "noise_01.ogg"), 0.5, 0.9), 0.005, 0.25)
    write("tv_click", mix((trim(S(UI, "switch10.wav")), 0, 0), (static, 0.03, -12)))
    for i, notes in enumerate((("ff.C1", "ff.Db1"), ("ff.Gb1", "ff.G1"), ("ff.E2", "ff.F2", "ff.Bb2"), ("ff.B0", "ff.C1", "ff.Gb1"))):
        x = mix(*[(trim(P(n)), k * 0.012, 0) for k, n in enumerate(notes)])
        write(f"piano_{i}", fade(cut(x, 0, 3.0), 0.002, 0.8))


def body():
    write("land", trim(S("jump-landing", "Jump 1.wav")))
    write("body_fall", mix((trim(S("thwack-sounds", "PCM/thwack-03.wav")), 0, 0), (trim(S(OW, "Impacts/slap2.wav")), 0.02, -4),
                           (lp(trim(S(OM, "Cloth/Cloth_05.wav")), 5000), 0.0, -6)))
    gasps = [e for e in events(S(OW, "Human/gasp1.wav"), -26, 0.15) if len(e) / SR > 0.15]
    gasps = gasps or [trim(S(OW, "Human/gasp1.wav"))]
    for i in range(3):
        write(f"gasp_{i}", gasps[i % len(gasps)])
    for i, n in enumerate((1, 3, 6)):
        write(f"hurt_{i}", trim(S("15-vocal-male-strainhurtpainjump-sounds", f"slightscream-{n:02d}.flac")))
    write("slide_under", trim(cut(S(OW, "Cloth, Rustle/320138__owlstorm__blanket-movement-2.wav"), 0, 1.6)))
    write("cloth_rustle_0", trim(S(K, "OGG/cloth1.ogg")))
    write("cloth_rustle_1", trim(S(K, "OGG/cloth3.ogg")))
    write("breath_loop", loop(cut(S(OW, "Human/scared-breathing.wav"), 0.5, 9.5), 0.8), loopclip=True)
    # a heartbeat the way it is done on film: two muffled hand-drum hits (lub-dub), once a second
    lub = lp(trim(S(OW, "Impacts/djembe1.wav")), 170, 3)
    dub = lp(trim(S(OW, "Impacts/djembe2.wav")), 150, 3)
    beat = mix((lub, 0, 0), (dub, 0.27, -5))
    hb = np.zeros(int(1.0 * SR))
    hb[: min(len(hb), len(beat))] += beat[: len(hb)]
    write("heartbeat_loop", hb, loopclip=True)
    write("grab", trim(cut(S(OW, "Impacts/shouldergrab.wav"), 0, 0.9)))
    write("pulled_out", mix((trim(cut(S(OW, "Impacts/shouldergrab.wav"), 0, 0.9)), 0, 0), (trim(S(DR, "door/door-06.flac")), 0.05, -3),
                            (trim(S(OM, "Cloth/Cloth_06.wav")), 0.1, -6)))
    write("arrow_flesh", mix((trim(S(OW, "Impacts/fruit1.wav")), 0, 0), (lp(trim(S("thwack-sounds", "PCM/thwack-05.wav")), 900), 0, -8)))


def monsters():
    for i, (c, b) in enumerate(((1, 2), (3, 5), (5, 8))):
        write(f"crunch_{i}", mix((trim(S("7-eating-crunches", f"crunch.{c}.ogg")), 0, 0),
                                 (trim(S("fleshy-bone-breaksnap-sfx", f"Wet Break {b}.wav")), 0.06, -4)))
    scuffs = [e for e in events(S(OW, "Footsteps/stumble.wav"), -22, 0.06) if len(e) / SR > 0.06]
    scuffs = scuffs or [trim(S(K, f"OGG/footstep0{i}.ogg")) for i in (6, 7, 8)]
    for i in range(3):
        write(f"shuffle_{i}", lp(scuffs[i % len(scuffs)], 5000))
    for i, f in enumerate(("Attack", "Pain", "Death")):
        write(f"rat_{i}", trim(S("squeaky-rat", f"qubodupSqueakyRat/qubodupSqueakyRat{f}.flac")))
    for i, (f, r) in enumerate((("wood_hit_01", 1.9), ("wood_hit_02", 2.2), ("wood_hit_04", 1.7), ("wood_hit_05", 2.4))):
        # knuckles and nails on the floorboards: small wood knocks, sped up
        write(f"skitter_{i}", hp(fade(cut(pitch(trim(S(MW, f + ".ogg"), -30), r), 0, 0.18), 0.001, 0.06), 300))
    write("burp", trim(S(CR, "burp_01.ogg")))
    write("dizzy", lp(vibrato(pitch(trim(S(C1, "gong_01.ogg")), 0.7), 0.9, 0.025), 3000))
    write("bow_draw", pitch(trim(S(MW, "wood_squeak_01.ogg")), 1.15))
    write("bow_twang", trim(S("battle-sound-effects", "battle_sound_effects/Bow.wav")))
    write("arrow_nock", trim(S(UI, "click3.wav")))
    write("arrow_hit", mix((trim(S(MW, "wood_hit_06.ogg"), -32), 0, 0), (trim(S("thwack-sounds", "PCM/thwack-02.wav"), -32), 0, -6)))
    write("pig_snort", trim(S(CR, "nose.ogg")))
    write("pig_slam", mix((trim(S("thwack-sounds", "PCM/thwack-01.wav")), 0, 0), (trim(S(MW, "wood_slam_01.ogg")), 0.01, -3),
                          (trim(S(OW, "Impacts/clamour3.wav")), 0.05, -8)))


def ambience():
    write("amb_clock", S("ticking-clock", "ticking_clock.wav"), loopclip=True)
    write("amb_fire", loop(cut(S("fireplace-sound-loop", "fire.wav"), 0, 20.0), 1.0), loopclip=True)
    write("amb_tv", loop(S(LP, "noise_01.ogg"), 0.5), loopclip=True)
    boiler = lp(S(LP, "machine_11.ogg"), 1200)
    bubbles = lp(S(LP, "water_boiling.ogg"), 2500)
    n = min(len(boiler), len(bubbles))
    write("amb_boiler", loop(boiler[:n] + db(bubbles[:n], -10), 0.6), loopclip=True)
    write("amb_drip", loop(S("dripping-water-loop", "atmosbasement.mp3_.flac"), 0.5), loopclip=True)
    write("amb_hum", loop(S("fridge-loop-1", "amb_fridge_loop_1.wav"), 0.5), loopclip=True)
    write("rain_loop", loop(lp(S("rain-loopable", "1.ogg"), 9000), 1.5), loopclip=True)
    write("wind_loop", loop(cut(S("commons", "Howling wind.ogg"), 10.0, 50.0), 2.0), loopclip=True)
    write("thunder_0", trim(S(C2, "sfx100v2_thunder_01.ogg"), -50))
    veranda = S("commons", "Thunder and rain on a v.ogg")
    e, n = env(veranda, 0.05)
    k = int(np.argmax(e)) * n / SR
    write("thunder_1", fade(cut(veranda, max(0.0, k - 0.6), k + 9.0), 0.4, 2.5))
    write("thunder_2", fade(cut(S("rain-long-thunder", "rain-thunder.ogg"), 19.0, 31.0), 0.5, 3.0))


def music_cues():
    low = mix(*[(trim(P(n)), k * 0.008, 0) for k, n in enumerate(("ff.C1", "ff.Db1", "ff.G1"))])
    high = mix((trim(P("ff.B6")), 0.0, 0), (trim(P("ff.C7")), 0.006, 0))
    write("stinger", fade(cut(mix((low, 0, 0), (high, 0.0, -5)), 0, 3.2), 0.002, 1.2))
    write("stinger_low", fade(cut(mix((trim(P("mf.C1")), 0, 0), (trim(P("mf.Gb1")), 0.02, -2)), 0, 4.0), 0.002, 1.5))
    final = mix(*[(trim(P(n)), k * 0.01, 0) for k, n in enumerate(("ff.C1", "ff.Gb1", "ff.C2"))])
    write("final", fade(mix((cut(final, 0, 7.0), 0, 0), (lp(trim(S(C2, "sfx100v2_thunder_01.ogg"), -50), 900), 0.1, -6)), 0.002, 2.5))
    write("progress", fade(cut(trim(P("mf.E4")), 0, 3.5), 0.002, 1.5))
    bells = S("commons", "Church bells - Leverkusen, 2007.oga")
    toll = [e for e in events(bells, -18, 0.5, 0.5, 0.02, 2.5)]
    first = toll[0] if toll else cut(bells, 0, 5)
    write("day", lp(fade(cut(first, 0, 5.0), 0.01, 2.0), 4500))
    write("wake", lp(fade(cut(toll[1] if len(toll) > 1 else first, 0, 5.0), 0.01, 2.0), 3500))
    write("ui_click", trim(S(UI, "click1.wav")))


def music():
    gym = trim(S("commons", "Erik Satie - gymnopedies - la 1 ere. lent et douloureux.ogg", stereo=True), -50, 0.05, 1.5)
    gym = gym * (0.5 / np.abs(gym).max())
    write("title", fade(gym, 0.5, 4.0), music=True, quality=5)
    amb = S("horror-atmosphere", "Juhani Junkala - Post Apocalyptic Wastelands [Loop Ready].ogg", stereo=True)
    write("ambient", amb * (0.45 / np.abs(amb).max()), music=True, quality=4)
    chase = S("eyes-in-the-shadows", "eyes_in_the_shadows_loop.flac", stereo=True)
    write("chase", chase * (0.6 / np.abs(chase).max()), music=True, quality=5)


FFL = "the-free-firearm-sound-library"
SGR = "shotgun-reload-sound-effects"


def room(x, seconds=1.0, lo=140.0, hi=2600.0, seed=7):
    """The reverberation of a small wooden house added to a dry (outdoor) recording: x convolved with decaying,
    band-limited noise plus a few early wall reflections. Returned at full scale; mix it in low."""
    rng = np.random.default_rng(seed)
    n = int(seconds * SR)
    t = np.arange(n) / SR
    ir = rng.standard_normal(n) * np.exp(-t * 6.9 / seconds)
    ir = hp(lp(ir, hi, 2), lo, 2)
    for d_, g in ((0.008, 0.55), (0.015, 0.4), (0.023, 0.3), (0.031, 0.22)):
        ir[int(d_ * SR)] += g * np.abs(ir).max()
    y = signal.fftconvolve(x, ir)[: len(x) + n]
    return y / (np.abs(y).max() + 1e-9)


def weapons():
    # two 12 gauge shotguns recorded right by the shooter outdoors (a Winchester Model 12 and a Mossberg 190), lined
    # up on their blasts, a low boom under them, limited hard like any game gunshot, and a small house's reverb:
    # the loudest thing in the game
    a = trim(cut(S(FFL, "Prepared SFX Library/Model 12/K_22P.wav"), 0.7, 2.0), -50, post=0.25)
    b = trim(events(S(FFL, "Prepared SFX Library/Mossberg/N_30P.wav"), -30, 0.25, 0.05)[0], -50, post=0.25)
    onset = lambda x: int(np.argmax(np.abs(x) > np.abs(x).max() * 0.5))
    b = b[max(0, onset(b) - onset(a)):]
    body = mix((a / np.abs(a).max(), 0, 0), (b / np.abs(b).max(), 0.002, -3))
    boom = lp(body, 150, 2)
    dry = mix((body, 0, 0), (boom / np.abs(boom).max(), 0, -2))
    dry = np.tanh(6.0 * dry / np.abs(dry).max()) / np.tanh(6.0)
    wet = room(body, 1.4) * np.abs(dry).max()
    out = mix((dry, 0, 0), (wet, 0.004, -5))
    write("shotgun_fire", out * (0.98 / np.abs(out).max()), keep_level=True)
    # its pump and shells going in (a real pump shotgun), a touch heavier
    write("shotgun_pump", lp(pitch(trim(S(SGR, "ShotgunSounds/Rack.mp3")), 0.88), 6500))
    write("shell_insert", lp(pitch(trim(cut(S(SGR, "ShotgunSounds/Subsequent Shells.mp3"), 0.55, 1.45)), 0.94), 7000))
    write("shotgun_empty", pitch(trim(S(K, "OGG/metalClick.ogg")), 0.8))
    # the hammer: a heavier swish, a thwack with a crack of bone in it, a knock on the wall
    write("swing", pitch(trim(S("swishes-sound-pack", "swishes/swish-7.wav")), 0.78))
    write("hammer_hit", mix((trim(S("thwack-sounds", "PCM/thwack-05.wav")), 0, 0),
                            (trim(S("fleshy-bone-breaksnap-sfx", "Wet Break 3.wav")), 0.01, -10)))
    write("hammer_wall", trim(S(MW, "wood_hit_05.ogg")))


GROUPS = dict(steps=steps, house=house, doors=doors, locks=locks, items=items, body=body, monsters=monsters,
              ambience=ambience, cues=music_cues, music=music, weapons=weapons)


def write_credits(partial=False):
    lines = ["# Sound and music credits", "",
             "Every sound effect and music track in the game is a real recording. They are free to use: CC0, public",
             "domain, or offered without restrictions. The monsters' voices are original recordings made for the Jeongmonster mods.",
             "GameTools/make_audio.py downloads and edits them (cutting, level, filters, layering).", ""]
    entries = []
    for key in sorted(k for k in USED if not k.startswith("commons")):
        s = SOURCES[key]
        if key == "commons":
            continue
        entries.append(f"- **{s['title']}** by {s['author']} ({s['license']}): {s['page']}")
    commons = []
    for key in sorted(k for k in USED if k.startswith("commons:")):
        name = key.split(":", 1)[1]
        author, lic = COMMONS.get(name, ("", ""))
        page = "https://commons.wikimedia.org/wiki/File:" + urllib.parse.quote(name.replace(" ", "_"))
        commons.append(f"- **{name}** by {author} ({lic}, Wikimedia Commons): {page}")
    # a partial run (only some groups) keeps the credits of the sounds it did not rebuild
    if partial and os.path.exists(CREDITS):
        for old in open(CREDITS, encoding="utf-8").read().splitlines():
            if old.startswith("- **") and old not in entries and old not in commons:
                url = old.rsplit(": ", 1)[-1]
                if not any(e.endswith(": " + url) for e in entries + commons):
                    (commons if "Wikimedia Commons" in old else entries).append(old)
    entries.sort(key=lambda e: e.lower())
    lines += entries + commons
    lines.append("")
    open(CREDITS, "w", encoding="utf-8").write("\n".join(lines))


if __name__ == "__main__":
    args = sys.argv[1:]
    CACHE = os.path.join(HERE, "out", "audio_src")
    if "--cache" in args:
        i = args.index("--cache")
        CACHE = os.path.abspath(args[i + 1])
        del args[i: i + 2]
    todo = args or list(GROUPS)
    for g in todo:
        print(g)
        GROUPS[g]()
    for r in RETIRED:
        p = os.path.join(SFX_OUT, r + ".bytes")
        if os.path.exists(p):
            os.remove(p)
    write_credits(partial=bool(args))
