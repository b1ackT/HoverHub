# Calm British Male · George

Fixed English WAV clips authored offline for HoverHub. This is an independent
open-model voice, not a recording or clone of the JARVIS actor.

- Model: hexgrad/Kokoro-82M v1.0, Apache-2.0:
  https://huggingface.co/hexgrad/Kokoro-82M
- Voice: `bm_george`, British male:
  https://huggingface.co/hexgrad/Kokoro-82M/blob/main/VOICES.md
- Offline authoring: thewh1teagle/kokoro-onnx 0.6.1 (MIT), ONNX int8 v1.0,
  CPU, two inference threads, speed 0.94. Original model weights unchanged.
  Confirmed-kill calls use speed 1.04 and short emphatic lines such as "Splash one!".
  The urgent Over G clip uses speed 1.18, phonetic "Over Gee!", and trimmed padding.
  The current manifest contains 179 fixed English clips, including approach,
  lookup acknowledgements and confirmed multikill variants.
- Model conversion/download:
  https://github.com/thewh1teagle/kokoro-onnx/releases/tag/model-files-v1.1
- Reproduction: `tools/build_voice_pack.py`, using the exported actual phrase
  registry in `presets/copilot-v03/voice-bank.json`.
- Processing: 24kHz mono PCM16, modest silence padding, peak headroom at 0.92.
  Mach 1.0–10.0 tenth-step calls use offline same-voice number components,
  trimmed/faded and assembled into complete fixed WAVs. No runtime splicing.
  No voice cloning, actor recordings, or DSP pitch impersonation.
- `LICENSE-model.txt` preserves the original Apache license. The model card states
  the training audio is permissive/non-copyrighted; see the upstream card for
  its training-data description and limitations.

Runtime uses only these WAVs plus manifest.json, not Python, Kokoro, ONNX or a
cloud service. Each entry must match the exact phrase ID, locale and text hash.
Changed texts and dynamic reports cannot silently play a mismatching recording.
Settings support recordings-first (Windows TTS fallback), recordings-only
(unrecorded content remains subtitles), or system TTS with voice/rate selection.
The English menu uses en-US ASR while these fixed recordings have an en-GB accent.

The phrase texts are HoverHub's existing/new authored text and user-provided
dialogue. Fixed audio generation is synthetic and performed once during authoring;
it is not a human voice recording. The app's fixed-clip playback does not synthesize.
