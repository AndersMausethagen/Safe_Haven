"""The licence trail of the game's AI-made sound effects: Tools/Audio/licence_manifest.json, which LocalSpawn's
licence_report reads (python licence_report.py "D:\\Safe Haven\\Safe Haven" --notices NOTICES.md).

The picked MOSS-SoundEffect and Stable Audio 3 takes were copied into Assets/_Project/Audio/SFX by the pick scripts
(the Sound picks pages, 2026-11-14 to 12-01) without the recipe LocalSpawn writes into a WAV, so the report could not
see them. Each one is named here with the model that made it, found from its file name and folder:

  - a "MOSS" or "moss" tag (Click MOSS 1.wav, skill_lunge_moss_v2.wav, impact_stomp_moss1_r_reworked.wav):
    MOSS-SoundEffect v2 ("sfx-moss", Apache-2.0)
  - a "Stable" or "stable" tag (Altar Select Stable 1.wav, break_crate_v1_stable.wav): Stable Audio 3 Medium ("sfx",
    Stability AI Community License: free under US$1M yearly revenue, registration for commercial use)
  - Safe Haven Impacts/LocalSpawn/*_localspawn.wav: MOSS-SoundEffect v2 (commit d5ef74635: "25 new SoundDefinitions in
    Audio/Sounds/Impacts, made from the LocalSpawn (MOSS-SoundEffect v2) takes"; bca729de8 added the second takes)

A take reworked in Python from an AI take (Remakes/*_reworked, variations.py's splices) keeps its source's model.
Each entry's evidence is the commit that added the file. Nothing under Assets is written.

Run from the project root after new picks land: python Tools/Audio/ai_sound_manifest.py [--check]
--check only compares: it exits 1 when the manifest on disk is out of date.
"""
import argparse
import json
import os
import re
import subprocess
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
SFX = "Assets/_Project/Audio/SFX"
MANIFEST = os.path.join(os.path.dirname(os.path.abspath(__file__)), "licence_manifest.json")
SOUND_TYPES = (".wav", ".ogg", ".mp3", ".flac")

# A model tag in a file name: a word of its own, or before a digit ("moss1"), never inside another word.
TAG = re.compile(r"(?i)(?:^|[ _\-])(moss|stable)(?=[ _\-\d.]|$)")
LOCALSPAWN_FOLDER = "Safe Haven Impacts/LocalSpawn"
MODELS = {"moss": "sfx-moss", "stable": "sfx", "localspawn": "sfx-moss"}
LOCALSPAWN_EVIDENCE = "d5ef74635: the LocalSpawn impact takes are MOSS-SoundEffect v2 (its commit message)"


def model_of(relative):
    """The registry key of the model that made an SFX file (path relative to SFX, '/'-separated), or None."""
    folder, name = os.path.split(relative)
    stem = os.path.splitext(name)[0]
    found = {match.lower() for match in TAG.findall(stem)}
    if folder.replace("\\", "/") == LOCALSPAWN_FOLDER and stem.lower().endswith("_localspawn"):
        found.add("localspawn")
    models = {MODELS[tag] for tag in found}
    if len(models) > 1:
        raise ValueError(f"{relative}: names more than one model ({', '.join(sorted(found))})")
    return models.pop() if models else None


def added_by(paths):
    """{path: "<commit> <subject>"} of the commit that added each path (one git log over the SFX folder)."""
    out = subprocess.run(["git", "log", "--diff-filter=A", "--name-only", "--format=@@%h %s", "--", SFX],
                         cwd=ROOT, capture_output=True, text=True, encoding="utf-8", check=True).stdout
    found, commit = {}, ""
    for line in out.splitlines():
        if line.startswith("@@"):
            commit = line[2:].strip()
        elif line.strip():
            found.setdefault(line.strip(), commit)  # newest first: a file re-added keeps its latest adding commit
    return {path: found.get(path, "") for path in paths}


def spliced_takes():
    """File names of the takes Tools/Audio/variations.py makes from other takes (its WANTED list's new takes)."""
    try:
        with open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "variations.py"), encoding="utf-8") as f:
            return set(re.findall(r'\("([^"]+\.wav)", "(?:splice|single)"', f.read()))
    except OSError:
        return set()


def build():
    """The manifest: every AI-made SFX file with its model and evidence."""
    entries = {}
    base = os.path.join(ROOT, *SFX.split("/"))
    for folder, _dirs, files in os.walk(base):
        for name in files:
            if not name.lower().endswith(SOUND_TYPES):
                continue
            relative = os.path.relpath(os.path.join(folder, name), base).replace(os.sep, "/")
            model = model_of(relative)
            if model:
                entries[f"{SFX}/{relative}"] = {"models": [model]}
    commits = added_by(list(entries))
    spliced = spliced_takes()
    for path, entry in entries.items():
        evidence = commits.get(path) or "not committed yet"
        if path.endswith("_localspawn.wav"):
            evidence = f"{LOCALSPAWN_EVIDENCE}; added in {evidence}"
        if "_reworked" in path or path.rsplit("/", 1)[-1] in spliced:
            evidence += " (reworked in Python from the AI takes)"
        entry["evidence"] = evidence[:240]
    counts = {}
    for entry in entries.values():
        counts[entry["models"][0]] = counts.get(entry["models"][0], 0) + 1
    return {
        "schema": 1,
        "about": "AI-made sound effects in the game, for LocalSpawn's licence_report (written by "
                 "Tools/Audio/ai_sound_manifest.py; do not edit by hand).",
        "base": "../..",
        "counts": dict(sorted(counts.items())),
        "files": dict(sorted(entries.items())),
    }


def main(argv=None):
    p = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    p.add_argument("--check", action="store_true", help="Only compare with the manifest on disk")
    a = p.parse_args(argv)
    manifest = build()
    text = json.dumps(manifest, indent=2, ensure_ascii=False) + "\n"
    if a.check:
        try:
            with open(MANIFEST, encoding="utf-8") as f:
                same = json.load(f)["files"] == manifest["files"]
        except (OSError, ValueError, KeyError):
            same = False
        print("up to date" if same else "out of date: run python Tools/Audio/ai_sound_manifest.py")
        return 0 if same else 1
    with open(MANIFEST, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)
    print(f"{len(manifest['files'])} AI-made sound effects: {manifest['counts']} -> {os.path.relpath(MANIFEST, ROOT)}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
