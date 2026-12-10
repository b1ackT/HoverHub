"""Offline authoring only: render fixed phrases; HoverHub never loads this model.

Run with artifacts/voice-build/venv/Scripts/python.exe after installing
kokoro-onnx==0.6.1, onnxruntime==1.32.0, soundfile==0.14.0.
Model assets: kokoro-onnx model-files-v1.1 release (int8 model + voices-v1.0.bin).
The installed app receives only WAVs, a manifest and attribution/license files.
"""
import argparse
import hashlib
import json
import pathlib
import re
import wave

import numpy as np
import onnxruntime as ort
import soundfile as sf
from kokoro_onnx import Kokoro

root = pathlib.Path(__file__).resolve().parents[1]
parser = argparse.ArgumentParser()
parser.add_argument("--sample", action="store_true")
args = parser.parse_args()
build = root / "artifacts/voice-build"
out = root / "src/HoverHub.App/Assets/VoicePacks/bm-george"
out.mkdir(parents=True, exist_ok=True)
options = ort.SessionOptions()
options.intra_op_num_threads = 2
options.inter_op_num_threads = 1
options.execution_mode = ort.ExecutionMode.ORT_SEQUENTIAL
session = ort.InferenceSession(str(build / "kokoro-v1.0.int8.onnx"), options, providers=["CPUExecutionProvider"])
engine = Kokoro.from_session(session, str(build / "voices-v1.0.bin"))
phrases = json.loads((root / "presets/copilot-v03/voice-bank.json").read_text(encoding="utf-8-sig"))
entries = []
cache_file = build / "clip-text-hashes.json"
old_manifest = out / "manifest.json"
hashes = {e["file"]: e["textSha256"] for e in json.loads(old_manifest.read_text(encoding="utf-8")).get("entries", [])} if old_manifest.exists() else {}
if cache_file.exists():
    hashes.update(json.loads(cache_file.read_text(encoding="utf-8")))
targets = [p for p in phrases if p["available"]]
if args.sample:
    targets = [p for p in targets if p["id"] == "combat.engaging"]

def mach_component(key, text):
    """Offline assembly of short number calls, always using the same George voice."""
    folder = build / "mach-components-v1"
    folder.mkdir(exist_ok=True)
    cached = folder / (key + ".wav")
    if cached.exists():
        samples, rate = sf.read(cached, dtype="float32")
    else:
        existing = out / "flight.mach1-en-0.wav"
        if key == "whole-one" and existing.exists():
            samples, rate = sf.read(existing, dtype="float32")
        else:
            print("Rendering Mach component: " + text, flush=True)
            samples, rate = engine.create(text, voice="bm_george", speed=.94, lang="en-gb")
        assert rate == 24000 and np.isfinite(samples).all()
        sf.write(cached, samples, rate, subtype="PCM_16")
    audible = np.flatnonzero(np.abs(samples) > .0015)
    assert len(audible) > 0
    samples = samples[max(0, audible[0] - 720):min(len(samples), audible[-1] + 721)].copy()
    fade = min(120, len(samples) // 4)
    samples[:fade] *= np.linspace(0, 1, fade)
    samples[-fade:] *= np.linspace(1, 0, fade)
    return samples

for phrase in targets:
    for i, text in enumerate(phrase["english"]):
        filename = phrase["id"] + f"-en-{i}.wav"
        file = out / filename
        text_hash = hashlib.sha256(text.encode()).hexdigest()
        recipe_hash = text_hash + ("-over-g-urgent-v3" if phrase["id"] == "flight.high_g" else "")
        if not file.exists() or hashes.get(filename) != recipe_hash:
            mach = re.fullmatch(r"Mach ([a-z]+)(?: point ([a-z]+))?\.", text) if phrase["id"].startswith("flight.mach") else None
            if mach:
                whole, fraction = mach.groups()
                audio = mach_component("whole-" + whole, "Mach " + whole + ".")
                if fraction:
                    audio = np.concatenate([audio, np.zeros(960, dtype=np.float32), mach_component("point-" + fraction, "point " + fraction + ".")])
                rate = 24000
            else:
                # Spell the letter explicitly for authoring; manifest/UI text remains exactly "Over G!".
                spoken = "Over Gee!" if phrase["id"] == "flight.high_g" else text
                audio, rate = engine.create(spoken, voice="bm_george", speed=1.18 if phrase["id"] == "flight.high_g" else 1.06 if phrase["id"].startswith("combat.") and phrase["id"] not in ("combat.engaging","combat.going_hot","combat.going_cold") else .94, lang="en-gb")
            assert rate == 24000 and np.isfinite(audio).all() and len(audio) > 2400
            assert np.max(np.abs(audio)) > .01, "Silent clip"
            if phrase["id"] == "flight.high_g":
                audible = np.flatnonzero(np.abs(audio) > .001)
                if len(audible):
                    audio = audio[max(0, audible[0] - 480):min(len(audio), audible[-1] + 961)]
            # Keep modest headroom and small leading/trailing padding; no DSP pitch impersonation.
            peak = float(np.max(np.abs(audio)))
            if peak > .92:
                audio = audio * (.92 / peak)
            audio = np.concatenate([np.zeros(3840 if phrase["id"] == "flight.high_g" else 2400, dtype=np.float32), audio, np.zeros(4800, dtype=np.float32)])
            temp = file.with_suffix(".tmp.wav")
            sf.write(temp, audio, rate, subtype="PCM_16")
            temp.replace(file)
            hashes[filename] = recipe_hash
            cache_file.write_text(json.dumps(hashes), encoding="utf-8")
        with wave.open(str(file), "rb") as wav:
            assert wav.getnchannels() == 1 and wav.getsampwidth() == 2
            duration = wav.getnframes() / wav.getframerate()
        entries.append(dict(phraseId=phrase["id"], locale="en-US", text=text, file=filename,
                            textSha256=text_hash, duration=round(duration, 3)))
        print(f"{phrase['id']} #{i}: {duration:.2f}s", flush=True)
if not args.sample:
    manifest = dict(schemaVersion=1, voiceId="bm_george", name="Calm British Male · George",
                    dialect="en-GB", generation="Offline Kokoro v1.0 int8, bm_george, speed 0.94",
                    modelSha256=hashlib.sha256((build / "kokoro-v1.0.int8.onnx").read_bytes()).hexdigest(), entries=entries)
    (out / "manifest.json").write_text(json.dumps(manifest, ensure_ascii=False, indent=2), encoding="utf-8")
    print(f"Done: {len(entries)} fixed recordings. No runtime model/ONNX/Python dependency.")
