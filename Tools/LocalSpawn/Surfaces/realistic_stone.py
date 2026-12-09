r"""A realistic stone for the generated rocks and cliff pieces (the user, 2026-12-08: their texture "looks a bit too cartoonish ...
only generate a more realistic texture that we can use as an alternative"), laid on as their "(Realistic)" surface in Unity
(PropSurfaces.MakeRealisticSurfaces).

  candidates  seamless 1024 px stone from Juggernaut XI (SDXL, natively tileable) and Z-Image (blended tileable by texture_tools),
              three seeds each, and a 3x3 tiled preview of each                         -> Surfaces/RealisticStone/candidates/
  maps NAME   the chosen candidate's normal, roughness and height (CHORD), packed as the terrain layers are (Color; Normal;
              Mask: R metallic, G occlusion, B height, A smoothness)       -> Assets/_Project/Art/World/Surfaces/Realistic Stone/
  brown       the stone's colour moved towards brown in Lab (the user, 2026-12-09: "prøv en litt brunere variant også"), for the
              "(Realistic Brown)" surface on the same normal and mask                 -> Realistic Stone Brown_Color.png

Licences: Z-Image is Apache-2.0 (can ship); Juggernaut XI is CC BY-NC-ND 4.0 and CHORD research-only: prototype only, remake
before a release. Run with LocalSpawn's Python: D:\ComfyUI\.venv\Scripts\python.exe Tools/LocalSpawn/Surfaces/realistic_stone.py candidates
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
OUT = os.path.join(HERE, "RealisticStone", "candidates")
UNITY = os.path.join(ROOT, "Assets", "_Project", "Art", "World", "Surfaces", "Realistic Stone")
PROMPT = ("Seamless tileable texture, a photograph of a weathered dark grey Norwegian gneiss rock surface seen straight on, fine "
          "speckled crystalline grain, faint banding, natural hairline cracks, small scattered patches of pale green and ochre-yellow "
          "crusty lichen, overcast diffuse daylight, no shadows, no perspective, evenly lit, highly detailed, sharp focus")
SEEDS = (7101, 7102, 7103)


def generate(model, seed, target, tileable):
    scratch = os.path.join(OUT, "_new")
    shutil.rmtree(scratch, ignore_errors=True)
    os.makedirs(scratch)
    args = [PYTHON, "generate_image.py", PROMPT, "--model", model, "--width", "1024", "--height", "1024", "--seed", str(seed),
            "--name", "stone", "--out-dir", scratch, "--keep-loaded"] + (["--tileable"] if tileable else [])
    result = subprocess.run(args, cwd=AGENT, capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=1800)
    made = glob.glob(os.path.join(scratch, "*.png"))
    if not made:
        raise RuntimeError(f"{model} {seed}: nothing came back.\n{(result.stdout + result.stderr)[-1200:]}")
    shutil.move(made[0], target)
    shutil.rmtree(scratch, ignore_errors=True)


def candidates():
    sys.path.insert(0, AGENT)
    import texture_tools
    os.makedirs(OUT, exist_ok=True)
    try:
        for model, tileable in (("juggernaut", True), ("z-image", False)):
            for seed in SEEDS:
                target = os.path.join(OUT, f"{model}_{seed}.png")
                if not os.path.isfile(target):
                    generate(model, seed, target, tileable)
                    if not tileable:
                        # Z-Image draws no seams of its own: its edges blended into a tile, which takes its place.
                        os.replace(texture_tools.save_tile(target), target)
                tiled = texture_tools.tiled_preview(target, repeats=3, max_size=900)
                tiled.save(os.path.join(OUT, f"{model}_{seed}_tiled.png"))
                print(model, seed, "seamless" if texture_tools.looks_seamless(target) else "SEAM", flush=True)
    finally:
        subprocess.run([PYTHON, "generate_image.py", "--stop"], cwd=AGENT, capture_output=True, timeout=180)


def maps(name):
    sys.path.insert(0, AGENT)
    import chord_maps
    source = os.path.join(OUT, name + ".png")
    work = os.path.join(HERE, "RealisticStone", "maps")
    os.makedirs(work, exist_ok=True)
    paths = chord_maps.estimate(source, out_dir=work, keep_loaded=False)
    found = chord_maps.base_maps(paths)
    os.makedirs(UNITY, exist_ok=True)
    colour = Image.open(source).convert("RGB")
    colour.save(os.path.join(UNITY, "Realistic Stone_Color.png"))
    # CHORD's normal in OpenGL's convention (base_maps flips its DirectX green), as Unity reads it.
    normal = ((found["normal"] + 1.0) * 127.5).clip(0, 255).astype(np.uint8)
    Image.fromarray(normal, "RGB").resize(colour.size, Image.LANCZOS).save(os.path.join(UNITY, "Realistic Stone_Normal.png"))
    rough = np.asarray(Image.fromarray((found["roughness"] * 255).astype(np.uint8)).resize(colour.size), np.float32) / 255.0
    height = np.asarray(Image.open(paths["height"]).convert("L").resize(colour.size), np.float32) / 255.0
    height = (height - height.min()) / max(1e-4, height.max() - height.min())
    # Occlusion from the height: the low parts (cracks) darker, as a scanned layer's G is.
    occlusion = np.clip(0.55 + 0.45 * height, 0.0, 1.0)
    smooth = np.clip((1.0 - rough) * 0.6, 0.0, 1.0)
    mask = np.stack([np.zeros_like(height), occlusion, height, smooth], axis=2)
    Image.fromarray((mask * 255.0 + 0.5).astype(np.uint8), "RGBA").save(os.path.join(UNITY, "Realistic Stone_Mask.png"))
    print("maps written to", UNITY)


# a* (towards red) and b* (towards yellow) added, and lightness scaled: a+4.5 b+14 picked from 3/9, 4.5/14 and 6/19.
BROWN = (4.5, 14.0, 0.97)


def brown():
    from skimage import color
    rgb = np.asarray(Image.open(os.path.join(UNITY, "Realistic Stone_Color.png")).convert("RGB"), np.float32) / 255.0
    lab = color.rgb2lab(rgb)
    # Less in the darkest cracks, so they stay dark rather than turning to mud.
    weight = np.clip(lab[..., 0] / 50.0, 0.4, 1.2)
    lab[..., 1] += BROWN[0] * weight
    lab[..., 2] += BROWN[1] * weight
    lab[..., 0] *= BROWN[2]
    out = (np.clip(color.lab2rgb(lab), 0.0, 1.0) * 255.0 + 0.5).astype(np.uint8)
    Image.fromarray(out, "RGB").save(os.path.join(UNITY, "Realistic Stone Brown_Color.png"))
    print("brown written to", UNITY)


if __name__ == "__main__":
    if len(sys.argv) > 1 and sys.argv[1] == "candidates":
        candidates()
    elif len(sys.argv) > 2 and sys.argv[1] == "maps":
        maps(sys.argv[2])
    elif len(sys.argv) > 1 and sys.argv[1] == "brown":
        brown()
    else:
        print(__doc__)
