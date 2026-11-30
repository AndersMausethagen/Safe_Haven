"""Paint "The Heartroot" cinematic's shots with LocalSpawn and cut each painting into layers (Docs/HeartrootCinematic.md).

The portal tells of the Heartroot after the first boss falls (the user, 2026-11-29: "When I talk to the portal and she teaches
me about the lore and the Heartroot, that should be a cinematic in the same style as the others"). The work is
generate_backstory.py's (the same phases, size and layer cutting); this file only says what is painted and where it goes:
  paintings -> Tools/LocalSpawn/Heartroot/<shot>.png
  layers    -> Assets/_Project/Art/Cinematics/Heartroot/<shot>_<n>_<name>.png and layers.json

The look follows the opening and The Misty Woods: storybook gouache, the pact's summer warm (Home style), the rest cold
(Raid style). Enemies only as shapes at the edges (the user's rule for The Misty Woods): the old one on the road is a far
silhouette. Glows (the dying heart-light, the last breath) are added in the cinematic, not painted strong.

Run with LocalSpawn's Python (the image model wants ~13 GB of RAM: close Unity first, scenes clean):
  D:\\ComfyUI\\.venv\\Scripts\\python.exe Tools/LocalSpawn/generate_heartroot.py [paintings|layers|all] [shot ...] [--force]
"""
import os

import generate_backstory as base

HOME, RAID, EMPTY = base.HOME, base.RAID, base.EMPTY
COLD = " Desaturated dark greens, deep blues and greys, very little light."
GUARDIAN = ("a colossal forest guardian made of living roots, dark bark and green moss, three times as tall as a man, "
            "with a long bark face and deep hollows for eyes")

base.PAINTINGS = os.path.join(base.HERE, "Heartroot")
base.ART = os.path.join(base.ROOT, "Assets", "_Project", "Art", "Cinematics", "Heartroot")
base.SHOTS = {
    # "You brought it down. Lay what you carried out of the hollow by the fire... It is owed that much."
    "h1_after": dict(style=RAID, seed=5101, layers=4, prompt=(
        f"Night in a deep forest hollow ringed by dead grey trees and thin mist. In the middle ground lies {GUARDIAN}, fallen "
        "on its side among torn roots, still and heavy, a faint dull red glow fading in a long split across its chest. "
        "Far off on the left, tiny against it, a lone small figure in a hooded cloak holding up a lantern, seen from behind. "
        "Cold blue moonlight, broken roots and fallen leaves in the near foreground." + COLD)),
    # "I have not told you everything. The Heartroot was no monster. It was the forest's guardian: its half of the pact."
    "h2_pact": dict(style=HOME, seed=5102, layers=4, prompt=(
        f"Long ago, high summer: a sunlit forest clearing ringed by enormous pines. At the edge of the clearing stands {GUARDIAN}, "
        "its head bowed towards the middle of the clearing, where a burning hearth fire sits inside a small ring of tall "
        "standing stones. Grown men and women of a village in long wool cloaks kneel by the fire, adults, seen from behind, "
        "holding out round loaves of bread towards the guardian. Golden sunlight, wildflowers in the grass, ferns framing "
        "the near corners.")),
    # "Your kind let the hearth beside me go cold a hundred winters ago."
    # The first (a redraw of h2_pact, seed 5103) kept the hearth burning, as a redraw does however cold the words are: painted
    # fresh, and the hearth described as what is left of it.
    "h3_cold": dict(style=RAID, seed=5113, layers=4, prompt=(
        "A forest clearing in deep midwinter: thick white snow over everything. In the middle a ring of tall weathered "
        "standing stones, snow heaped on their tops, and inside the ring a low white mound of snow over a few old black "
        "charred logs and grey ash. A line of old footprints in the snow leads away into the dark forest. At the edge of "
        f"the clearing {GUARDIAN} stands alone, snow on its shoulders and head. Grey-blue twilight, falling snow." + COLD +
        " Nobody is there but the guardian: no people.")),
    # "It kept its half for ninety winters after that, alone, until the hunger got into its roots."
    "h4_watch": dict(style=RAID, seed=5104, layers=4, prompt=(
        f"Close on {GUARDIAN}, standing alone at the edge of a dark forest at dusk, old and bent now. Black rot creeps up its "
        "roots and its body like spreading ink, and thin cracks in its bark glow a dull red from inside. Dead leaves and "
        "moss fall from it. Mist between the dark trunks behind it." + COLD + EMPTY)),
    # "Its last word was for you. Hearth-keeper. ... One day you will tell me why these stones woke for your hand."
    "h5_word": dict(style=RAID, seed=5105, layers=3, prompt=(
        "Close view of the great bark face of a fallen ancient forest guardian lying on its side on the forest floor, its eyes "
        "deep hollows in the wood, moss and roots around it, a faint breath of soft warm golden light rising from the cracks "
        "of its mouth. Fallen leaves, mist, night, cold blue light everywhere else." + EMPTY)),
    # "With its roots gone quiet I can reach further. North, past the troll country, the road is open. The old one that
    # broke my stones the night you fell walks that road. It came for the door then. Go carefully."
    # Seed 5106 painted the road and its stones well but no one on it (kept as h6_north_5106.png).
    "h6_north": dict(style=RAID, seed=5116, layers=4, prompt=(
        "A wide old road winding north through a rocky valley of grey crags and dark pines under a cold grey dawn. Along the "
        "road old standing stones lie toppled and cracked in the grass. Far away on the road, at the foot of the mountain, "
        "a giant hunched figure taller than the pines around it stands in the haze: a dark grey silhouette with long arms "
        "and a heavy stooped back, small in the picture. Mist in the low ground, dark pines in the near foreground on both "
        "sides." + COLD)),
}

if __name__ == "__main__":
    base.main()
