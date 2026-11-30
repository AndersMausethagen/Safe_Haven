"""The kit icons' finish (the user, 2026-11-30: "give the icons some more personality and a hint of AAA quality without going too far away
from the set design").

The icons stay the flat white glyphs hearthline_kit_art.py draws (tinted at runtime by UIStyle), so every silhouette and colour rule
stays. This pass strikes them like metal: lighter at the top, a bevel lit from the upper left, a thin dark edge and a soft shadow under
them. The tint multiplies, so the light and dark survive any colour.

The flat glyphs are kept in Tools/UI/kit_icons_flat (copied there the first time), and every run finishes from them, so it can be run
again after tuning. It writes Assets/_Project/Art/UI/Kit/<Name>.png and rebuilds Kit Icons.png in the SAME grid order as Kit Icons.json
(TextMesh Pro's inline sprites read that order: never reorder it).

Usage: python kit_icon_finish.py [--preview out.png]
"""
import json
import os
import shutil
import sys

import numpy as np
from PIL import Image, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
KIT = os.path.join(HERE, '..', '..', 'Assets', '_Project', 'Art', 'UI', 'Kit')
ATLAS = os.path.join(HERE, '..', '..', 'Assets', '_Project', 'Art', 'UI', 'Kit Icons')
FLAT = os.path.join(HERE, 'kit_icons_flat')

# The glyph drawn a little smaller than its cell, room for the edge and the shadow.
GLYPH_SCALE = 0.88
EDGE = 3            # px of the dark edge at 128
SHADOW_DROP = 4     # px the shadow falls
LIGHT = np.array([-0.55, -0.75, 0.38])  # from the upper left, toward the viewer


def names():
    with open(ATLAS + '.json', encoding='utf-8') as f:
        return json.load(f)['names']


def is_finished(path):
    """A finished icon has grey in it (its bevel and shadow); a flat glyph from hearthline_kit_art.py is white only."""
    rgba = np.array(Image.open(path).convert('RGBA'))
    shown = rgba[..., 3] > 32
    return bool(shown.any() and rgba[..., 0][shown].min() < 200)


def keep_flat(all_names):
    """The flat glyphs kept; one redrawn by hearthline_kit_art.py since (white again) replaces the kept one, so a finish never uses
    stale art (the review of 2026-11-30)."""
    os.makedirs(FLAT, exist_ok=True)
    for name in all_names:
        flat = os.path.join(FLAT, name + '.png')
        current = os.path.join(KIT, name + '.png')
        if not os.path.exists(flat) or not is_finished(current):
            shutil.copyfile(current, flat)


def finish(flat):
    size = flat.width
    alpha_full = np.array(flat.split()[3]).astype(np.float32) / 255.0
    # Shrunk into the middle of the cell.
    inner = int(round(size * GLYPH_SCALE))
    glyph = Image.fromarray((alpha_full * 255).astype(np.uint8)).resize((inner, inner), Image.LANCZOS)
    canvas = Image.new('L', (size, size), 0)
    off = (size - inner) // 2
    canvas.paste(glyph, (off, off - 1))
    a = np.array(canvas).astype(np.float32) / 255.0

    # The bevel: the glyph's height field (its alpha blurred), lit from the upper left.
    height = np.array(canvas.filter(ImageFilter.GaussianBlur(2.2))).astype(np.float32) / 255.0
    gy, gx = np.gradient(height)
    normal = np.stack([-gx * 6.0, -gy * 6.0, np.ones_like(gx)], axis=-1)
    normal /= np.linalg.norm(normal, axis=-1, keepdims=True)
    light = LIGHT / np.linalg.norm(LIGHT)
    lit = np.clip((normal * light).sum(-1), -1.0, 1.0)
    flat_lit = light[2]
    bevel = (lit - flat_lit) * 1.6

    # Lighter at the top of the glyph, a little darker at its foot.
    ys = np.linspace(0.0, 1.0, size, dtype=np.float32)[:, None]
    ramp = 1.0 - 0.24 * ys

    # Kept light: tinted, a dark glyph only muddied (the review of 2026-11-30).
    value = np.clip(ramp + bevel * 0.55, 0.6, 1.0)
    # A fine bright lip along the lit edges.
    lip = np.clip(bevel, 0.0, 1.0) * 0.25
    value = np.clip(value + lip, 0.0, 1.0)

    # The dark edge round it and the soft shadow under it.
    edge = np.array(canvas.filter(ImageFilter.MaxFilter(EDGE * 2 + 1))).astype(np.float32) / 255.0
    edge = np.array(Image.fromarray((edge * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(0.6))).astype(np.float32) / 255.0
    shadow_img = Image.new('L', (size, size), 0)
    shadow_img.paste(canvas, (0, SHADOW_DROP))
    shadow = np.array(shadow_img.filter(ImageFilter.GaussianBlur(3.0))).astype(np.float32) / 255.0

    out = np.zeros((size, size, 4), dtype=np.float32)
    # Shadow first (dark, soft), then the edge (darker, firm), then the glyph.
    shadow_a = shadow * 0.45
    edge_a = edge * 0.85
    under_a = edge_a + shadow_a * (1 - edge_a)
    under_v = (0.06 * edge_a + 0.02 * shadow_a * (1 - edge_a)) / np.maximum(under_a, 1e-4)
    glyph_v = value
    out_a = a + under_a * (1 - a)
    out_v = (glyph_v * a + under_v * under_a * (1 - a)) / np.maximum(out_a, 1e-4)
    out[..., 0] = out_v
    out[..., 1] = out_v
    out[..., 2] = out_v
    out[..., 3] = out_a
    return Image.fromarray(np.clip(out * 255.0 + 0.5, 0, 255).astype(np.uint8), 'RGBA')


def main():
    preview = None
    if '--preview' in sys.argv:
        preview = sys.argv[sys.argv.index('--preview') + 1]

    all_names = names()
    keep_flat(all_names)
    done = {name: finish(Image.open(os.path.join(FLAT, name + '.png')).convert('RGBA')) for name in all_names}

    if preview:
        # Tinted as the game tints them, on the window's walnut, beside the flat ones.
        cols = 8
        rows = (len(all_names) + cols - 1) // cols
        sheet = Image.new('RGBA', (cols * 128 * 2, rows * 128), (33, 24, 16, 255))
        tint = np.array([0.91, 0.74, 0.47, 1.0])
        for i, name in enumerate(all_names):
            x, y = (i % cols) * 256, (i // cols) * 128
            flat = np.array(Image.open(os.path.join(FLAT, name + '.png')).convert('RGBA')).astype(np.float32) / 255.0
            for j, img in enumerate((flat, np.array(done[name]).astype(np.float32) / 255.0)):
                tinted = Image.fromarray(np.clip(img * tint * 255.0, 0, 255).astype(np.uint8), 'RGBA')
                sheet.alpha_composite(tinted, (x + j * 128, y))
        sheet.save(preview)
        print('preview', preview)
        return

    for name, img in done.items():
        img.save(os.path.join(KIT, name + '.png'))

    with open(ATLAS + '.json', encoding='utf-8') as f:
        layout = json.load(f)
    cell, cols = layout['cell'], layout['columns']
    atlas = Image.open(ATLAS + '.png').convert('RGBA')
    for i, name in enumerate(layout['names']):
        x, y = (i % cols) * cell, (i // cols) * cell
        atlas.paste(Image.new('RGBA', (cell, cell), (0, 0, 0, 0)), (x, y))
        atlas.paste(done[name].resize((cell, cell), Image.LANCZOS), (x, y))
    atlas.save(ATLAS + '.png')
    print('finished', len(done), 'icons and the atlas')


if __name__ == '__main__':
    main()
