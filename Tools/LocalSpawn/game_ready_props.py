"""The measured game-ready budget for the generated props, run with LocalSpawn's Python (D:\\ComfyUI\\.venv).

LocalSpawn's game_ready.py (D:\\ComfyUI\\agent, research/game_ready/README.md) found the most visible detail for the
fewest triangles, judged from Safe Haven's own cameras: faces no game camera sees are removed, the rest reduced with
meshoptimizer, the normal map re-baked from the full model, and the LOWEST budget whose textured top-down look (pitch
34/50/58 x 8 yaws) stays within game_ready.THRESHOLD of the original's is kept. The user approved it for the props on
2026-12-06 ("go ahead with the plan": the measured look decides each look's LOD0, even below the old 5,000 floor).

Three steps, all called by generate_gathering.py's ingest phase:
  budget  per look: game_ready.make() on the look's own source GLB -> <group>/<asset>/_game_ready/<key>.json
          ({"budget", "tris", "diff", "hidden", ...}; cached by the source file and the method's version) and the
          meshoptimizer result itself (<key>_meshopt.glb: the look the measurement promised).
  reduce  called by Tools/Blender/ingest_generated.py from inside Blender (which has neither moderngl nor
          meshoptimizer): the ingest's own welded, mended mesh in, the faces no camera sees dropped and the rest
          simplified to the chosen budget, the kept triangles out. So the ingest's atlas UVs and its bake still apply.
  check   the ingested LOD0 (<key>_lod0.glb, exported by the ingest in the source's own frame with the baked maps)
          scored with the same Look against the source: what the game gets, not what meshoptimizer promised.

Run by hand: python game_ready_props.py budget|check --group props [asset ...]
             python game_ready_props.py reduce <in.npz> <out.npz>
"""
import glob
import json
import os
import sys
import time

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
AGENT = r"D:\ComfyUI\agent"
if AGENT not in sys.path:
    sys.path.insert(0, AGENT)

# Bumped when this step's output changes (game_ready.VERSION covers the method itself).
VERSION = 2
# LocalSpawn's candidates start at 750; some small props already drew 300-500 (Boundary Stone, Fishing Rod, Waystone), so
# the measurement may go that low too (a count is only taken when its look passes).
LOW_CANDIDATES = (300, 500)
# The ingested LOD0 passes at game_ready.THRESHOLD + this, or within this of a reference ingest of the full mesh (the
# same atlas and bake, nothing reduced). The ingest re-bakes every map into its own atlas, which alone moves the score:
# the pilot's Raider Lean-to scored 5.97 at full resolution and 5.57 at the measured 4,422 triangles (meshoptimizer's
# own result 3.45), the Rune Stone 3.38 at 749 (meshoptimizer 3.36). So the reference ingest is made only for a look
# that misses the plain threshold, and only a look that also loses against it is ingested again, one candidate higher.
INGEST_ALLOWANCE = 0.5
MAX_RAISES = 2  # candidates above the measured budget the ingest check may add
# Texels per metre on seen faces below which the check warns: the default top-down view draws ~73 screen pixels a metre
# at 1080p (ScreenBudget.cs: 147 at 2160p), so less than about one texel per pixel there shows as blur.
MIN_TEXEL_DENSITY = 60


def group_paths(group):
    manifest = os.path.join(HERE, f"{group}_manifest.json")
    return manifest, os.path.join(HERE, group.capitalize())


def source_glb(out, asset, key):
    """The look's source, as generate_gathering.ingest picks it."""
    found = sorted(glob.glob(os.path.join(out, asset, key, "**", "*.glb"), recursive=True))
    return found[-1] if found else None


def applies(asset):
    """Whether the measured budget is used for this asset: not for kit buildings, nor for wheeled things (their wheels
    are cut out of the look after the import). A laid-flat look (lay_flat) is measured on its source as it stands; the
    ingest finds its unseen faces as it lies, and turns the check export back."""
    if asset.get("game_ready") is False or asset.get("kit"):
        return False
    return not (asset.get("wheels") or asset.get("remove"))


def work_dir(out, asset):
    return os.path.join(out, asset, "_game_ready")


def reference_dir(out, asset):
    """Where the reference ingest (SH_LOD0=full) writes its art and its LOD0 check GLBs."""
    return os.path.join(work_dir(out, asset), "reference")


def prepare_reference(out, asset_entry):
    """The reference ingest's folder with a copy of each look's record (the ingest reads them to take the game-ready
    path; SH_LOD0=full then keeps every face)."""
    import shutil
    folder = reference_dir(out, asset_entry["asset"])
    os.makedirs(folder, exist_ok=True)
    for look in asset_entry["looks"]:
        src = record_path(out, asset_entry["asset"], look["key"])
        if os.path.isfile(src):
            shutil.copy2(src, os.path.join(folder, f"{look['key']}.json"))
    return folder


def clear_reference(out, asset_entry):
    """Drop the reference ingest's LOD0s, so a check only compares with one made in this run."""
    for look in asset_entry["looks"]:
        path = os.path.join(reference_dir(out, asset_entry["asset"]), f"{look['key']}_lod0.glb")
        if os.path.isfile(path):
            os.remove(path)


def chosen_unwrap(out, asset_entry):
    """The atlas unwrap an earlier checked ingest chose for the asset ("regions" or "smart"), or None."""
    for look in asset_entry["looks"]:
        record = load_record(out, asset_entry["asset"], look["key"])
        if record and record.get("unwrap"):
            return record["unwrap"]
    return None


def set_unwrap(out, asset_entry, unwrap):
    for look in asset_entry["looks"]:
        record = load_record(out, asset_entry["asset"], look["key"])
        if record is not None:
            record["unwrap"] = unwrap
            save_record(out, asset_entry["asset"], look["key"], record)


def set_raised(out, asset_entry, raised):
    """Each look's raised_to as given ({key: count or None})."""
    for key, value in raised.items():
        record = load_record(out, asset_entry["asset"], key)
        if record is not None:
            record["raised_to"] = value
            save_record(out, asset_entry["asset"], key, record)


def record_path(out, asset, key):
    return os.path.join(work_dir(out, asset), f"{key}.json")


def load_record(out, asset, key):
    try:
        with open(record_path(out, asset, key), encoding="utf-8") as f:
            return json.load(f)
    except (OSError, ValueError):
        return None


def save_record(out, asset, key, record):
    os.makedirs(work_dir(out, asset), exist_ok=True)
    with open(record_path(out, asset, key), "w", encoding="utf-8") as f:
        json.dump(record, f, indent=1)


def stamp(src):
    import game_ready
    st = os.stat(src)
    return {"source_size": st.st_size, "source_mtime": st.st_mtime_ns, "version": [VERSION, game_ready.VERSION],
            "threshold": game_ready.THRESHOLD}


def measure(group, asset_entry, log=print, force=False):
    """The measured budget of each of the asset's looks (cached). Returns {key: record}."""
    import game_ready
    _, out = group_paths(group)
    name = asset_entry["asset"]
    records = {}
    if not applies(asset_entry):
        return records
    for look in asset_entry["looks"]:
        key = look["key"]
        src = source_glb(out, name, key)
        if not src:
            continue
        record = load_record(out, name, key)
        current = stamp(src)
        if (not force and record and all(record.get(k) == v for k, v in current.items())
                and ("budget" in record or "error" in record)):
            records[key] = record
            continue
        started = time.time()
        for stale in (os.path.join(reference_dir(out, name), f"{key}_lod0.glb"),
                      os.path.join(work_dir(out, name), f"{key}_lod0.glb")):
            if os.path.isfile(stale):
                os.remove(stale)  # an ingest of the old source
        promised = os.path.join(work_dir(out, name), f"{key}_meshopt.glb")
        os.makedirs(work_dir(out, name), exist_ok=True)
        try:
            stats = game_ready.make(src, promised, log=lambda m: log(f"  {name} {key}: {m}"),
                                   candidates=LOW_CANDIDATES + tuple(game_ready.CANDIDATES))
            record = dict(current, source=os.path.relpath(src, out), budget=stats["budget"], tris=stats["tris"],
                          diff=stats["diff"], hidden=stats["hidden"], source_tris=stats["source_tris"],
                          seen=stats["source_tris"] - stats["hidden"], unbaked=stats.get("unbaked"),
                          seconds=round(time.time() - started, 1))
        except Exception as error:  # not a single static mesh, a failed bake: the ingest keeps its own budget
            record = dict(current, source=os.path.relpath(src, out), error=f"{type(error).__name__}: {error}")
        log(f"GAME READY {name} {key}: {record.get('source_tris')} -> {record.get('tris')} tris "
            f"(budget {record.get('budget')}, diff {record.get('diff')}){' ' + record['error'] if 'error' in record else ''}")
        save_record(out, name, key, record)
        records[key] = record
    return records


def check(group, asset_entry, log=print):
    """Score each look's ingested LOD0 against its source with the measurement's own Look; written into the record."""
    import game_ready
    _, out = group_paths(group)
    name = asset_entry["asset"]
    results = {}
    for look in asset_entry["looks"]:
        key = look["key"]
        record = load_record(out, name, key)
        lod0 = os.path.join(work_dir(out, name), f"{key}_lod0.glb")
        src = source_glb(out, name, key)
        if record is None or not src or not os.path.isfile(lod0):
            continue
        try:
            scorer = game_ready.Look(src)
        except Exception as error:
            log(f"GAME READY CHECK {name} {key}: not scored ({type(error).__name__}: {error})")
            continue
        try:
            record["ingested_diff"] = scorer.diff(lod0)
            promised = os.path.join(work_dir(out, name), f"{key}_meshopt.glb")
            if os.path.isfile(promised):
                record["diff"] = scorer.diff(promised)  # the same renderer, the same run: comparable
            reference = os.path.join(reference_dir(out, name), f"{key}_lod0.glb")
            if os.path.isfile(reference):
                record["reference_diff"] = scorer.diff(reference)
            else:
                record.pop("reference_diff", None)  # only a reference made in this run counts
        finally:
            scorer.close()
        with open(group_paths(group)[0], encoding="utf-8") as f:
            art = json.load(f).get("art", "Assets/_Project/Art/Gathering")
        budget_file = os.path.join(os.path.dirname(os.path.dirname(HERE)), *art.split("/"), name, f"{name}_Budget.json")
        try:
            with open(budget_file, encoding="utf-8") as f:
                entry = json.load(f)["looks"][f"{name} {key}"]
            record["ingested_tris"] = entry["triangles"]
            record["texel_density"] = entry.get("texel_density")
        except (OSError, ValueError, KeyError):
            pass
        # The look score renders the whole prop at 256 px, where a 3x blurrier texture scores the same (2026-12-07): the
        # baked maps' texels per metre on seen faces are checked against what the game's default view draws.
        density = record.get("texel_density")
        if density is not None and density < MIN_TEXEL_DENSITY:
            log(f"GAME READY CHECK {name} {key}: LOW TEXEL DENSITY {density} px/m (under {MIN_TEXEL_DENSITY}: "
                "more texture than one shared sheet gives, or a fresh unwrap ran)")
        reference = record.get("reference_diff")
        record["passes"] = bool(record["ingested_diff"] <= game_ready.THRESHOLD + INGEST_ALLOWANCE or
                                (reference is not None and record["ingested_diff"] <= reference + INGEST_ALLOWANCE))
        save_record(out, name, key, record)
        log(f"GAME READY CHECK {name} {key}: ingested {record.get('ingested_tris')} tris, look diff "
            f"{record['ingested_diff']} (meshoptimizer alone {record.get('diff')}, full-mesh ingest {reference})"
            f"{'' if record['passes'] else ' FAILS'}")
        results[key] = record
    return results


def raise_budget(group, asset_entry, key):
    """The next candidate above the look's budget (game_ready.CANDIDATES), recorded as raised_to; None at the top."""
    import game_ready
    _, out = group_paths(group)
    record = load_record(out, asset_entry["asset"], key)
    current = record.get("raised_to") or record.get("budget")
    look = next((l for l in asset_entry["looks"] if l["key"] == key), {})
    cap = asset_entry.get("lod0_triangles")
    if current is None or look.get("lod0_budget") or asset_entry.get("lod0_budget") or (cap and current >= cap):
        return None  # the manifest decides this look's count: a higher candidate would change nothing
    options = LOW_CANDIDATES + tuple(game_ready.CANDIDATES)
    if sum(1 for c in options if (record.get("budget") or 0) < c <= current) >= MAX_RAISES:
        return None  # raised twice already on this source, across reruns too
    higher = [c for c in options if c > current and c < record.get("seen", 10 ** 9)]
    if not higher:
        return None  # at the top: the raise it has stays
    record["raised_to"] = higher[0]
    record.setdefault("raised_from", record.get("budget"))
    save_record(out, asset_entry["asset"], key, record)
    return record["raised_to"]


def reduce(src_npz, dst_npz):
    """Blender's mesh in (positions in Blender's Z-up frame, triangles, budget, hide), the kept triangles out, with
    which of them a game camera sees (kept_seen: the ingest gives unseen faces less of the atlas).

    The positions may be split at the source's UV seams (one vertex per position and texture coordinate, as the ingest
    sends them to keep the source's own UVs): meshoptimizer treats vertices that share a position as a seam and only
    collapses along it, so every kept triangle stays inside one of the source's UV charts."""
    import game_ready
    data = np.load(src_npz)
    positions, triangles = data["positions"].astype(np.float64), data["triangles"].astype(np.int64)
    budget, hide = int(data["budget"]), bool(data["hide"])
    y_up = positions[:, [0, 2, 1]] * np.array([1.0, 1.0, -1.0])  # Blender (x, y, z) -> glTF (x, z, -y)
    seen = game_ready.visible_faces(y_up, triangles) if hide else np.ones(len(triangles), bool)
    kept = triangles[seen]
    if budget > 0 and budget < len(kept):
        kept = game_ready.simplify(kept, positions.astype(np.float32), budget)
    kept = np.asarray(kept, np.int64).reshape(-1, 3)
    kept_seen = game_ready.visible_faces(y_up, kept) if len(kept) else np.zeros(0, bool)
    np.savez(dst_npz, triangles=kept, hidden=int((~seen).sum()), seen=int(seen.sum()),
             kept_seen=np.asarray(kept_seen, bool))
    print("GAME READY REDUCE", len(triangles), "->", len(kept), "hidden", int((~seen).sum()),
          "kept unseen", int((~kept_seen).sum()))


def main():
    args = sys.argv[1:]
    if args and args[0] == "reduce":
        reduce(args[1], args[2])
        return
    command = args[0] if args else "budget"
    group = "props"
    if "--group" in args:
        at = args.index("--group")
        group = args[at + 1]
        del args[at:at + 2]
    force = "--force" in args
    wanted = {a for a in args[1:] if a != "--force"}
    manifest_path, _ = group_paths(group)
    with open(manifest_path, encoding="utf-8") as f:
        manifest = json.load(f)
    for asset in manifest["assets"]:
        if wanted and asset["asset"] not in wanted:
            continue
        if command == "budget":
            measure(group, asset, force=force)
        elif command == "check":
            check(group, asset)


if __name__ == "__main__":
    main()
