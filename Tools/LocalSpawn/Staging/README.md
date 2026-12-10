# Staged LocalSpawn material work (waiting for the Unity build to finish)

Made on 2026-12-10 while a Unity build ran, so no `.cs` file and nothing under `Assets` was touched. A reviewer found
that two things LocalSpawn's Materials tab writes were not used by the game yet: the tile size typed there ("One tile =
X m", only written into `_material.json`) and the import settings of a Surface set (no importer covers
`Art/World/Surfaces`, so its normal and mask came in with Unity's defaults).

## What is staged

| Staged | Goes to | What it is |
|---|---|---|
| `Patches/materials-tile-and-import.patch` | `git apply` from the project root | The C# below |
| `Assets/_Project/Art/World/Surfaces/<stone>/<stone>_material.json` (6) | the same path under the project | The stones' licence lines (`realistic_stone.py licence`): z-image colour, CHORD Normal and Mask, so LocalSpawn's licence report lists them under "Cannot ship" |

## The patch

`git apply Tools/LocalSpawn/Staging/Patches/materials-tile-and-import.patch` (add `--ignore-whitespace` if line
endings complain). It changes or adds:

- **LocalSpawnMaterialSets.cs** (new, Editor): an AssetPostprocessor for `Art/World/Surfaces` and `Art/Terrain/World`
  sets whose `_material.json` (their own, or their folder's) carries LocalSpawn's licence line (`made_with`). `_Normal`
  imports as a normal map, `_Color` in sRGB, `_Mask`, `_BlendMask`, `_Height`, `_AO` and `_Roughness` linear, all
  repeating with streamed mipmaps. Sets set up by hand (no licence line) are left alone. A sidecar that arrives after its
  maps sets them up again (`ApplyTo`). `TileMetres(folder, name)` reads the set's `tile_m`.
- **WorldAssets.EnsureTerrainLayers**: a terrain layer with a LocalSpawn sidecar gets its `tile_m` as its tile size (and
  again when it is exported with another), instead of the table (4 m; Cliff Rock 7, Forest Moss 3). Layers without one
  keep theirs.
- **PropStoneVariants**: a stone surface whose sidecar says `tile_m` is laid at that size in metres:
  `_L1Tiling = metres per model unit / tile_m` (Layered Lit's triplanar repeats per model unit, and a prop exported
  without baking its scale keeps the generator's units; `StoneContext.MetresPerUnit` is the mesh's scale in its
  prefab). Stones without a size keep the grey stone's tiling, as now; the six stones' lines have none.
- **Tests:** `LocalSpawnMaterialSetsTests`: a Surface's normal and mask import right, a hand-set one keeps its settings, a
  late sidecar fixes its maps, a terrain layer takes the typed size and the new one when exported again, and a stone's
  tiling repeats at its size in metres whatever the model's units.

It compiled (`dotnet build`, C# 9, netstandard 2.1) against Unity 6000.7.0f1's engine and editor assemblies, NUnit
from the package cache, and the project's own `SafeHaven.dll` / `SafeHaven.Editor.dll` from `Library/ScriptAssemblies`
(the two changed classes shadowing their compiled copies). It has not been compiled in the project or run.

The kit needs no C#: `Tools/Blender/building_kit.py` already reads a LocalSpawn kit set's size (`kit_tiles.py`,
`python -m unittest test_kit_tiles` from `Tools/Blender`).

## Steps once the build is done

1. Apply the patch; let Unity compile.
2. Copy `Tools/LocalSpawn/Staging/Assets/...` over the project's `Assets/...` (the six `_material.json`; or run
   `D:\ComfyUI\.venv\Scripts\python.exe Tools/LocalSpawn/Surfaces/realistic_stone.py licence`). Unity imports them and
   `LocalSpawnMaterialSets` sets the stones' maps up as LocalSpawn sets (their type and colour space are already right;
   they get streamed mipmaps).
3. `RunTests.ps1 -Filter "LocalSpawnMaterialSetsTests;GeneratedMaterialTests;LocalSpawnMaterialsTests"`.
4. Make Stone Variant Surfaces and look at a rock top-down: nothing should change for the six stones (no size in their
   lines).
5. Commit the patch's code (with the `.meta` files Unity made), the six sidecars and their `.meta` files.

Once WorldAssets and PropStoneVariants read the sidecar, LocalSpawn's Materials tab notices (it looks for
`LocalSpawnMaterialSets.TileMetres` in them) and grades its texel-density dot against the typed size instead of the
game's own, and stops warning that a Surface's import settings are by hand.
