"""Extract Unity SFX from the supplied recordings using recordings.json.

Requires libsndfile with MP3 support and libsamplerate (no Python packages).
Run from any directory:
  python3 Tools/Audio/prepare_recordings.py
  python3 Tools/Audio/prepare_recordings.py --check

Source MP3 files are never modified. All variants and loop joins are baked into
WAVs so every network observer plays the same prepared samples.
"""
from array import array
import argparse
import ctypes as c
import ctypes.util
import hashlib
from functools import lru_cache
import json
import math
from pathlib import Path
import re
import sys
import uuid
import wave

ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / "Assets/Audio/SFX"
DEST = SOURCE / "Prepared"
MANIFEST = Path(__file__).with_name("recordings.json")
REPORT = Path(__file__).with_name("recordings_report.json")
RATE = 32000


class SoundInfo(c.Structure):
    _fields_ = [("frames", c.c_longlong), ("samplerate", c.c_int),
                ("channels", c.c_int), ("format", c.c_int),
                ("sections", c.c_int), ("seekable", c.c_int)]


class ResampleData(c.Structure):
    _fields_ = [("data_in", c.POINTER(c.c_float)), ("data_out", c.POINTER(c.c_float)),
                ("input_frames", c.c_long), ("output_frames", c.c_long),
                ("input_frames_used", c.c_long), ("output_frames_gen", c.c_long),
                ("end_of_input", c.c_int), ("src_ratio", c.c_double)]


@lru_cache(maxsize=1)
def resampler():
    name = ctypes.util.find_library("samplerate")
    if not name:
        raise RuntimeError("libsamplerate is required for sinc sample-rate conversion")
    lib = c.CDLL(name)
    lib.src_simple.argtypes = [c.POINTER(ResampleData), c.c_int, c.c_int]
    lib.src_simple.restype = c.c_int
    return lib


def decoder():
    name = ctypes.util.find_library("sndfile")
    if not name:
        raise RuntimeError("libsndfile with MP3 support is required to prepare recordings")
    lib = c.CDLL(name)
    lib.sf_open.argtypes = [c.c_char_p, c.c_int, c.POINTER(SoundInfo)]
    lib.sf_open.restype = c.c_void_p
    lib.sf_readf_float.argtypes = [c.c_void_p, c.POINTER(c.c_float), c.c_longlong]
    lib.sf_readf_float.restype = c.c_longlong
    lib.sf_close.argtypes = [c.c_void_p]
    lib.sf_strerror.argtypes = [c.c_void_p]
    lib.sf_strerror.restype = c.c_char_p
    return lib


def decode(lib, path):
    info = SoundInfo()
    handle = lib.sf_open(str(path).encode(), 0x10, c.byref(info))
    if not handle:
        raise RuntimeError(f"Cannot decode {path.name}: {lib.sf_strerror(None).decode()}")
    try:
        data = array("f", [0.0]) * (info.frames * info.channels)
        buffer = (c.c_float * len(data)).from_buffer(data)
        read = lib.sf_readf_float(handle, buffer, info.frames)
        del buffer
        if read <= 0:
            raise RuntimeError(f"No audio decoded from {path.name}")
        # MP3 frame estimates can include encoder padding beyond the decoded PCM.
        del data[read * info.channels:]
        info.frames = read
        return info, data
    finally:
        lib.sf_close(handle)


def excerpt(info, data, start, end, channels):
    if not 0 <= start < end <= info.frames / info.samplerate:
        raise ValueError(f"Invalid interval {start}..{end}")
    first = round(start * info.samplerate)
    last = round(end * info.samplerate)
    result = array("f")
    if channels == info.channels:
        result = data[first * channels:last * channels]
    elif channels == 1:
        result = array("f", (sum(data[index * info.channels:(index + 1) * info.channels]) / info.channels
                             for index in range(first, last)))
    else:
        for index in range(first, last):
            result.extend((data[index], data[index]))
    if info.samplerate == RATE:
        return result
    ratio = RATE / info.samplerate
    capacity = math.ceil(len(result) / channels * ratio) + 128
    output = array("f", [0.0]) * (capacity * channels)
    source_buffer = (c.c_float * len(result)).from_buffer(result)
    target_buffer = (c.c_float * len(output)).from_buffer(output)
    conversion = ResampleData(source_buffer, target_buffer, len(result) // channels, capacity,
                              0, 0, 1, ratio)
    error = resampler().src_simple(c.byref(conversion), 0, channels)  # Sinc, best quality.
    if error or conversion.output_frames_gen <= 0:
        raise RuntimeError(f"Sample-rate conversion failed: {error}")
    return output[:conversion.output_frames_gen * channels]


def trim(data, channels):
    peak = max(abs(value) for value in data)
    threshold = max(1e-5, peak * 0.008)
    first, last = 0, len(data) // channels
    while first < last and max(abs(x) for x in data[first * channels:(first + 1) * channels]) < threshold:
        first += 1
    while last > first and max(abs(x) for x in data[(last - 1) * channels:last * channels]) < threshold:
        last -= 1
    first = max(0, first - round(RATE * 0.008))
    last = min(len(data) // channels, last + round(RATE * 0.025))
    return data[first * channels:last * channels]


def join(left, right, seconds, channels):
    overlap = round(seconds * RATE)
    if overlap <= 0 or overlap * channels >= min(len(left), len(right)):
        raise ValueError("Join crossfade must fit inside both excerpts")
    start = len(left) // channels - overlap
    for frame in range(overlap):
        blend = frame / (overlap - 1)
        for channel in range(channels):
            index = (start + frame) * channels + channel
            left[index] = left[index] * (1 - blend) + right[frame * channels + channel] * blend
    left.extend(right[overlap * channels:])
    return left


def close_loop(data, seconds, channels):
    overlap = round(seconds * RATE)
    if overlap <= 1 or overlap * channels >= len(data) // 2:
        raise ValueError("Loop crossfade must be shorter than half the clip")
    frames = len(data) // channels
    for frame in range(overlap):
        blend = frame / (overlap - 1)
        for channel in range(channels):
            index = (frames - overlap + frame) * channels + channel
            data[index] = data[index] * (1 - blend) + data[frame * channels + channel] * blend
    return data[overlap * channels:]


def metrics(data):
    peak = max(abs(value) for value in data)
    rms = math.sqrt(sum(value * value for value in data) / len(data))
    return peak, rms


def unity_meta(path, loop=False):
    meta = Path(str(path) + ".meta")
    if meta.exists():
        return re.search(r"^guid: (\w+)", meta.read_text(), re.M)[1]
    guid = uuid.uuid5(uuid.NAMESPACE_URL, "dwarf-simulator/" + path.relative_to(ROOT).as_posix()).hex
    text = f"fileFormatVersion: 2\nguid: {guid}\n"
    if path.is_dir():
        text += "folderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n"
    else:
        text += f"""AudioImporter:
  externalObjects: {{}}
  serializedVersion: 8
  defaultSettings:
    serializedVersion: 2
    loadType: {2 if loop and 'ambience' in path.stem else 0}
    sampleRateSetting: 0
    sampleRateOverride: {RATE}
    compressionFormat: {1 if loop and 'ambience' in path.stem else 0}
    quality: 0.8
    conversionMode: 0
    preloadAudioData: 1
  platformSettingOverrides: {{}}
  forceToMono: {0 if loop and 'ambience' in path.stem else 1}
  normalize: 0
  loadInBackground: {1 if loop and 'ambience' in path.stem else 0}
  ambisonic: 0
  3D: 1
  userData:
  assetBundleName:
  assetBundleVariant:
"""
    meta.write_text(text)
    return guid


def build_clip(spec, cache):
    channels = spec.get("channels", 1)
    parts = [excerpt(*cache[part["file"]], part["start"], part["end"], channels)
             for part in spec["sources"]]
    target = 10 ** (spec.get("rms_db", -22) / 20)
    ceiling = 10 ** (spec.get("peak_db", -3) / 20)
    for part in parts:
        mean = sum(part) / len(part)
        for index in range(len(part)):
            part[index] -= mean
        peak, rms = metrics(part)
        gain = min(target / max(rms, 1e-9), ceiling / max(peak, 1e-9),
                   10 ** (spec.get("max_gain_db", 26) / 20))
        for index in range(len(part)):
            part[index] *= gain
    data = parts[0]
    for part in parts[1:]:
        data = join(data, part, spec["join_crossfade"], channels)
    if spec.get("loop_crossfade"):
        data = close_loop(data, spec["loop_crossfade"], channels)
    else:
        data = trim(data, channels)
        frames = len(data) // channels
        attack = round(RATE * 0.003)
        release = round(RATE * spec.get("fade_out", 0.025))
        for frame in range(frames):
            gain = min(1, frame / attack, (frames - 1 - frame) / release)
            for channel in range(channels):
                data[frame * channels + channel] *= gain
    peak, rms = metrics(data)
    if peak > ceiling:
        data = array("f", (value * ceiling / peak for value in data))
    pcm = array("h", (round(max(-1, min(1, value)) * 32767) for value in data))
    if sys.byteorder != "little":
        pcm.byteswap()
    path = DEST / (spec["name"] + ".wav")
    with wave.open(str(path), "wb") as output:
        output.setparams((channels, 2, RATE, 0, "NONE", "not compressed"))
        output.writeframes(pcm.tobytes())
    unity_meta(path, bool(spec.get("loop_crossfade")))
    peak, rms = metrics(data)
    return {"seconds": round(len(data) / channels / RATE, 4), "channels": channels,
            "peak_db": round(20 * math.log10(max(peak, 1e-9)), 2),
            "rms_db": round(20 * math.log10(max(rms, 1e-9)), 2),
            "sha256": hashlib.sha256(path.read_bytes()).hexdigest()}


def update_catalog(manifest):
    path = ROOT / "Assets/Resources/Audio/GameAudioLibrary.asset"
    text = path.read_text()
    for index, cue in enumerate(manifest["cues"]):
        clip_text = "    clips:\n" if cue["clips"] else "    clips: []\n"
        for name in cue["clips"]:
            audio = asset_path(name)
            guid = re.search(r"^guid: (\w+)", Path(str(audio) + ".meta").read_text(), re.M)[1]
            clip_text += f"    - {{fileID: 8300000, guid: {guid}, type: 3}}\n"
        pattern = rf"(^  - sound: {index}\n).*?(?=    volume:)"
        text, count = re.subn(pattern, lambda match: match[1] + clip_text, text, flags=re.M | re.S)
        if count != 1:
            raise ValueError(f"Expected exactly one catalog entry for {cue['name']}")
        text = re.sub(rf"(^  - sound: {index}\n.*?    volume:) [^\n]+", rf"\g<1> {cue['volume']}", text, flags=re.M | re.S)
    path.write_text(text)


def asset_path(name):
    return SOURCE / name if Path(name).suffix in (".mp3", ".wav") else DEST / (name + ".wav")


def check(manifest):
    report = json.loads(REPORT.read_text())
    assert report["manifest_sha256"] == hashlib.sha256(MANIFEST.read_bytes()).hexdigest(), "Extraction manifest changed; rebuild prepared clips"
    for filename, expected in report["sources"].items():
        assert hashlib.sha256((SOURCE / filename).read_bytes()).hexdigest() == expected, filename
    expected_names = {spec["name"] for spec in manifest["clips"]}
    assert expected_names == set(report["clips"])
    assert {path.stem for path in DEST.glob("*.wav")} == expected_names
    for name, expected in report["clips"].items():
        path = DEST / (name + ".wav")
        assert hashlib.sha256(path.read_bytes()).hexdigest() == expected["sha256"], name
        assert Path(str(path) + ".meta").exists(), name
    catalog = (ROOT / "Assets/Resources/Audio/GameAudioLibrary.asset").read_text()
    assert len(re.findall(r"^  - sound:", catalog, re.M)) == len(manifest["cues"])
    for index, cue in enumerate(manifest["cues"]):
        block = re.search(rf"^  - sound: {index}\n.*?(?=^  - sound:|\Z)", catalog, re.M | re.S)[0]
        expected_guids = []
        for name in cue["clips"]:
            path = asset_path(name)
            expected_guids.append(re.search(r"^guid: (\w+)", Path(str(path) + ".meta").read_text(), re.M)[1])
        assert re.findall(r"guid: (\w+)", block) == expected_guids, cue["name"]
        if not cue["clips"]:
            assert "clips: []" in block and "volume: 0" in block, cue["name"]
    print(f"Validated {len(expected_names)} prepared recordings, source hashes and all {len(manifest['cues'])} catalog entries.")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--check", action="store_true", help="Validate prepared assets without decoding or writing")
    args = parser.parse_args()
    manifest = json.loads(MANIFEST.read_text())
    if args.check:
        check(manifest)
        return
    lib = decoder()
    names = sorted({part["file"] for spec in manifest["clips"] for part in spec["sources"]})
    cache = {name: decode(lib, SOURCE / name) for name in names}
    DEST.mkdir(parents=True, exist_ok=True)
    unity_meta(DEST)
    report = {"manifest_sha256": hashlib.sha256(MANIFEST.read_bytes()).hexdigest(),
              "sources": {name: hashlib.sha256((SOURCE / name).read_bytes()).hexdigest() for name in names}, "clips": {}}
    for spec in manifest["clips"]:
        report["clips"][spec["name"]] = build_clip(spec, cache)
        print(f"Prepared {spec['name']}: {report['clips'][spec['name']]['seconds']}s", flush=True)
    REPORT.write_text(json.dumps(report, indent=2) + "\n")
    update_catalog(manifest)
    check(manifest)


if __name__ == "__main__":
    main()
