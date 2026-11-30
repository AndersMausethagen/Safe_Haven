"""The Keeper's view's painted pieces (the user, 2026-11-30: a picture of dark weathered wood, wrought iron and bronze; KeeperArt).

Paintings made with LocalSpawn's image model (D:/ComfyUI/agent/generate_image.py, prompts beside them in the raw folder) are cut and
cleaned into sliceable sprites in Assets/_Project/Resources/KeeperArt. The sprite borders are set by a Unity eval after import
(keeper_art_borders.json lists them).

Usage: python keeper_art.py <raw folder>
"""
import json
import os
import sys

import numpy as np
from PIL import Image, ImageFilter

OUT = os.path.join(os.path.dirname(__file__), "..", "..", "Assets", "_Project", "Resources", "KeeperArt")


def drop_white(image, threshold=232):
    """A painting on white: the white round it made clear (only what joins the edge, so light paint inside stays)."""
    rgba = np.array(image.convert("RGBA")).astype(np.int32)
    white = (rgba[..., 0] >= threshold) & (rgba[..., 1] >= threshold) & (rgba[..., 2] >= threshold)
    h, w = white.shape
    seen = np.zeros_like(white)
    stack = [(y, x) for y in (0, h - 1) for x in range(w)] + [(y, x) for x in (0, w - 1) for y in range(h)]
    while stack:
        y, x = stack.pop()
        if 0 <= y < h and 0 <= x < w and white[y, x] and not seen[y, x]:
            seen[y, x] = True
            stack.extend(((y + 1, x), (y - 1, x), (y, x + 1), (y, x - 1)))

    alpha = np.where(seen, 0, 255).astype(np.uint8)
    # A soft edge, a pixel wide.
    alpha = np.array(Image.fromarray(alpha).filter(ImageFilter.GaussianBlur(0.8)))
    rgba[..., 3] = np.minimum(rgba[..., 3], alpha)
    return Image.fromarray(rgba.astype(np.uint8), "RGBA")


def crop_to_paint(image, pad=2):
    box = image.getbbox()
    if box is None:
        return image
    x0, y0, x1, y1 = box
    return image.crop((max(0, x0 - pad), max(0, y0 - pad), min(image.width, x1 + pad), min(image.height, y1 + pad)))


def glow(image):
    """The amber glow raised: warm light made brighter and spread a little, the wood itself warmed."""
    rgba = np.array(image.convert("RGBA")).astype(np.float32)
    rgb = rgba[..., :3]
    light = rgb.max(axis=2)
    bright = np.clip((light - 60) / 100, 0, 1)
    spread = np.array(Image.fromarray((bright * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(6))).astype(np.float32) / 255
    amber = np.array([255, 168, 70], dtype=np.float32)
    rgb = rgb * (1 + bright[..., None] * 0.5) + amber * (spread[..., None] * 0.45)
    rgb = rgb * np.array([1.08, 1.0, 0.9], dtype=np.float32)
    rgba[..., :3] = rgb
    return Image.fromarray(np.clip(rgba, 0, 255).astype(np.uint8), "RGBA")


def dim(image):
    """The amber glow taken down: bright warm light pulled toward the wood's own dark brown."""
    rgba = np.array(image.convert("RGBA")).astype(np.float32)
    rgb = rgba[..., :3]
    light = rgb.max(axis=2, keepdims=True)
    glow = np.clip((light - 70) / 120, 0, 1)
    wood = np.array([52, 38, 28], dtype=np.float32)
    rgb = rgb * (1 - glow * 0.75) + wood * glow * 0.75
    rgba[..., :3] = rgb * 0.92
    return Image.fromarray(np.clip(rgba, 0, 255).astype(np.uint8), "RGBA")


def newest(raw, prefix):
    found = sorted((f for f in os.listdir(raw) if f.startswith(prefix) and f.endswith(".png")),
                   key=lambda f: os.path.getmtime(os.path.join(raw, f)))
    return os.path.join(raw, found[-1]) if found else None


def main(raw):
    os.makedirs(OUT, exist_ok=True)
    borders = {}

    frame = newest(raw, "frame")
    if frame:
        image = Image.open(frame).convert("RGBA").resize((512, 384), Image.LANCZOS)
        image.save(os.path.join(OUT, "Frame.png"))
        # Rows and small cards use Frame too, its border drawn smaller (Image.pixelsPerUnitMultiplier).
        borders["Frame"] = [112, 112, 112, 112]

    button = newest(raw, "button")
    if button:
        image = crop_to_paint(drop_white(Image.open(button))).resize((256, 256), Image.LANCZOS)
        image.save(os.path.join(OUT, "Button.png"))
        borders["Button"] = [58, 58, 58, 58]

    tab = newest(raw, "tab")
    if tab:
        image = crop_to_paint(drop_white(Image.open(tab)))
        scale = 96 / image.height
        image = image.resize((max(96, int(image.width * scale)), 96), Image.LANCZOS)
        # The painting glows: that is the chosen tab, its glow raised so it reads at a small size; the others are it with the glow
        # taken down.
        glow(image).save(os.path.join(OUT, "TabOn.png"))
        dim(image).save(os.path.join(OUT, "Tab.png"))
        side = min(image.width // 3, 90)
        borders["Tab"] = borders["TabOn"] = [side, 30, side, 30]

    medallion = newest(raw, "medallion")
    if medallion:
        image = crop_to_paint(Image.open(medallion).convert("RGBA")).resize((256, 256), Image.LANCZOS)
        image.save(os.path.join(OUT, "Medallion.png"))
        borders["Medallion"] = [0, 0, 0, 0]

    with open(os.path.join(os.path.dirname(__file__), "keeper_art_borders.json"), "w", encoding="utf-8") as f:
        json.dump(borders, f, indent=1)
    print(json.dumps(borders))


if __name__ == "__main__":
    main(sys.argv[1])
