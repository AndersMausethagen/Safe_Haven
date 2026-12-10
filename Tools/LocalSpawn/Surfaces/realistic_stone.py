r"""Photo-like stones for the generated rocks and cliff pieces, laid on in Unity as their extra surfaces (PropStoneVariants.MakeAll).

The user, 2026-12-08: their texture "looks a bit too cartoonish ... only generate a more realistic texture that we can use as an
alternative" -> the realistic stone. 2026-12-09: "prøv en litt brunere variant også" -> brown; then "forsøk alle" of the
suggested variants: a stone per biome (marsh, dry lichen, frost, heavy moss, Haven granite) and for the story (scorched,
mist-touched, shore).

  candidates [STONE]    seamless 1024 px candidates, three seeds, and a 3x3 tiled preview of each -> Surfaces/<STONE>/candidates/
                        (the realistic stone also tried Juggernaut XI, natively tileable; Z-Image is blended tileable)
  maps STONE CANDIDATE  the chosen candidate's normal, roughness and height (CHORD), packed as the terrain layers are
                        (Color; Normal; Mask: R metallic, G occlusion, B height, A smoothness)
                                                                    -> Assets/_Project/Art/World/Surfaces/<folder>/<folder>_*.png
  grade NAME            the realistic stone's colour graded in Lab for a variant on its normal and mask (brown, marsh,
                        scorched, shore)                       -> Realistic Stone/Realistic Stone <Name>_Color.png
  maps NAME             (old form) maps realistic NAME
  licence [STONE ...]   (re)write each stone's licence line, <folder>_material.json, from the candidate it was made from
                        (PICKS) without making its maps again: LocalSpawn's licence report reads it

Licences: Z-Image is Apache-2.0 (can ship); Juggernaut XI is CC BY-NC-ND 4.0 and CHORD research-only: prototype only, remake
the Normal and Mask maps before a release. `maps` writes the licence line beside them, so the report lists them by itself.
Run with LocalSpawn's Python:
D:\ComfyUI\.venv\Scripts\python.exe Tools/LocalSpawn/Surfaces/realistic_stone.py candidates lichen
"""
import glob
import os
import shutil
import subprocess
import sys

import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", "..", ".."))
AGENT = r"D:\ComfyUI\agent"
PYTHON = r"D:\ComfyUI\.venv\Scripts\python.exe"
SURFACES = os.path.join(ROOT, "Assets", "_Project", "Art", "World", "Surfaces")
VIEW = "seen straight on"
LIGHT = "overcast diffuse daylight, no shadows, no perspective, evenly lit, highly detailed, sharp focus"

# stone -> (Unity folder, candidates folder, prompt)
STONES = {
    "realistic": ("Realistic Stone", "RealisticStone",
                  "Seamless tileable texture, a photograph of a weathered dark grey Norwegian gneiss rock surface " + VIEW
                  + ", fine speckled crystalline grain, faint banding, natural hairline cracks, small scattered patches of pale green "
                  "and ochre-yellow crusty lichen, " + LIGHT),
    # Troll Valley: open, drier, lighter; yellows and whites.
    "lichen": ("Lichen Stone", "LichenStone",
               "Seamless tileable texture, a photograph of a sun-bleached pale grey Norwegian mountain granite rock surface " + VIEW
               + ", dry and weathered, covered in many patches of crusty yellow-green map lichen and white and pale grey crustose "
               "lichen rings, fine grain, natural hairline cracks, " + LIGHT),
    # Frost Peaks: pale, cold granite under rime.
    "frost": ("Frost Granite", "FrostGranite",
              # The first prompt ("pale cold blue-grey ... hoarfrost") came out sky blue, in scale-like plates.
              "Seamless tileable texture, a photograph of a pale light grey alpine granite rock surface " + VIEW
              + ", coarse grain with white quartz and black mica specks, frost-shattered with irregular sharp cracks, a little "
              "white frost rime in the deepest cracks, neutral grey, " + LIGHT),
    # The frost granite's lasting snow (its upper layer).
    "snow": ("Packed Snow", "PackedSnow",
             "Seamless tileable texture, a photograph of a wind-packed old snow surface " + VIEW
             + ", fine granular crust, subtle wind ripples, small ice crystals sparkling, pure white with faint cold blue shading, "
             + LIGHT),
    # The Haven: warmer and friendlier than the wild.
    "granite": ("Haven Granite", "HavenGranite",
                "Seamless tileable texture, a photograph of a weathered Norwegian pink granite rock surface " + VIEW
                + ", coarse grain of rose-pink feldspar, milky quartz and black mica crystals, warm reddish grey, a few small "
                "patches of green moss and pale lichen, " + LIGHT),
    # Where the Mist has taken hold.
    "mist": ("Mist Stone", "MistStone",
             # The first prompt ("pale ashen bleached ... drained of colour, smooth") came out as blank flat grey.
             "Seamless tileable texture, a photograph of a weathered pale ash-grey limestone rock surface " + VIEW
             + ", pitted and rough, natural cracks and small hollows, bleached and drained of colour, thin faint blue-white "
             "mineral veins, cold and lifeless, " + LIGHT),
}
SEEDS = (7101, 7102, 7103)
# The candidate each stone's maps were made from (the commits that laid them on, 2026-12-08/09): its licence line names it.
PICKS = {"realistic": "z-image_7102", "lichen": "z-image_7102", "snow": "z-image_7102", "granite": "z-image_7102",
         "frost": "z-image_7101", "mist": "z-image_7102"}

# Lab grades of the realistic stone: (a* added, b* added, lightness gain, saturation kept). a towards red, b towards yellow.
GRADES = {
    # a+4.5 b+14 picked from 3/9, 4.5/14 and 6/19 (2026-12-09).
    "brown": (4.5, 14.0, 0.97, 1.0),
    # Moss Marsh: wet, dark, a green-olive cast under the moss.
    "marsh": (-5.0, 6.0, 0.72, 1.0),
    # Fire-blackened, with a faint rust of heated iron.
    "scorched": (5.0, 7.0, 0.45, 0.6),
    # Waterside: wet-darkened, slightly olive.
    "shore": (-1.5, 3.0, 0.78, 1.0),
}


def stone(name):
    if name not in STONES:
        raise SystemExit(f"unknown stone {name!r}: {', '.join(STONES)}")
    return STONES[name]


def generate(model, seed, prompt, target, tileable, out):
    scratch = os.path.join(out, "_new")
    shutil.rmtree(scratch, ignore_errors=True)
    os.makedirs(scratch)
    args = [PYTHON, "generate_image.py", prompt, "--model", model, "--width", "1024", "--height", "1024", "--seed", str(seed),
            "--name", "stone", "--out-dir", scratch, "--keep-loaded"] + (["--tileable"] if tileable else [])
    result = subprocess.run(args, cwd=AGENT, capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=1800)
    made = glob.glob(os.path.join(scratch, "*.png"))
    if not made:
        raise RuntimeError(f"{model} {seed}: nothing came back.\n{(result.stdout + result.stderr)[-1200:]}")
    shutil.move(made[0], target)
    shutil.rmtree(scratch, ignore_errors=True)


def candidates(names):
    sys.path.insert(0, AGENT)
    import texture_tools
    try:
        for name in names:
            _, work, prompt = stone(name)
            out = os.path.join(HERE, work, "candidates")
            os.makedirs(out, exist_ok=True)
            models = (("juggernaut", True), ("z-image", False)) if name == "realistic" else (("z-image", False),)
            for model, tileable in models:
                for seed in SEEDS:
                    target = os.path.join(out, f"{model}_{seed}.png")
                    if not os.path.isfile(target):
                        generate(model, seed, prompt, target, tileable, out)
                        if not tileable:
                            # Z-Image draws no seams of its own: its edges blended into a tile, which takes its place.
                            os.replace(texture_tools.save_tile(target), target)
                    tiled = texture_tools.tiled_preview(target, repeats=3, max_size=900)
                    tiled.save(os.path.join(out, f"{model}_{seed}_tiled.png"))
                    print(name, model, seed, "seamless" if texture_tools.looks_seamless(target) else "SEAM", flush=True)
    finally:
        subprocess.run([PYTHON, "generate_image.py", "--stop"], cwd=AGENT, capture_output=True, timeout=180)


def maps(name, candidate):
    sys.path.insert(0, AGENT)
    import chord_maps
    folder, work, _ = stone(name)
    source = os.path.join(HERE, work, "candidates", candidate + ".png")
    scratch = os.path.join(HERE, work, "maps")
    os.makedirs(scratch, exist_ok=True)
    paths = chord_maps.estimate(source, out_dir=scratch, keep_loaded=False)
    found = chord_maps.base_maps(paths)
    unity = os.path.join(SURFACES, folder)
    os.makedirs(unity, exist_ok=True)
    colour = Image.open(source).convert("RGB")
    colour.save(os.path.join(unity, folder + "_Color.png"))
    # CHORD's normal in OpenGL's convention (base_maps flips its DirectX green), as Unity reads it.
    normal = ((found["normal"] + 1.0) * 127.5).clip(0, 255).astype(np.uint8)
    Image.fromarray(normal, "RGB").resize(colour.size, Image.LANCZOS).save(os.path.join(unity, folder + "_Normal.png"))
    rough = np.asarray(Image.fromarray((found["roughness"] * 255).astype(np.uint8)).resize(colour.size), np.float32) / 255.0
    height = np.asarray(Image.open(paths["height"]).convert("L").resize(colour.size), np.float32) / 255.0
    height = (height - height.min()) / max(1e-4, height.max() - height.min())
    # Occlusion from the height: the low parts (cracks) darker, as a scanned layer's G is.
    occlusion = np.clip(0.55 + 0.45 * height, 0.0, 1.0)
    smooth = np.clip((1.0 - rough) * 0.6, 0.0, 1.0)
    mask = np.stack([np.zeros_like(height), occlusion, height, smooth], axis=2)
    Image.fromarray((mask * 255.0 + 0.5).astype(np.uint8), "RGBA").save(os.path.join(unity, folder + "_Mask.png"))
    shutil.rmtree(scratch, ignore_errors=True)
    licence(name, candidate)
    print(name, "maps written to", unity)


def licence(name, candidate=None):
    """The stone's licence line, <folder>_material.json beside its maps: the colour from the candidate's model, the
    Normal and Mask from CHORD (a research-only step). The grades in the same folder share it."""
    sys.path.insert(0, AGENT)
    import material_maps
    folder, _, _ = stone(name)
    candidate = candidate or PICKS[name]
    model = candidate.rsplit("_", 1)[0]
    made = {"models": [model], "steps": ["chord"]}
    path = material_maps.write_sidecar(os.path.join(SURFACES, folder), folder, dict(
        material_maps.licence_line(None, made_with=made), kind="surface", stone=name, candidate=candidate,
        remake=[folder + "_Normal.png", folder + "_Mask.png"]))
    print(name, "licence line:", path)


def grade(name):
    from skimage import color
    if name not in GRADES:
        raise SystemExit(f"unknown grade {name!r}: {', '.join(GRADES)}")
    a_shift, b_shift, lightness, saturation = GRADES[name]
    unity = os.path.join(SURFACES, "Realistic Stone")
    rgb = np.asarray(Image.open(os.path.join(unity, "Realistic Stone_Color.png")).convert("RGB"), np.float32) / 255.0
    lab = color.rgb2lab(rgb)
    lab[..., 1:] *= saturation
    # Less in the darkest cracks, so they stay dark rather than turning to mud.
    weight = np.clip(lab[..., 0] / 50.0, 0.4, 1.2)
    lab[..., 1] += a_shift * weight
    lab[..., 2] += b_shift * weight
    lab[..., 0] *= lightness
    out = (np.clip(color.lab2rgb(lab), 0.0, 1.0) * 255.0 + 0.5).astype(np.uint8)
    target = os.path.join(unity, f"Realistic Stone {name.capitalize()}_Color.png")
    Image.fromarray(out, "RGB").save(target)
    print(name, "written to", target)


if __name__ == "__main__":
    args = sys.argv[1:]
    if args[:1] == ["candidates"]:
        candidates(args[1:] or ["realistic"])
    elif args[:1] == ["maps"] and len(args) == 3:
        maps(args[1], args[2])
    elif args[:1] == ["maps"] and len(args) == 2:
        maps("realistic", args[1])
    elif args[:1] == ["grade"] and len(args) == 2:
        grade(args[1])
    elif args[:1] == ["brown"]:
        grade("brown")
    elif args[:1] == ["licence"]:
        for each in args[1:] or [n for n in STONES if os.path.isdir(os.path.join(SURFACES, STONES[n][0]))]:
            licence(each)
    else:
        print(__doc__)
