"""The kit maps a LocalSpawn kit set at the size typed in LocalSpawn (its _material.json tile_m); other sets keep
building_kit's table. Run: python -m unittest test_kit_tiles (from Tools/Blender)."""
import json
import os
import tempfile
import unittest

import kit_tiles


class KitTileTests(unittest.TestCase):
    def test_a_localspawn_set_says_its_own_size(self):
        with tempfile.TemporaryDirectory() as kit:
            with open(os.path.join(kit, "hay_material.json"), "w", encoding="utf-8") as f:
                json.dump({"kind": "kit", "tile_m": 0.75, "made_with": {"models": ["z-image"], "steps": []}}, f)
            with open(os.path.join(kit, "rough_wood_material.json"), "w", encoding="utf-8") as f:
                json.dump({"tile_m": 3.0}, f)  # not LocalSpawn's: no licence line
            sizes = kit_tiles.tile_sizes({0: 0.5, 18: 1.0, 19: 1.0}, {0: "rough_wood", 18: "hay", 19: "hay"}, kit)
        self.assertEqual(sizes, {0: 0.5, 18: 0.75, 19: 0.75})

    def test_the_kit_reads_it(self):
        with open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "building_kit.py"), encoding="utf-8") as f:
            source = f.read()
        self.assertIn("kit_tiles.tile_sizes(", source)


if __name__ == "__main__":
    unittest.main()
