"""Generate Safe Haven's solid gathering models with LocalSpawn and make them game-ready (see gathering_manifest.json).

Phases (each skips what already exists, so it can be stopped and rerun):
  images  concept image per look (LocalSpawn image model, style "3D source (flat lit)")   -> <out>/<asset>/<key>/concept.png
  3d      Hunyuan3D shape + UltraTex texture, game quality, 2048 maps, high normal map  -> <out>/<asset>/<key>/*.glb
  sprites leaf / flower / grass sprites for the leaf-card plants (transparent PNGs)       -> <out>/Sprites/<asset>/<name>.png
          (Tools/Blender/plant_nodes.py lays them out on each plant's sprite sheet)
  ingest  Tools/Blender/ingest_generated.py per asset: atlas, LODs, collider, height/moss masks, glow
          -> Assets/_Project/Art/Gathering/<asset>/ (then run AgentScripts/BuildGatheringModels.cs in Unity)
          LOD0 is the measured game-ready budget (game_ready_props.py: measured on each look's source first, the
          ingested LOD0 scored the same way after; SH_NO_GAME_READY=1 keeps the old view budget)

Run with LocalSpawn's Python (Unity closed: generation needs ~13 GB RAM):
  D:\\ComfyUI\\.venv\\Scripts\\python.exe Tools/LocalSpawn/generate_gathering.py [--group NAME] [images|3d|sprites|ingest|all] [asset ...]

Other groups of models use the same phases: --group structures reads structures_manifest.json, works in
Tools/LocalSpawn/Structures and writes to the manifest's "art" folder (then AgentScripts/BuildStructureModels.cs).
An asset with "kit" (its Blender script) is a building made from the building kit (Tools/Blender/building_kit.py):
only its concept image is generated here, as the guide the script is written after.
A manifest asset may set texture_size (1024, 2048 or 4096: the generated maps and the baked atlas), quality
(LocalSpawn's: game or hero), mesh_budget (triangles of the generated mesh: at least the asset's lod0_triangles) and
generate_args (more generate_3d.py switches), model (hunyuan3d, or trellis2: MIT) and texturer (ultratex, or builtin: the
shape model's own); a look may set the last five as well.

The 3d phase keeps LocalSpawn's ComfyUI up between models (each would otherwise load its models again) and stops it
when the phase is done.
"""
import glob
import json
import os
import subprocess
import sys

import game_ready_props

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
AGENT = r"D:\ComfyUI\agent"
PYTHON = r"D:\ComfyUI\.venv\Scripts\python.exe"
BLENDER = r"C:\Program Files\Blender Foundation\Blender 5.2\blender.exe"
ARGS = sys.argv[1:]
GROUP = "gathering"
if "--group" in ARGS:
    at = ARGS.index("--group")
    GROUP = ARGS[at + 1].lower()
    del ARGS[at:at + 2]
MANIFEST = os.path.join(HERE, f"{GROUP}_manifest.json")
# Groups whose ingest takes the measured game-ready budget (the user approved it for the props, 2026-12-06). Measured on
# 2026-12-06, the Haven's structures would rise from 55,593 to 68,500 triangles (15 of 23 looks up) and the gathering
# nodes from 40,565 to 48,000 (Small Rocks to 3,000, over ModelBudgetTests' 2,500 for a node under a metre): their old
# view budgets sit below the look threshold. Add a group here once that trade is decided (SH_GAME_READY_GROUPS too).
GAME_READY_GROUPS = set(filter(None, (g.strip().lower() for g in os.environ.get("SH_GAME_READY_GROUPS", "props").split(","))))
OUT = os.path.join(HERE, GROUP.capitalize())


def run(cmd, cwd=None, log=None, env=None):
    print(">", " ".join(f'"{c}"' if " " in c else c for c in cmd), flush=True)
    with open(log, "a", encoding="utf-8") if log else open(os.devnull, "w") as sink:
        result = subprocess.run(cmd, cwd=cwd, stdout=sink if log else None, stderr=subprocess.STDOUT if log else None,
                                env={**os.environ, **env} if env else None)
    if result.returncode != 0:
        print(f"  failed ({result.returncode})" + (f", see {log}" if log else ""), flush=True)
    return result.returncode == 0


def looks(manifest, wanted):
    for asset in manifest["assets"]:
        if wanted and asset["asset"] not in wanted:
            continue
        for look in asset["looks"]:
            folder = os.path.join(OUT, asset["asset"], look["key"])
            os.makedirs(folder, exist_ok=True)
            yield asset, look, folder


def concept_check(path):
    """LocalSpawn's check of a concept before 3D, {ok, issues, ...}; passes when it can't run (advice, not a gate)."""
    out = subprocess.run([PYTHON, "concept_check.py", path], cwd=AGENT, capture_output=True, text=True)
    try:
        return json.loads(out.stdout.strip().splitlines()[-1])
    except (ValueError, IndexError):
        return {"ok": True, "issues": [], "error": (out.stderr or "")[-300:]}


def comfy_running():
    """Whether a ComfyUI server answers on LocalSpawn's port: one already running belongs to someone else (the LocalSpawn
    app, another run), and the phases leave it running when they finish (generate_image --stop kills any server)."""
    import urllib.request
    try:
        with urllib.request.urlopen("http://127.0.0.1:8188/queue", timeout=3):
            return True
    except Exception:
        return False


def images(manifest, wanted):
    started = False
    others = comfy_running()  # the LocalSpawn app's server: not this phase's to stop
    for asset, look, folder in looks(manifest, wanted):
        concept = os.path.join(folder, "concept.png")
        if os.path.exists(concept) or not look["prompt"].strip():
            continue  # made already, or an adopted model with no concept (ingest only)
        started = True
        prompt = f"{look['prompt']} {manifest['common']}"
        # Checked before any 3D (LocalSpawn's concept_check: cut off, several objects, too small, busy background); a
        # failing picture is drawn again on another seed, at most twice, and the best of the tries kept.
        best = None
        for attempt in range(3):
            seed = look["seed"] + 1000 * attempt
            ok = run([PYTHON, "generate_image.py", "--style", "3D source (flat lit)", "--width", "1024", "--height", "1024",
                      "--seed", str(seed), "--out-dir", folder, "--name", "concept", "--keep-loaded", prompt], cwd=AGENT,
                     log=os.path.join(folder, "image.log"))
            made = sorted(glob.glob(os.path.join(folder, "concept_*.png")))
            if not (ok and made):
                break
            found = concept_check(made[-1])
            tried = os.path.join(folder, f"concept_try{attempt}.png")
            os.replace(made[-1], tried)
            if best is None or len(found["issues"]) < len(best[1]["issues"]):
                best = (tried, found, seed)
            if found["ok"]:
                break
        if best:
            os.replace(best[0], concept)
            for leftover in glob.glob(os.path.join(folder, "concept_try*.png")):
                os.remove(leftover)
            with open(os.path.join(folder, "concept_check.json"), "w", encoding="utf-8") as f:
                json.dump({"seed": best[2], **best[1]}, f, indent=1)
            if not best[1]["ok"]:
                print(f"  {asset['asset']} {look['key']}: concept check: {'; '.join(best[1]['issues'])}", flush=True)
    if started and not others and len(ARGS) > 0 and ARGS[0] == "images":
        run([PYTHON, "generate_image.py", "--stop"], cwd=AGENT)  # "all" goes on to the 3d phase, which stops it


def shapes(manifest, wanted):
    started = False
    others = comfy_running()  # the LocalSpawn app's server: not this phase's to stop
    for asset, look, folder in looks(manifest, wanted):
        concept = os.path.join(folder, "concept.png")
        if asset.get("kit") or not os.path.exists(concept) or glob.glob(os.path.join(folder, "**", "*.glb"), recursive=True):
            continue  # built in Blender from the kit after its concept; no concept yet; or made already
        started = True
        # quality: LocalSpawn's mesh size (game 10k faces, hero 30k: a building's LOD0 can't exceed what it is given);
        # generate_args: more of generate_3d.py's switches for this asset or look, e.g. ["--watertight"] for a mesh
        # that comes out in open sheets, ["--ultratex-resolution", "2048"] for a large one's texture.
        extra = [str(a) for a in asset.get("generate_args", []) + look.get("generate_args", [])]
        budget = look.get("mesh_budget", asset.get("mesh_budget"))
        if budget:
            extra += ["--mesh-budget", str(budget)]
        # model: the shape model (hunyuan3d by default; trellis2 is MIT). texturer: ultratex (default) or builtin
        # (the shape model's own texture: TRELLIS.2's keeps the whole take MIT, painted = no metal guesses).
        model = look.get("model", asset.get("model", "hunyuan3d"))
        texturer = look.get("texturer", asset.get("texturer", "ultratex"))
        texture = ["--ultratex"] if texturer == "ultratex" else ["--material", "painted"]
        run([PYTHON, "generate_3d.py", "--image", concept, "--model", model,
             "--quality", look.get("quality", asset.get("quality", "game"))] + texture + [
             "--texture-size", str(asset.get("texture_size", 2048)), "--normal-map", "high", "--target", "unity", "--format", "glb", "--out-dir", folder,
             "--name", "model", "--seed", str(look.get("shape_seed", look["seed"])), "--keep-loaded"] + extra, cwd=AGENT,
            log=os.path.join(folder, "3d.log"))
    if started and not others:
        run([PYTHON, "generate_image.py", "--stop"], cwd=AGENT)  # the server holds ~13 GB of RAM and the GPU


def sprites(manifest, wanted):
    for group in manifest.get("sprites", []):
        if wanted and group["asset"] not in wanted:
            continue
        folder = os.path.join(OUT, "Sprites", group["asset"])
        os.makedirs(folder, exist_ok=True)
        for sprite in group["sprites"]:
            target = os.path.join(folder, sprite["name"] + ".png")
            if os.path.exists(target):
                continue
            ok = run([PYTHON, "generate_image.py", "--style", "None", "--transparent", "--width", "1024", "--height", "1024",
                      "--seed", str(sprite["seed"]), "--out-dir", folder, "--name", sprite["name"],
                      f"{sprite['prompt']} {manifest['sprite_common']}"], cwd=AGENT, log=os.path.join(folder, "sprites.log"))
            made = sorted(p for p in glob.glob(os.path.join(folder, sprite["name"] + "_*.png")))
            if ok and made:
                os.replace(made[-1], target)


def ingest(manifest, wanted):
    for asset in manifest["assets"]:
        if wanted and asset["asset"] not in wanted:
            continue
        glbs, turns, keys = [], [], []
        for look in asset["looks"]:
            found = sorted(glob.glob(os.path.join(OUT, asset["asset"], look["key"], "**", "*.glb"), recursive=True))
            if found:
                glbs.append(found[-1])
                keys.append(look["key"])
                turns += ["--turn", str(look.get("turn", 0))]
        if not glbs:
            continue
        glow = asset.get("glow")
        glow_args = ["--glow-json", json.dumps(glow)] if glow else []
        env = {"SH_LOOK_KEYS": ",".join(keys), "SH_MANIFEST": MANIFEST, "SH_ART": os.path.join(ROOT, *manifest.get("art", "Assets/_Project/Art/Gathering").split("/"))}
        # The measured game-ready budget per look (game_ready_props.py): measured on each look's source first, used by
        # the ingest, then the ingested LOD0 is scored the same way; a look that lost more in the ingest than the
        # allowance is ingested again one candidate higher (at most twice).
        measured = (GROUP in GAME_READY_GROUPS and game_ready_props.applies(asset)
                    and not os.environ.get("SH_NO_GAME_READY"))
        if measured:
            game_ready_props.measure(GROUP, asset)
            env["SH_GAME_READY"] = game_ready_props.work_dir(OUT, asset["asset"])
        command = [BLENDER, "-b", "--factory-startup", "--python", os.path.join(ROOT, "Tools", "Blender", "ingest_generated.py"),
                   "--", ROOT, asset["asset"], str(asset["width"])] + glow_args + turns + glbs
        log = os.path.join(OUT, asset["asset"], "ingest.log")
        if not measured:
            run(command, log=log, env=env)
            continue
        ingest_measured(asset, command, log, env)


def ingest_measured(asset, command, log, env):
    """The ingest of a measured asset, checked: its ingested LOD0 scored against the source (game_ready_props check).
    A miss is answered in this order: smart-project UVs in place of the region unwrap, kept when they score better (the
    regions stretched the texture over Rune Cairn's pile of stones: look diff 9.8 against 5.8); a reference ingest of
    the full mesh (the ingest's own material processing, a brighter rock without UltraTex's false metal, scores too);
    then up to two raises of the budget, one candidate each."""
    def attempt(unwrap):
        if not run(command, log=log, env=dict(env, SH_UNWRAP=unwrap)):
            return None
        return game_ready_props.check(GROUP, asset)

    def missing(results):
        return [k for k, r in (results or {}).items() if not r["passes"]]

    def total(results):
        return sum(r["ingested_diff"] for r in (results or {}).values()) if results else float("inf")

    game_ready_props.clear_reference(OUT, asset)
    # The source's own charts by default (2026-12-07: a fresh unwrap of the reduced mesh lost 3-6x of the texture's
    # detail); the manifest's unwrap, or SH_UNWRAP, picks the older region or smart unwraps, with the trial between them.
    chosen = os.environ.get("SH_UNWRAP") or asset.get("unwrap") or "source"
    if chosen != "source":
        chosen = game_ready_props.chosen_unwrap(OUT, asset) or (None if chosen == "regions" else chosen)
    unwrap = chosen or "regions"
    results = attempt(unwrap)
    if results is None:
        return
    if missing(results) and chosen is None:  # decided once per source (a new source clears the record)
        smart = attempt("smart")
        if total(smart) + 0.25 < total(results):
            results, unwrap = smart, "smart"
        else:
            results = attempt("regions")  # the better one back in place
        game_ready_props.set_unwrap(OUT, asset, unwrap)
    def raised():
        return {k: (game_ready_props.load_record(OUT, asset["asset"], k) or {}).get("raised_to") for k in results}

    def scores():
        return {k: r.get("ingested_diff") for k, r in (results or {}).items()}

    tried = []  # (score per look, raised_to per look) of each checked ingest, to keep each look's best, not the last
    for raises in range(3):
        if missing(results) and raises == 0:
            # The same ingest of the full mesh, into the work folder: what the atlas and bake alone give.
            folder = game_ready_props.prepare_reference(OUT, asset)
            run(command, log=log, env=dict(env, SH_UNWRAP=unwrap, SH_LOD0="full", SH_GAME_READY=folder,
                                           SH_ART=os.path.join(folder, "art")))
            results = game_ready_props.check(GROUP, asset)
        tried.append((scores(), raised()))
        to_raise = [k for k in missing(results) if raises < 2 and game_ready_props.raise_budget(GROUP, asset, k)]
        if not to_raise:
            break
        print(f"  {asset['asset']}: the ingest lost more than the measurement on {to_raise}: again, one candidate higher", flush=True)
        results = attempt(unwrap)
        if results is None:
            return
    tried.append((scores(), raised()))
    # Per look, a higher count is kept only when it scored better by more than the bake's own noise (Bog Body: 8.06 at
    # 5,809, 8.46 at 8,995; Fungus Log A: 6.69 at 5,872, 6.80 at 8,981): otherwise its lowest checked count comes back.
    keep = {}
    for key in tried[-1][1]:
        best_score, best_raise = None, None
        for score, raises in tried:
            if score.get(key) is None:
                continue
            if best_score is None or score[key] + 0.1 < best_score:
                best_score, best_raise = score[key], raises.get(key)
        keep[key] = best_raise
    if keep != tried[-1][1]:
        game_ready_props.set_raised(OUT, asset, keep)
        print(f"  {asset['asset']}: back to each look's best checked budget {keep}", flush=True)
        attempt(unwrap)


def main():
    phase = ARGS[0] if ARGS else "all"
    wanted = set(ARGS[1:])
    with open(MANIFEST, encoding="utf-8") as f:
        manifest = json.load(f)
    if phase in ("images", "all"):
        images(manifest, wanted)
    if phase in ("3d", "all"):
        shapes(manifest, wanted)
    if phase in ("sprites", "all"):
        sprites(manifest, wanted)
    if phase in ("ingest", "all"):
        ingest(manifest, wanted)
    print(GROUP.upper(), "DONE", phase, flush=True)


if __name__ == "__main__":
    main()
