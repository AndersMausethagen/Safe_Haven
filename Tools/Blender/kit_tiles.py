"""The building kit's tile sizes from the sets themselves.

A kit set exported from LocalSpawn's Materials tab (Export as: Building kit set) writes <base>_material.json beside its
maps in Assets/_Project/Art/Haven/Kit/Textures, with "tile_m" (how many metres one repeat covers) and its licence line.
For the slots wearing such a set, that size wins over building_kit.TILE, so the size typed in LocalSpawn is the size
the walls are mapped at. A sidecar that is not LocalSpawn's (no "made_with"), or has no size, changes nothing.
No bpy here: building_kit imports it in Blender, test_kit_tiles.py runs it with any Python.
"""
import json
import os


def sidecar_tile(kit_folder, base):
    """The metres one repeat of the set <base> covers, from its LocalSpawn sidecar, or None."""
    try:
        with open(os.path.join(kit_folder, base + "_material.json"), encoding="utf-8") as f:
            data = json.load(f)
    except (OSError, ValueError):
        return None
    if not isinstance(data, dict) or not isinstance(data.get("made_with"), dict):
        return None
    try:
        tile = float(data.get("tile_m") or 0)
    except (TypeError, ValueError):
        return None
    return tile if 0 < tile < 1000 else None


def tile_sizes(table, slot_sets, kit_folder):
    """table ({slot: metres}) with each slot whose set (slot_sets: {slot: base name}) has a LocalSpawn size set to it."""
    sizes = dict(table)
    for slot, base in slot_sets.items():
        tile = sidecar_tile(kit_folder, base)
        if tile:
            sizes[slot] = tile
    return sizes
