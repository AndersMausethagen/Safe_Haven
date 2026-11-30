"""The narration of "The Heartroot" cinematic (Docs/HeartrootCinematic.md), from the portal's own recorded lines.

The portal already says these words at home (its dialogue clips, Audio/Voice/Dialogue/the_portal): the cinematic uses those
takes, so it sounds as she always does. One clip runs over three shots ("I have not told you everything... the hunger got
into its roots."): it is cut in the middle of the pauses after "its half of the pact." and "a hundred winters ago." (measured
from its loudness: 7.20-7.62 s and 11.22-11.64 s; Whisper's word times came out a sentence late), and each piece is checked
by transcribing it back.

  D:\\ComfyUI\\qwen-tts\\.venv\\Scripts\\python.exe Tools/Audio/heartroot_voice.py
  -> Assets/_Project/Audio/Voice/Heartroot/Heartroot_<line>.wav
"""
import os
import shutil

import soundfile as sf

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
PORTAL = os.path.join(ROOT, "Assets", "_Project", "Audio", "Voice", "Dialogue", "the_portal")
OUT = os.path.join(ROOT, "Assets", "_Project", "Audio", "Voice", "Heartroot")

# Shot lines taken whole: cinematic line id -> the portal's clip. (None: every clip is cut, so no subtitle runs off the screen.)
WHOLE = {}
# Clips cut at their sentence pauses (measured from loudness, middle of each pause): clip, the pieces, the cuts (seconds).
SPLITS = [
    ("b4a5825c9db0", ["h1a", "h1b"], [1.29]),
    ("e35518fff3a7", ["h2", "h3", "h4"], [7.41, 11.43]),
    ("245194b18d05", ["h5a", "h5b", "h5c"], [3.08, 7.37]),
    ("668df3fce100", ["h6a", "h6b"], [6.60]),
]


def main():
    import torch
    from transformers import pipeline
    os.makedirs(OUT, exist_ok=True)
    for key, clip in WHOLE.items():
        shutil.copyfile(os.path.join(PORTAL, clip + ".wav"), os.path.join(OUT, f"Heartroot_{key}.wav"))

    asr = pipeline("automatic-speech-recognition", model="openai/whisper-small.en", device=0 if torch.cuda.is_available() else -1)
    for source, keys, cuts in SPLITS:
        audio, rate = sf.read(os.path.join(PORTAL, source + ".wav"), dtype="float32")
        edges = [0.0] + cuts + [len(audio) / rate]
        for key, start, end in zip(keys, edges, edges[1:]):
            piece = audio[int(start * rate):int(end * rate)]
            sf.write(os.path.join(OUT, f"Heartroot_{key}.wav"), piece, rate)
            mono = piece if piece.ndim == 1 else piece.mean(axis=1)
            print(f"{key}: {start:.2f}-{end:.2f} s -> {asr({'raw': mono, 'sampling_rate': rate})['text'].strip()}")
    # The whole lines of the first cut, now in pieces.
    for gone in ("h1", "h5", "h6"):
        path = os.path.join(OUT, f"Heartroot_{gone}.wav")
        if os.path.isfile(path):
            os.remove(path)
            if os.path.isfile(path + ".meta"):
                os.remove(path + ".meta")


if __name__ == "__main__":
    main()
