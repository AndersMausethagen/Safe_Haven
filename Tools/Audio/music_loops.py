"""Seamless loop versions of the game's three default music tracks (Resources/AudioSettings.asset): the Haven's
exploring music, the combat music and the ward-breach music.

Today each plays as a one-track playlist on AudioSource.loop: the whole MP3 runs to its ending and jumps back to its
first bar, with whatever silence the MP3 encoder padded at both ends, and the combat track's 15 s intro (MusicTrack
startAt 15) comes back on every loop. Here each becomes an intro, played once, and a loop body that repeats without a
seam (LocalSpawn's audio_loops: PyMusicLooper finds loop points on the beat, the body's end is blended into the audio
just before its start). The MusicLayers/AudioManager patch in Tools/Audio/Staging/Patches plays them gaplessly.

Writes, all outside Assets (a build is running; copy them in afterwards):
  Tools/Audio/Staging/Assets/_Project/Audio/Music/Loops/<Track>_intro.wav and <Track>_loop.wav
  Tools/Audio/Staging/Music Loops/loops.json         the loop points and lengths the patch's import step reads
  Tools/Audio/Staging/Music Loops/index.html         a listening page: each seam before and after, and intro into loop
  Tools/Audio/Staging/Music Loops/clips/*.wav        the 12 s clips the page plays

Run (CPU only, about 2.5 minutes a track):
  D:\\ComfyUI\\.venv\\Scripts\\python.exe Tools/Audio/music_loops.py [haven combat breach] [--page-only]
--page-only rewrites the page and the wrap measurements from the clips already made.
"""
import html
import json
import os
import shutil
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
AGENT = r"D:\ComfyUI\agent"
STAGING = os.path.join(ROOT, "Tools", "Audio", "Staging")
LOOPS_DIR = os.path.join(STAGING, "Assets", "_Project", "Audio", "Music", "Loops")
PAGE_DIR = os.path.join(STAGING, "Music Loops")
CLIPS_DIR = os.path.join(PAGE_DIR, "clips")
ASSET_LOOPS = "Assets/_Project/Audio/Music/Loops"

# key: (title, source under the project, where it plays, MusicTrack.startAt in AudioSettings)
TRACKS = {
    "haven": ("Heartwood Sanctuary", "Assets/_Project/Audio/Safe Haven - Heartwood Sanctuary.mp3",
              "AudioSettings › Default Exploring (the Haven)", 0.0),
    "combat": ("Roots Against the Dark", "Assets/_Project/Audio/Safe Haven - Roots Against the Dark.mp3",
               "AudioSettings › Default Combat (starts at 15 s)", 15.0),
    "breach": ("Raid Last Minute", "Assets/_Project/Audio/Placeholder/Safe Haven - Raid last minute.mp3",
               "AudioSettings › Breach (the Haven under attack)", 0.0),
}
MIN_SHARE = 0.5          # a loop body at least half the track: the long loop repeats least
SCORE_SLACK = 0.01       # among candidates this close to the best score, the longest loop wins
JOIN_S = 6.0
QUIET_DB = 40.0          # a 20 ms stretch this far under the clip's loudest counts as near-silence


def wrap_facts(path, loops):
    """What a wrap clip (JOIN_S before the join, JOIN_S after) does at its middle: seconds of near-silence within 3 s
    of the join, and the loudness step from the second before it to the second after (dB). A fade-out running into
    the first bar again shows as both; the click measure (jump_db) does not see it."""
    import numpy as np
    data, rate = loops.read_audio(path)
    mono = data.mean(axis=0).astype(np.float64)
    middle, window = mono.size // 2, int(0.02 * rate)
    blocks = mono[: mono.size // window * window].reshape(-1, window)
    level = 10 * np.log10((blocks ** 2).mean(axis=1) + 1e-12)
    centre, span = middle // window, int(3.0 / 0.02)
    quiet = float((level[max(0, centre - span):centre + span] < level.max() - QUIET_DB).sum() * 0.02)
    second = lambda part: 10 * np.log10((part ** 2).mean() + 1e-12)  # noqa: E731
    step = float(second(mono[middle:middle + rate]) - second(mono[middle - rate:middle]))
    return {"quiet_s": round(quiet, 2), "step_db": round(step, 1)}


def pick(candidates, rate=44100, start_at=0.0):
    """The loop to use: the longest of the candidates scoring within SCORE_SLACK of the best, among those that start
    at or after the track's startAt (a loop starting earlier would bring back, on every wrap, the intro the game
    skips). None when no candidate starts late enough."""
    late = [c for c in candidates if c["start"] >= start_at * rate]
    if not late:
        return None
    best = max(c["score"] for c in late)
    near = [c for c in late if c["score"] >= best - SCORE_SLACK]
    return max(near, key=lambda c: (c["end"] - c["start"], c["score"]))


def make(key, loops):
    title, source, where, start_at = TRACKS[key]
    path = os.path.join(ROOT, *source.split("/"))
    found = loops.find_loops(path, min_share=MIN_SHARE, count=30)
    chosen = pick(found["candidates"], found["rate"], start_at)
    if chosen is None:
        # Every good pair starts inside the part the game skips: look again near startAt, ending where the best did.
        ending = pick(found["candidates"])["end"] / found["rate"]
        if found.get("decoded"):
            shutil.rmtree(os.path.dirname(found["decoded"]), ignore_errors=True)
        print(f"  no loop point after {start_at:g} s; looking near {start_at + 1:g} s to {ending:.1f} s", flush=True)
        found = loops.find_loops(path, min_share=MIN_SHARE, count=30, approx=(start_at + 1.0, ending))
        chosen = pick(found["candidates"], found["rate"], start_at)
    try:
        if chosen is None:
            raise RuntimeError(f"{title}: no loop point at or after its startAt ({start_at:g} s)")
        out = loops.export_loop(path, chosen, out_dir=LOOPS_DIR, name=title, analysed=found["decoded"])
    finally:
        if found.get("decoded"):
            shutil.rmtree(os.path.dirname(found["decoded"]), ignore_errors=True)
    os.makedirs(CLIPS_DIR, exist_ok=True)
    clips = {}
    for part in ("seam", "seam_before"):
        clips[part] = os.path.join(CLIPS_DIR, os.path.basename(out[part]))
        shutil.move(out[part], clips[part])
    if out["intro"]:
        intro, rate = loops.read_audio(out["intro"])
        body, _ = loops.read_audio(out["loop"])
        n = int(JOIN_S * rate)
        import numpy as np
        join = np.concatenate([intro[:, -n:], body[:, :n]], axis=1)
        clips["join"] = os.path.join(CLIPS_DIR, f"{title}_intro_into_loop.wav")
        loops.ga._write_wav16(clips["join"], join, rate)
    rel = lambda p: os.path.relpath(p, ROOT).replace(os.sep, "/") if p else None  # noqa: E731
    return {"wrap_before": wrap_facts(clips["seam_before"], loops), "wrap_after": wrap_facts(clips["seam"], loops),
            "key": key, "title": title, "source": source, "plays": where, "start_at": start_at,
            "intro": rel(out["intro"]), "loop": rel(out["loop"]),
            "asset_intro": f"{ASSET_LOOPS}/{os.path.basename(out['intro'])}" if out["intro"] else None,
            "asset_loop": f"{ASSET_LOOPS}/{os.path.basename(out['loop'])}",
            "rate": out["rate"], "start": out["start"], "end": out["end"], "score": chosen["score"],
            "loudness_difference_db": chosen["loudness_difference"], "loop_seconds": out["loop_seconds"],
            "intro_seconds": out["intro_seconds"], "gain_db": out["gain_db"], "jump_db": out["jump_db"],
            "jump_before_db": out["jump_before_db"], "candidates": len(found["candidates"]),
            "clips": {k: os.path.relpath(v, PAGE_DIR).replace(os.sep, "/") for k, v in clips.items()}}


def page(results):
    """The listening page: per track, the wrap as the game plays it today, the loop's wrap, and the intro's join."""
    def player(src, label, note):
        return (f'<div class="clip"><div class="label">{html.escape(label)}</div><audio controls preload="none" '
                f'src="{html.escape(src)}"></audio><div class="note">{html.escape(note)}</div></div>')

    rows = []
    for r in results:
        clips = r["clips"]
        before, after = r["wrap_before"], r["wrap_after"]
        players = [player(clips["seam_before"], "Before: the game's loop today",
                          f"The file's last {JOIN_S:.0f} s, then its first {JOIN_S:.0f} s (the whole MP3 on loop). "
                          f"{before['quiet_s']:.1f} s near-silent at the wrap, loudness step {before['step_db']:+.1f} dB, "
                          f"click {r['jump_before_db']:+.1f} dB."),
                   player(clips["seam"], "After: the loop's wrap",
                          f"The loop's last {JOIN_S:.0f} s, then its first {JOIN_S:.0f} s. {after['quiet_s']:.1f} s "
                          f"near-silent, loudness step {after['step_db']:+.1f} dB, click {r['jump_db']:+.1f} dB.")]
        if "join" in clips:
            players.append(player(clips["join"], "Intro into the loop",
                                  "Played once when the music starts; the loop follows on the next sample."))
        facts = (f"Loop {r['loop_seconds']:.1f} s from {r['start'] / r['rate']:.2f} s to {r['end'] / r['rate']:.2f} s "
                 f"of {r['source'].rsplit('/', 1)[-1]} · intro {r['intro_seconds']:.1f} s · PyMusicLooper score "
                 f"{r['score']:.3f} · loudness step {r['loudness_difference_db']:.1f} dB · plays in: {r['plays']}")
        rows.append(f'<section><h2>{html.escape(r["title"])}</h2><p class="facts">{html.escape(facts)}</p>'
                    f'<div class="row">{"".join(players)}</div></section>')
    style = ("body{font:15px/1.45 system-ui,sans-serif;background:#16130f;color:#e8e0d0;margin:32px;max-width:1100px}"
             "h1{font-weight:600}h2{margin:28px 0 4px}.facts{color:#b8ad98;margin:0 0 10px}"
             ".row{display:flex;gap:18px;flex-wrap:wrap}.clip{background:#221d17;border-radius:8px;padding:12px 14px;"
             "width:330px}.label{font-weight:600;margin-bottom:6px}.note{color:#b8ad98;font-size:13px;margin-top:6px}"
             "audio{width:100%}")
    intro = ("Listen to the middle of each clip: that is where the music wraps. Near-silent: seconds within 3 s of "
             "the wrap that are 40 dB under the loudest part (a fade-out before the music starts over). Loudness step: "
             "the second after the wrap against the second before. Click: the sample step across the wrap against "
             "the music's own sample-to-sample movement (near 0 dB or below is as smooth as the recording). Agents "
             "cannot hear: the verdict is yours.")
    return (f"<!DOCTYPE html><html><head><meta charset='utf-8'><title>Music loops: listen to the seams</title>"
            f"<style>{style}</style></head><body><h1>Music loops: before and after</h1><p>{html.escape(intro)}</p>"
            f"{''.join(rows)}</body></html>")


def main(argv=None):
    argv = list(argv if argv is not None else sys.argv[1:])
    page_only = "--page-only" in argv
    keys = [k for k in argv if k in TRACKS] or list(TRACKS)
    sys.path.insert(0, AGENT)
    import audio_loops as loops
    os.makedirs(LOOPS_DIR, exist_ok=True)
    os.makedirs(PAGE_DIR, exist_ok=True)
    manifest = os.path.join(PAGE_DIR, "loops.json")
    done = {}
    if os.path.isfile(manifest):
        with open(manifest, encoding="utf-8") as f:
            done = {r["key"]: r for r in json.load(f)["tracks"]}
    for key in keys:
        if page_only:
            if key in done:
                clips = {k: os.path.join(PAGE_DIR, v) for k, v in done[key]["clips"].items()}
                done[key].update(wrap_before=wrap_facts(clips["seam_before"], loops),
                                 wrap_after=wrap_facts(clips["seam"], loops))
            continue
        print(f"{TRACKS[key][0]}: finding loop points...", flush=True)
        done[key] = make(key, loops)
        print(f"  {loops.summary(done[key])}", flush=True)
    results = [done[k] for k in TRACKS if k in done]
    with open(manifest, "w", encoding="utf-8", newline="\n") as f:
        json.dump({"about": "Loop versions of the default music tracks (Tools/Audio/music_loops.py).",
                   "tracks": results}, f, indent=2)
        f.write("\n")
    with open(os.path.join(PAGE_DIR, "index.html"), "w", encoding="utf-8", newline="\n") as f:
        f.write(page(results))
    print(f"Listening page: {os.path.join(PAGE_DIR, 'index.html')}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
