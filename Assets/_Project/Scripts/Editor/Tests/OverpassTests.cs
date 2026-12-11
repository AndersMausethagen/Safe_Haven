using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Splines;

/// <summary>
/// The Overpass feature (World Tools › Overpass, Docs/TerrainOverpasses_2026-12-11.md step 2): the deck's shape worked out from plain
/// numbers over a valley (deck where it clears the ground, holes on the banks, past the ends and beside the deck; the arch, the
/// shoulder's fall and the paint), the tile's size, and that the World Builder knows the feature.
/// </summary>
public class OverpassTests
{
    private const float Bank = 10f, Rise = 0.5f, Half = 1.5f, Shoulder = 1f;
    private const float LineZ = 20f, LineLength = 40f;

    // A straight line west to east over a V-shaped valley: banks at Bank height west of x = 6 and east of x = 34, the floor at 0 at x = 20.
    private static SplineLine Straight()
    {
        int n = Mathf.RoundToInt(LineLength / 0.5f) + 1;
        var points = new Vector3[n];
        for (int i = 0; i < n; i++)
        {
            points[i] = new Vector3(i * 0.5f, Bank, LineZ);
        }

        return new SplineLine(points, new float[n], false, 2);
    }

    private static float Valley(Vector2 xz) => xz.x <= 6f || xz.x >= 34f ? Bank : Bank * Mathf.Abs(xz.x - 20f) / 14f;

    private static OverpassBuilder.DeckShape Build(int layers = 2) =>
        OverpassBuilder.Shape(Straight(), Half, Shoulder, Rise, Bank, Bank, Valley, layers);

    // The cell (holes, paint) holding a world point.
    private static (int X, int Z) Cell(OverpassBuilder.DeckShape shape, float x, float z)
    {
        float size = shape.Size.x / (shape.Resolution - 1), sizeZ = shape.Size.y / (shape.Resolution - 1);
        return (Mathf.FloorToInt((x - shape.Origin.x) / size), Mathf.FloorToInt((z - shape.Origin.y) / sizeZ));
    }

    private static bool DeckAt(OverpassBuilder.DeckShape shape, float x, float z)
    {
        (int cx, int cz) = Cell(shape, x, z);
        return shape.Deck[cz, cx];
    }

    // The deck's height (metres) at the grid corner nearest a world point.
    private static float HeightAt(OverpassBuilder.DeckShape shape, float x, float z)
    {
        int cx = Mathf.RoundToInt((x - shape.Origin.x) / (shape.Size.x / (shape.Resolution - 1)));
        int cz = Mathf.RoundToInt((z - shape.Origin.y) / (shape.Size.y / (shape.Resolution - 1)));
        return shape.Bottom + shape.Heights[cz, cx] * shape.Height;
    }

    [Test]
    public void TheDeck_RunsFromBankToBank_WithItsArch_AndFallsIntoTheBankPastItsEnds()
    {
        Assert.AreEqual(3f, OverpassBuilder.DeckY(0f, 40f, 3f, 7f, Rise), 1e-4f, "at its start, the ground there");
        Assert.AreEqual(7f, OverpassBuilder.DeckY(40f, 40f, 3f, 7f, Rise), 1e-4f, "at its end");
        Assert.AreEqual(5f + Rise, OverpassBuilder.DeckY(20f, 40f, 3f, 7f, Rise), 1e-4f, "the middle: halfway between, plus the arch");
        Assert.AreEqual(3f - OverpassBuilder.EndFall, OverpassBuilder.DeckY(-1f, 40f, 3f, 7f, Rise), 1e-4f, "a metre before its start");
        Assert.AreEqual(7f - OverpassBuilder.EndFall * 2f, OverpassBuilder.DeckY(42f, 40f, 3f, 7f, Rise), 1e-4f);
    }

    [Test]
    public void TheShoulder_FallsToTheEdge_AndTheDeckGoesOnDownPastIt()
    {
        Assert.AreEqual(10f, OverpassBuilder.Surface(10f, Half * 0.5f, Half, Shoulder), 1e-4f, "flat over the path");
        Assert.AreEqual(10f, OverpassBuilder.Surface(10f, Half, Half, Shoulder), 1e-4f);
        Assert.AreEqual(10f - OverpassBuilder.EdgeDrop, OverpassBuilder.Surface(10f, Half + Shoulder, Half, Shoulder), 1e-4f, "at the edge");
        Assert.AreEqual(10f - OverpassBuilder.EdgeDrop - 1f, OverpassBuilder.Surface(10f, Half + Shoulder + 1f, Half, Shoulder), 1e-4f);
        float last = 10f;
        for (float across = Half; across <= Half + Shoulder + 0.01f; across += 0.1f)
        {
            float y = OverpassBuilder.Surface(10f, across, Half, Shoulder);
            Assert.LessOrEqual(y, last + 1e-5f, $"never rising across the shoulder ({across})");
            last = y;
        }
    }

    [Test]
    public void OverTheValley_TheDeckStands_OnTheBanksAndBesideIt_ItIsAHole()
    {
        OverpassBuilder.DeckShape shape = Build();
        Assert.IsTrue(DeckAt(shape, 20.1f, LineZ + 0.1f), "the middle of the crossing");
        Assert.IsTrue(DeckAt(shape, 12f, LineZ - 1f), "on the path over the slope");
        Assert.IsTrue(DeckAt(shape, 20.1f, LineZ + Half + Shoulder - 0.3f), "the shoulder");
        Assert.IsFalse(DeckAt(shape, 20.1f, LineZ + Half + Shoulder + 0.3f), "past the deck's edge");
        Assert.IsFalse(DeckAt(shape, 3f, LineZ + 0.1f), "on the bank, where the deck is within a hand of the ground: the ground shows");
        Assert.IsFalse(DeckAt(shape, -0.6f, LineZ + 0.1f), "past the line's start, the deck sinks into the bank");
        Assert.IsFalse(DeckAt(shape, 40.6f, LineZ + 0.1f), "and past its end");
        Assert.Greater(shape.DeckCells, 0);
    }

    [Test]
    public void TheDecksHeights_AreTheArchOverThePath_AndLowerAtItsEdge()
    {
        OverpassBuilder.DeckShape shape = Build();
        Assert.AreEqual(Bank + Rise, HeightAt(shape, 20f, LineZ), 0.05f, "the middle of the arch");
        Assert.AreEqual(Bank + Rise * Mathf.Sin(Mathf.PI * 0.25f), HeightAt(shape, 10f, LineZ), 0.05f, "a quarter of the way");
        Assert.AreEqual(Bank + Rise - OverpassBuilder.EdgeDrop, HeightAt(shape, 20f, LineZ + Half + Shoulder), 0.05f, "at the deck's edge");
        Assert.Less(HeightAt(shape, 20f, LineZ + Half + Shoulder + 1f), Bank + Rise - OverpassBuilder.EdgeDrop, "past the edge (a hole) the tile falls on");
    }

    [Test]
    public void OnTheBank_TheDecksEnd_SettlesUnderTheGround_AndFurtherInItKeepsItsHeight()
    {
        OverpassBuilder.DeckShape shape = Build();
        float cell = shape.Size.x / (shape.Resolution - 1);
        (int firstX, int z) = Cell(shape, 0f, LineZ + 0.1f);
        while (!shape.Deck[z, firstX])
        {
            firstX++;
        }

        float endX = shape.Origin.x + firstX * cell; // the corner where the deck starts on the west bank
        Assert.Less(endX, 6f, "the deck starts on the bank's flat top (the case this is about)");
        Assert.LessOrEqual(HeightAt(shape, endX, LineZ), Bank - 0.04f, "where it meets the hole, the deck is under the ground: no step");
        float inside = endX + 1.5f;
        Assert.AreEqual(OverpassBuilder.DeckY(inside, LineLength, Bank, Bank, Rise), HeightAt(shape, inside, LineZ), 0.03f,
            "past the settling, the path is the deck's own height");
        Assert.AreEqual(Bank + Rise - OverpassBuilder.EdgeDrop, HeightAt(shape, 20f, LineZ + Half + Shoulder), 0.05f,
            "over the valley the edge stands (rocks and the underside dress it)");
    }

    [Test]
    public void ThePath_IsPaintedOnTheDeck_AndTheEdgeBesideIt()
    {
        OverpassBuilder.DeckShape shape = Build();
        (int x, int z) = Cell(shape, 20.1f, LineZ + 0.1f);
        Assert.AreEqual(1f, shape.Paint[z, x, 0], 0.01f, "the path's ground on the path");
        (x, z) = Cell(shape, 20.1f, LineZ + Half + Shoulder - 0.2f);
        Assert.Greater(shape.Paint[z, x, 1], 0.9f, "the edge's ground on the shoulder");
        Assert.AreEqual(1f, shape.Paint[z, x, 0] + shape.Paint[z, x, 1], 1e-4f, "the weights add up");

        OverpassBuilder.DeckShape one = Build(1);
        Assert.AreEqual(1, one.Paint.GetLength(2));
        Assert.AreEqual(1f, one.Paint[z, x, 0], "one ground (path and edge the same): all of it everywhere");
    }

    [Test]
    public void TheTile_HoldsTheLineAndItsReach_InHalfMetreCells()
    {
        OverpassBuilder.DeckShape shape = Build();
        Assert.LessOrEqual(shape.Origin.x, -(Half + Shoulder));
        Assert.GreaterOrEqual(shape.Origin.x + shape.Size.x, LineLength + Half + Shoulder);
        Assert.LessOrEqual(shape.Origin.y, LineZ - (Half + Shoulder));
        Assert.GreaterOrEqual(shape.Origin.y + shape.Size.y, LineZ + Half + Shoulder);
        Assert.LessOrEqual(shape.Size.x / (shape.Resolution - 1), 0.5f + 1e-4f);
        Assert.LessOrEqual(shape.Bottom, Bank - OverpassBuilder.EdgeDrop);
        Assert.GreaterOrEqual(shape.Bottom + shape.Height, Bank + Rise);

        Assert.AreEqual(129, OverpassBuilder.Resolution(64f));
        Assert.AreEqual(257, OverpassBuilder.Resolution(64.2f));
        Assert.AreEqual(33, OverpassBuilder.Resolution(8f), "never under 33");
        Assert.AreEqual(1025, OverpassBuilder.Resolution(5000f), "never over 1025 (coarser cells on a very long line)");
    }

    [Test]
    public void ThePointsPastTheEnds_AreMeasuredAlongAndSquareToTheLine()
    {
        SplineLine line = Straight();
        var before = new Vector2(-2f, LineZ + 1f);
        float d = line.Nearest(before, out int s, out float f);
        OverpassBuilder.Locate(line, before, s, f, d, out float along, out float across);
        Assert.AreEqual(-2f, along, 1e-4f);
        Assert.AreEqual(1f, across, 1e-4f, "square to the line, not to its end point");

        var after = new Vector2(LineLength + 3f, LineZ - 0.5f);
        d = line.Nearest(after, out s, out f);
        OverpassBuilder.Locate(line, after, s, f, d, out along, out across);
        Assert.AreEqual(LineLength + 3f, along, 1e-4f);
        Assert.AreEqual(0.5f, across, 1e-4f);
    }

    [Test]
    public void TheUnderside_IsThickestAtTheMiddle()
    {
        Assert.AreEqual(2.5f, OverpassBuilder.Depth(20f, 40f, 2.5f), 1e-4f);
        Assert.AreEqual(2.5f * 0.35f, OverpassBuilder.Depth(0f, 40f, 2.5f), 1e-4f);
        Assert.AreEqual(OverpassBuilder.Depth(10f, 40f, 2.5f), OverpassBuilder.Depth(30f, 40f, 2.5f), 1e-4f);
    }

    [Test]
    public void TheUndersidesWalls_ReachTheRocksFeet_AndItsKeelGoesDeeper_SoTheRocksBacksAreInsideIt()
    {
        var down = new float[7];
        OverpassBuilder.SectionDepths(2f, 0f, 0f, down);
        Assert.AreEqual(0f, down[0]);
        Assert.AreEqual(0f, down[6], "the walls' tops are at the deck's edge");
        Assert.AreEqual(2f, down[3], 1e-4f, "with no rocks the keel is the underside's depth");
        Assert.AreEqual(down[1], down[5], 1e-4f, "with no rocks the section is even");

        OverpassBuilder.SectionDepths(2f, 3.1f, 0.5f, down);
        Assert.GreaterOrEqual(down[1], 3.1f, "the left wall goes as deep as the rocks in front of it hang");
        Assert.Less(down[5], 3.1f, "the right wall keeps its own rocks' depth");
        Assert.Greater(down[2], down[1], "the keel is below the left wall's foot");
        Assert.Greater(down[4], down[5], "the keel is below the right wall's foot");
        Assert.Greater(down[3], down[2], "deepest at the middle");
        Assert.Greater(down[3], down[4], "deepest at the middle");
        Bulges(down, "one side's rocks hanging much deeper");

        OverpassBuilder.SectionDepths(2f, 0.5f, 3.1f, down);
        Assert.GreaterOrEqual(down[5], 3.1f, "the same the other way round");
        Bulges(down, "the other way round");
        OverpassBuilder.SectionDepths(2f, 0f, 0f, down);
        Bulges(down, "no rocks");
    }

    // The section is convex: each point between the walls at least as deep as the straight line between its neighbours (across
    // 1, 0.55, 0, -0.55, -1), so it never bends inwards.
    private static void Bulges(float[] down, string what)
    {
        float[] across = { 1f, 1f, 0.55f, 0f, -0.55f, -1f, -1f };
        for (int k = 2; k <= 4; k++)
        {
            float t = (across[k] - across[k - 1]) / (across[k + 1] - across[k - 1]);
            Assert.GreaterOrEqual(down[k], Mathf.Lerp(down[k - 1], down[k + 1], t) - 1e-4f, $"{what}: bends inwards at {k}");
        }
    }

    [Test]
    public void TheRocksReach_IsSmoothed_IntoALine_ButNeverShallowerThanARock()
    {
        float[] reach = { 0f, 0f, 0f, 0f, 0f, 2f, 2f, 2f, 3.5f, 3.5f, 0f, 0f, 0f, 0f, 0f, 0f };
        float[] smooth = OverpassBuilder.SmoothReach(reach, 2);
        Assert.AreEqual(reach.Length, smooth.Length);
        float steepest = 0f;
        for (int i = 0; i < reach.Length; i++)
        {
            Assert.GreaterOrEqual(smooth[i], reach[i] - 1e-5f, $"at {i} the wall would end above a rock's foot");
            if (i > 0) steepest = Mathf.Max(steepest, Mathf.Abs(smooth[i] - smooth[i - 1]));
        }

        Assert.Less(steepest, 1.5f, "the 2 m to 3.5 m step and the drop to nothing are spread over the span");
        Assert.AreEqual(0f, smooth[0], 1e-5f, "far from any rock, nothing is added");
    }

    // Step 3's guard (Docs/TerrainOverpasses_2026-12-11.md): a deck is the first terrain in the game with holes, and the build strips
    // _ALPHATEST_ON from the terrain shaders unless TerrainVariantGuards finds a TerrainData with holes. Built by the real builder over
    // the valley above, on a ground of its own far from anything, in a scratch scene. Its data is kept in memory, as a deck built in Play:
    // the ground's one-pass layer mix would draw it black (2026-12-11), so it is drawn four layers a pass.
    [Test]
    public void ABuiltDeck_IsATerrainWithHoles_ThatTheBuildsAlphaTestGuardFinds()
    {
        TestScenes.StartClean();
        TerrainData groundData = null, deckData = null;
        Material groundMaterial = null, deckMaterial = null;
        ScatterPalette cover = null;
        // The underside's material (an asset, made before step 4 on some machines) unmarked first: the build must mark it again.
        var undersideAsset = AssetDatabase.LoadAssetAtPath<Material>(UndersidePath);
        try
        {
            if (undersideAsset != null)
            {
                undersideAsset.SetFloat(OverpassBuilder.SeeThroughProperty, 0f);
                undersideAsset.DisableKeyword(OverpassBuilder.SeeThroughKeyword);
            }

            var origin = new Vector3(30000f, 0f, 30000f);
            const int Res = 129; // 64 m in half-metre cells, from 12 m before the line's start (the tile reaches past its ends)
            const float Before = 12f;
            groundData = new TerrainData { heightmapResolution = Res, size = new Vector3(64f, Bank * 2f, 64f) };
            var heights = new float[Res, Res];
            for (int z = 0; z < Res; z++)
            {
                for (int x = 0; x < Res; x++)
                {
                    heights[z, x] = Valley(new Vector2(x * 0.5f - Before, z * 0.5f)) / (Bank * 2f);
                }
            }

            groundData.SetHeights(0, 0, heights);
            GameObject ground = Terrain.CreateTerrainGameObject(groundData);
            ground.transform.position = origin - new Vector3(Before, 0f, 0f);
            groundMaterial = new Material(Shader.Find(TerrainDisplacementEditor.ShaderName));
            groundMaterial.EnableKeyword(TerrainSurface.AllLayersKeyword); // as the Haven's ground, painting more than four layers
            ground.GetComponent<Terrain>().materialTemplate = groundMaterial;

            var go = new GameObject("Test Overpass", typeof(SplineContainer));
            Spline spline = go.GetComponent<SplineContainer>().Spline;
            spline.Add(new BezierKnot((Unity.Mathematics.float3)(origin + new Vector3(0f, Bank, LineZ))));
            spline.Add(new BezierKnot((Unity.Mathematics.float3)(origin + new Vector3(LineLength, Bank, LineZ))));
            var overpass = go.AddComponent<OverpassFeature>();
            var stone = AssetDatabase.LoadAssetAtPath<GameObject>(StonePath);
            Assert.IsNotNull(stone, "the Haven's small stone is gone: pick another prefab on a Mesh Surface rock");
            cover = ScriptableObject.CreateInstance<ScatterPalette>();
            cover.entries.Add(new ScatterPalette.Entry { prefab = stone, scale = new Vector2(0.3f, 0.4f) }); // small: never over the walkway
            var serializedOverpass = new SerializedObject(overpass);
            serializedOverpass.FindProperty("edgeCover").objectReferenceValue = cover;
            serializedOverpass.ApplyModifiedPropertiesWithoutUndo();
            var builder = (OverpassBuilder)FeatureBuilder.For(overpass);
            builder.Prepare(new WorldSampler(new System.Collections.Generic.List<HeightLayer>()));
            var context = new BuildContext();
            context.Builders.Add(builder);
            Terrains.Invalidate();
            builder.Objects(overpass.GeneratedRoot(true), context);
            overpass.enabled = false; // built once, here: never again by the World Builder

            Transform holder = go.transform.Find(OverpassBuilder.DeckName);
            Assert.IsNotNull(holder, "the builder made no deck");
            Terrain deck = holder.GetComponent<Terrain>();
            Assert.IsTrue(OverpassDeck.Is(deck));
            deckData = deck.terrainData;
            deckMaterial = deck.materialTemplate; // destroyed in finally whatever fails below
            Assert.AreNotSame(groundData, deckData, "the deck is a tile of its own");

            int size = deckData.holesResolution, solid = 0;
            bool[,] holes = deckData.GetHoles(0, 0, size, size);
            foreach (bool surface in holes)
            {
                if (surface) solid++;
            }

            Assert.Greater(solid, 0, "the path over the valley is deck");
            Assert.Less(solid, holes.Length, "and the rest of the tile is holes");
            Assert.IsTrue(TerrainVariantGuards.HasHoles(deckData), "the guard reads the deck's holes, so the build keeps alpha test for it");
            Assert.IsFalse(TerrainVariantGuards.HasHoles(groundData), "and the ground under it has none of its own");
            Assert.IsTrue(WorldBuilder.TerrainAssets().Any(kept => kept.asset == deckData && kept.scene == go.scene),
                "the deck's data is saved with its scene, as a world's terrain is (and held back from other saves)");

            Assert.IsNotNull(deckMaterial, "the deck has a material");
            Assert.AreSame(groundMaterial.shader, deckMaterial.shader, "the deck is drawn with the ground's shader");
            Assert.IsFalse(deckMaterial.IsKeywordEnabled(TerrainSurface.AllLayersKeyword),
                "no TerrainSurface binds this deck's layers, so it is drawn four layers a pass (with the one-pass mix it drew black)");
            Assert.IsTrue(groundMaterial.IsKeywordEnabled(TerrainSurface.AllLayersKeyword), "the ground keeps its one-pass mix");
            Assert.IsTrue(FadesOverThePlayer(deckMaterial), "the deck fades over the player below it, as roofs do");
            Assert.IsFalse(groundMaterial.IsKeywordEnabled(OverpassBuilder.SeeThroughKeyword), "the ground never does: no discard in it");
            Transform underside = go.transform.Find(WorldFeature.GeneratedName + "/Underside");
            Assert.IsNotNull(underside, "the builder made no underside");
            Material rock = underside.GetComponent<MeshRenderer>().sharedMaterial;
            Assert.AreEqual(MeshSurface.ShaderName, rock.shader.name);
            Assert.IsTrue(FadesOverThePlayer(rock), "the rock under the deck fades with it (marked again by the build)");

            // The cover laid on the deck: its Mesh Surface rock swapped for the twin that fades, kept as an override on the instance.
            Transform generated = go.transform.Find(WorldFeature.GeneratedName);
            GameObject[] stones = generated.Cast<Transform>().Select(child => child.gameObject)
                .Where(child => PrefabUtility.GetCorrespondingObjectFromSource(child) == stone).ToArray();
            Assert.Greater(stones.Length, 0, "the builder laid no cover");
            foreach (GameObject piece in stones)
            {
                foreach (Renderer renderer in piece.GetComponentsInChildren<Renderer>(true))
                {
                    foreach (Material material in renderer.sharedMaterials)
                    {
                        Assert.IsTrue(material.shader.name != MeshSurface.ShaderName || FadesOverThePlayer(material),
                            $"{piece.name}'s {material.name} fades over the player, as the deck it lies on");
                    }
                }

                Assert.IsTrue(PrefabUtility.GetPropertyModifications(piece).Any(m => m.propertyPath.StartsWith("m_Materials")),
                    $"{piece.name}'s twin is an override on the instance (or the prefab's own material comes back)");
            }

            Rebuild(overpass, context);
            Assert.AreSame(deckMaterial, deck.materialTemplate, "built again, the deck keeps its copy: no second one made");
            Assert.IsFalse(deckMaterial.IsKeywordEnabled(TerrainSurface.AllLayersKeyword), "and it is still four layers a pass");
            groundMaterial.DisableKeyword(TerrainSurface.AllLayersKeyword);
            Rebuild(overpass, context);
            Assert.AreSame(deckMaterial, deck.materialTemplate,
                "a ground drawn four layers a pass gives its deck the copy all the same: the deck fades over the player, the ground must not");
            Assert.IsTrue(FadesOverThePlayer(deckMaterial), "and the copy still fades");
            Assert.IsFalse(groundMaterial.IsKeywordEnabled(OverpassBuilder.SeeThroughKeyword), "and the ground still does not");

            // The line shortened to a point: nothing is crossed, so no deck is left standing with its holes and collider.
            spline.RemoveAt(1);
            Rebuild(overpass, context);
            Assert.IsTrue(holder == null, "the deck is gone");
            Assert.AreSame(deckData, overpass.Deck, "its data stays on the feature for the next build");
        }
        finally
        {
            TestScenes.StartClean();
            foreach (TerrainData data in new[] { groundData, deckData })
            {
                if (data != null)
                {
                    Undo.ClearUndo(data);
                    Object.DestroyImmediate(data);
                }
            }

            foreach (Material material in new[] { groundMaterial, deckMaterial })
            {
                if (material != null)
                {
                    Object.DestroyImmediate(material);
                }
            }

            if (cover != null)
            {
                Object.DestroyImmediate(cover);
            }

            OverpassBuilder.MarkSeeThrough(undersideAsset); // as the build leaves it, whatever failed above
            Terrains.Invalidate();
        }
    }

    private const string UndersidePath = "Assets/_Project/Art/Terrain/World/Cliff Rock/Overpass Underside.mat";
    private const string StonePath = "Assets/_Project/Art/Vegetation/Misty Woods/Undergrowth/Small Stone.prefab";

    private static bool FadesOverThePlayer(Material material) =>
        material.GetFloat(OverpassBuilder.SeeThroughProperty) == 1f && material.IsKeywordEnabled(OverpassBuilder.SeeThroughKeyword);

    // 2026-12-11: the Scene view outline took an overpass for a path (a cast) and threw on every repaint while one was drawn or
    // selected (428 errors as the user drew one over a pond). An overpass is one width all along; a path keeps its own widths.
    [Test]
    public void TheOutline_TakesAnOverpassForOneWidth_AndAPathForItsOwn()
    {
        var overpassObject = new GameObject("Test Overpass", typeof(SplineContainer));
        var pathObject = new GameObject("Test Path", typeof(SplineContainer));
        try
        {
            var overpass = overpassObject.AddComponent<OverpassFeature>();
            var path = pathObject.AddComponent<PathFeature>();
            Assert.IsNull(WorldFeatureEditor.WidthsAtKnots(overpass), "an overpass has no widths at its knots: one width all along");
            Assert.AreSame(path.WidthAtKnots, WorldFeatureEditor.WidthsAtKnots(path), "a path keeps its widths at its knots");
        }
        finally
        {
            Object.DestroyImmediate(overpassObject);
            Object.DestroyImmediate(pathObject);
        }
    }

    // Step 4 (Docs/TerrainOverpasses_2026-12-11.md): the rocks laid on a deck fade over the player with it through a twin of their Mesh
    // Surface material, a Material Variant that follows the original's every property; the rock everywhere else stays solid. Found
    // again by the next build, not made twice, and the original's keywords follow it there. The side rocks' Layered Lit fades already:
    // given back as it is. A rock of the test's own, so the twin is made here and not only found.
    [Test]
    public void TheRocksOnADeck_FadeThroughATwinOfTheirMaterial_AndTheSameRockElsewhereStaysSolid()
    {
        const string Folder = "Assets/__OverpassTwinTest";
        AssetDatabase.DeleteAsset(Folder); // a run that died half way
        AssetDatabase.CreateFolder("Assets", "__OverpassTwinTest");
        var rock = new Material(Shader.Find(MeshSurface.ShaderName)) { name = "Overpass Twin Test Rock" };
        rock.SetFloat("_HeightStrength", 0.37f);
        AssetDatabase.CreateAsset(rock, Folder + "/" + rock.name + ".mat");
        string twinPath = null;
        var layered = new Material(Shader.Find("Safe Haven/Layered Lit"));
        try
        {
            Material twin = OverpassBuilder.SeeThroughTwin(rock);
            twinPath = AssetDatabase.GetAssetPath(twin);
            Assert.AreNotSame(rock, twin);
            Assert.IsTrue(EditorUtility.IsPersistent(twin), "saved, so a scene keeps it");
            Assert.AreSame(rock, twin.parent, "a variant of the rock's own material");
            Assert.IsTrue(twin.IsKeywordEnabled(OverpassBuilder.SeeThroughKeyword), "the twin fades");
            Assert.IsFalse(rock.IsKeywordEnabled(OverpassBuilder.SeeThroughKeyword), "the rock everywhere else stays solid");
            Assert.AreEqual(0.37f, twin.GetFloat("_HeightStrength"), 1e-5f, "and keeps its relief");

            Assert.AreEqual(twinPath, AssetDatabase.GetAssetPath(OverpassBuilder.SeeThroughTwin(rock)),
                "asked again (the next build): the same twin, found where it was saved");
            string folder = System.IO.Path.GetDirectoryName(twinPath).Replace('\\', '/');
            Assert.AreEqual(1, AssetDatabase.FindAssets("t:Material", new[] { folder })
                    .Count(guid => AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid)).parent == rock),
                "and never a second one made");

            rock.EnableKeyword("_SEASON_SNOW"); // the rock made to take snow later: a variant's keywords are its own
            rock.SetFloat("_SeasonSnow", 1f);
            Material again = OverpassBuilder.SeeThroughTwin(rock);
            Assert.IsTrue(again.IsKeywordEnabled("_SEASON_SNOW"), "the next build gives the twin the rock's new keyword");
            Assert.IsTrue(again.IsKeywordEnabled(OverpassBuilder.SeeThroughKeyword), "and it still fades");

            Assert.AreSame(layered, OverpassBuilder.SeeThroughTwin(layered), "Layered Lit fades already");
        }
        finally
        {
            Object.DestroyImmediate(layered);
            if (!string.IsNullOrEmpty(twinPath))
            {
                AssetDatabase.DeleteAsset(twinPath);
            }

            AssetDatabase.DeleteAsset(Folder);
        }
    }

    // Step 4: depth priming draws the colour only where the depth prepass wrote, so the colour, depth and depth-normals fragments of the
    // deck and its rock must clip alike (or the stipple shows the sky); a clip in the shadow caster would hole the deck's shadow.
    [Test]
    public void TheDeckAndItsRock_ClipInColourDepthAndNormals_ButNeverInTheirShadows()
    {
        string passes = System.IO.File.ReadAllText("Assets/_Project/Shaders/Terrain/WorldTerrainLitPasses.hlsl");
        string normals = System.IO.File.ReadAllText("Assets/_Project/Shaders/Terrain/WorldTerrainDepthNormals.hlsl");
        ClipsAfterTheHoles(Body(passes, "void SplatmapFragment("), "the deck's colour (regenerate with AgentScripts/GenerateWorldTerrainShader.py)");
        ClipsAfterTheHoles(Body(passes, "half4 DepthOnlyFragment("), "the deck's depth");
        ClipsAfterTheHoles(Body(normals, "void DepthNormalOnlyFragment("), "the deck's depth and normals");
        StringAssert.DoesNotContain("SeeThrough", Body(passes, "half4 ShadowPassFragment("), "the deck's shadow stays whole");

        // The keyword in each terrain pass that clips (the rest of the ground keeps no discard), never in the shadow caster.
        string terrain = System.IO.File.ReadAllText("Assets/_Project/Shaders/Terrain/WorldTerrainLit.shader");
        foreach (string pass in new[] { "ForwardLit", "GBuffer", "DepthOnly", "DepthNormals" })
        {
            StringAssert.Contains(OverpassBuilder.SeeThroughKeyword, Pass(terrain, pass), $"the deck's {pass} has the keyword");
        }

        StringAssert.DoesNotContain(OverpassBuilder.SeeThroughKeyword, Pass(terrain, "ShadowCaster"), "the deck's shadow stays whole");

        string mesh = System.IO.File.ReadAllText("Assets/_Project/Shaders/MeshSurface.shader");
        foreach (string pass in new[] { "ForwardLit", "DepthOnly", "DepthNormals" })
        {
            string block = Pass(mesh, pass);
            StringAssert.Contains("#pragma fragment Mesh", block, $"the rock's {pass} clips (MeshSurfaceSeeThrough.hlsl)");
            StringAssert.Contains(OverpassBuilder.SeeThroughKeyword, block, $"the rock's {pass} has the keyword");
        }

        StringAssert.DoesNotContain(OverpassBuilder.SeeThroughKeyword, Pass(mesh, "ShadowCaster"), "the rock's shadow stays whole");
        StringAssert.Contains("SeeThroughOverheadClip", System.IO.File.ReadAllText("Assets/_Project/Shaders/MeshSurfaceSeeThrough.hlsl"),
            "the rock fades only over the player's head, as the deck does");
    }

    // The clip comes after the hole clip's #endif, behind the deck's keyword, and only over the player's head: a patch with no hole is
    // drawn without _ALPHATEST_ON (inside that #if the walkway's solid middle stayed whole), and a player crossing the deck keeps the
    // walkway behind them.
    private static void ClipsAfterTheHoles(string body, string what)
    {
        int holes = body.IndexOf("ClipHoles(", System.StringComparison.Ordinal);
        Assert.GreaterOrEqual(holes, 0, what + ": no hole clip");
        int endif = body.IndexOf("#endif", holes, System.StringComparison.Ordinal);
        int guard = body.IndexOf("#if defined(" + OverpassBuilder.SeeThroughKeyword + ")", System.StringComparison.Ordinal);
        int clip = body.IndexOf("SeeThroughOverheadClip(", System.StringComparison.Ordinal);
        Assert.Greater(guard, endif, what + ": the keyword's guard comes after the hole clip's #endif");
        Assert.Greater(clip, guard, what + ": the overhead clip is behind the keyword");
        Assert.Greater(body.IndexOf("#endif", clip, System.StringComparison.Ordinal), clip, what + ": and its guard is closed");
    }

    private static string Body(string text, string function)
    {
        text = text.Replace("\r\n", "\n"); // whatever line ends the checkout gave
        int start = text.IndexOf(function, System.StringComparison.Ordinal);
        Assert.GreaterOrEqual(start, 0, function + " is missing");
        return text.Substring(start, text.IndexOf("\n}\n", start, System.StringComparison.Ordinal) - start);
    }

    private static string Pass(string shader, string name)
    {
        int start = shader.IndexOf($"Name \"{name}\"", System.StringComparison.Ordinal);
        Assert.GreaterOrEqual(start, 0, name + " pass is missing");
        return shader.Substring(start, shader.IndexOf("ENDHLSL", start, System.StringComparison.Ordinal) - start);
    }

    // The World Builder's build of one feature, again.
    private static void Rebuild(OverpassFeature overpass, BuildContext context)
    {
        var builder = (OverpassBuilder)FeatureBuilder.For(overpass);
        builder.Prepare(new WorldSampler(new System.Collections.Generic.List<HeightLayer>()));
        builder.Objects(overpass.GeneratedRoot(true), context);
    }

    [Test]
    public void TheWorldBuilder_KnowsTheOverpass_AndLeavesTheValleysHeightsAlone()
    {
        var go = new GameObject("Test Overpass", typeof(SplineContainer));
        try
        {
            go.SetActive(false); // never built here
            var overpass = go.AddComponent<OverpassFeature>();
            Assert.IsInstanceOf<OverpassBuilder>(FeatureBuilder.For(overpass));
            Assert.AreEqual("Overpass", FeaturePresets.KindName(typeof(OverpassFeature)));
            Assert.IsFalse(overpass.AffectsHeights, "the deck is a tile of its own: the valley's heights are never changed");
            Assert.IsTrue(overpass.ShapesTerrain, "built with the terrain, so it clears the trees and grass the deck would cut through");
        }
        finally
        {
            Object.DestroyImmediate(go);
        }
    }
}
