"""Tiling textures for the building kit that Poly Haven has no scan of, made with LocalSpawn's image model and turned into
a scan-like set beside the others in Assets/_Project/Art/Haven/Kit/Textures (<name>_diff.jpg, _nor_gl.jpg, _arm.jpg,
_disp.png), which building_kit.py and AgentScripts/BuildStructureModels.cs (KitMaterials) use like the scans.

- hay: loose dry hay and straw, for stalls, racks, heaps and barns (the Stable).

One code path with LocalSpawn's Materials tab: the image is made seamless by texture_tools.crossfade_tileable (cross-faded
with itself shifted half a tile), the maps are LocalSpawn's own estimate from the colour (material_maps, CPU), and
material_maps' Kit set target packs them (_arm: R occlusion, G roughness, B metallic; 16-bit _disp), writes the set's
_material.json (tile size and licence line) and its row in Kit/LICENSE.md, with the real size of one tile (building_kit's
TILE).

Run with LocalSpawn's Python (Unity may stay open: the image model is VRAM only):
  D:\\ComfyUI\\.venv\\Scripts\\python.exe Tools/LocalSpawn/kit_textures.py [name ...] [--force] [--out FOLDER]
--out writes the set under FOLDER instead of the project (FOLDER/Art/Haven/Kit/Textures), to compare before replacing.
"""
import glob
import os
import subprocess
import sys

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
AGENT = r"D:\ComfyUI\agent"
PYTHON = r"D:\ComfyUI\.venv\Scripts\python.exe"
OUT = os.path.join(ROOT, "Assets", "_Project", "Art", "Haven", "Kit", "Textures")
WORK = os.path.join(HERE, "KitTextures")
SIZE = 1024

TEXTURES = {
    "hay": dict(seed=9101, prompt="Seamless tileable texture seen straight down from above and filling the whole frame edge to edge: a "
                                  "thick even layer of loose dry golden hay and pale straw, thin stalks lying crossed in every direction, "
                                  "a few darker brown dried grass blades among them, evenly lit, photographic, high detail. No ground "
                                  "showing, no shadows from outside, no objects, no border.", strength=6.0, tile_m=1.0),
}
# The own estimate's settings for a loose, matte surface: straws in the light are high, roughness high, no metal.
MAP_SETTINGS = dict(delight=0.2, height_detail=0.6, height_scale=0.08, ao_strength=0.65, ao_radius=0.012, roughness=0.88,
                    roughness_variation=0.25, metallic=0.0)


def generate(name, spec):
    os.makedirs(WORK, exist_ok=True)
    source = os.path.join(WORK, f"{name}.png")
    if os.path.exists(source) and "--force" not in sys.argv:
        return source
    subprocess.run([PYTHON, "generate_image.py", "--style", "None", "--width", str(SIZE), "--height", str(SIZE), "--seed", str(spec["seed"]),
                    "--out-dir", WORK, "--name", name, spec["prompt"]], cwd=AGENT, check=True)
    made = sorted(glob.glob(os.path.join(WORK, f"{name}_*.png")))
    os.replace(made[-1], source)
    subprocess.run([PYTHON, "generate_image.py", "--stop"], cwd=AGENT)
    return source


def seamless(image):
    """The image made tileable by LocalSpawn's cross-fade (texture_tools.crossfade_tileable)."""
    sys.path.insert(0, AGENT)
    import texture_tools
    return texture_tools.crossfade_tileable(image)


def maps(name, colour, spec, source=None, out_root=None):
    """The kit set from the seamless colour: LocalSpawn's own estimate, packed and written by material_maps' Kit set
    target (with its licence line and LICENSE.md row). source: the generated picture, whose recipe names the model."""
    sys.path.insert(0, AGENT)
    import licence_report
    import material_maps
    import texture_tools
    tile = os.path.join(WORK, f"{name}_tile.png")
    colour.save(tile)
    if source:
        texture_tools.keep_recipe(source, tile)
    # strength was the slope scale of the old copy of the maths: x0.3 gives the hay the same relief (mean |xy| 0.26).
    settings = material_maps.settings_with_defaults(dict(MAP_SETTINGS, normal_strength=spec["strength"] * 0.3))
    full = material_maps.load_maps(tile, settings)
    art = os.path.join(out_root, "Art") if out_root else os.path.dirname(os.path.dirname(os.path.dirname(OUT)))
    written = material_maps.export_unity(tile, os.path.join(art, "Generated"), name=name, maps=full, target="kit",
                                         tile_m=spec["tile_m"],
                                         made_with=licence_report.material_made_with(tile, maps_from="own"))
    print("KIT TEXTURE", name, "->", os.path.dirname(written["base"]))
    return written


def main():
    args = sys.argv[1:]
    out_root = args[args.index("--out") + 1] if "--out" in args else None
    skip = {out_root} if out_root else set()
    wanted = [a for a in args if not a.startswith("--") and a not in skip] or list(TEXTURES)
    for name in wanted:
        spec = TEXTURES[name]
        source = generate(name, spec)
        colour = seamless(Image.open(source).convert("RGB").resize((SIZE, SIZE), Image.LANCZOS))
        maps(name, colour, spec, source, out_root)


if __name__ == "__main__":
    main()
