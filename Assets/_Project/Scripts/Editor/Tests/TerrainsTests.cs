using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using SurfacePick = Terrains.SurfacePick;

/// <summary>
/// <see cref="Terrains.SurfaceBelow"/> for terrain over terrain (a deck tile over a valley, Docs/TerrainOverpasses_2026-12-11.md): the
/// choice among the surfaces that hold a point, on plain numbers; then two real terrains stacked in the test runner's own scene (a
/// valley and a deck cut away to a path), for the hole lookup, the tile edges, the top surface seen from above and edit-mode refresh.
/// </summary>
public class TerrainsTests
{
    private const int Valley = 0, Deck = 1;
    private const float ValleyFloor = 2f, DeckTop = 12f;

    private static SurfacePick Pick(float pointY, bool deckHole = false, bool valleyHole = false)
    {
        SurfacePick pick = SurfacePick.Start;
        pick.Consider(Valley, ValleyFloor, valleyHole, pointY);
        pick.Consider(Deck, DeckTop, deckHole, pointY);
        return pick;
    }

    [Test]
    public void OnTheDeck_TheDeckIsTheGround_AndUnderIt_TheValleyIs()
    {
        Assert.AreEqual(Deck, Pick(DeckTop + 0.1f).Chosen, "standing on the deck");
        Assert.AreEqual(DeckTop, Pick(DeckTop + 0.1f).ChosenHeight);
        Assert.AreEqual(Valley, Pick(ValleyFloor + 0.1f).Chosen, "walking under the deck");
        Assert.AreEqual(ValleyFloor, Pick(ValleyFloor + 0.1f).ChosenHeight);
        Assert.AreEqual(Deck, Pick(DeckTop + 40f).Chosen, "a bird over the deck lands on it");
    }

    [Test]
    public void FeetALittleUnderTheSurface_StillStandOnIt_ButNotFromUnderTheDeck()
    {
        Assert.AreEqual(Deck, Pick(DeckTop - Terrains.Reach * 0.9f).Chosen, "sunk into the deck by displacement or a footprint");
        Assert.AreEqual(Valley, Pick(DeckTop - Terrains.Reach * 1.1f).Chosen, "just under the deck is the valley's space");
    }

    [Test]
    public void AHoleInTheDeck_LetsThePointThroughToTheValley()
    {
        Assert.AreEqual(Valley, Pick(DeckTop + 0.1f, deckHole: true).Chosen, "the cut-away part of the tile is not ground");
        Assert.AreEqual(Deck, Pick(DeckTop + 0.1f, valleyHole: true).Chosen);
        Assert.AreEqual(-1, Pick(DeckTop + 0.1f, deckHole: true, valleyHole: true).Chosen, "holes all the way down: no ground");
    }

    [Test]
    public void APointUnderEveryGround_TakesTheLowestAboveIt()
    {
        // A dropped item or a probe under the valley floor surfaces on the floor, not on the deck.
        Assert.AreEqual(Valley, Pick(ValleyFloor - 5f).Chosen);
        Assert.AreEqual(ValleyFloor, Pick(ValleyFloor - 5f).ChosenHeight);
    }

    [Test]
    public void TheOrderTheTerrainsComeIn_ChangesNothing()
    {
        foreach (float y in new[] { ValleyFloor - 5f, ValleyFloor + 0.1f, DeckTop - 1f, DeckTop + 0.1f, DeckTop + 40f })
        {
            SurfacePick reversed = SurfacePick.Start;
            reversed.Consider(Deck, DeckTop, false, y);
            reversed.Consider(Valley, ValleyFloor, false, y);
            Assert.AreEqual(Pick(y).Chosen, reversed.Chosen, $"at {y}");
            Assert.AreEqual(Pick(y).ChosenHeight, reversed.ChosenHeight, $"at {y}");
        }
    }

    [Test]
    public void OneSurface_IsAlwaysTheGround_UnlessItIsAHole()
    {
        // One terrain holding the point (every scene today): the answer the rectangle test gave before.
        foreach (float y in new[] { -100f, ValleyFloor, 500f })
        {
            SurfacePick pick = SurfacePick.Start;
            pick.Consider(3, ValleyFloor, false, y);
            Assert.AreEqual(3, pick.Chosen, $"at {y}");
            Assert.AreEqual(ValleyFloor, pick.ChosenHeight, $"at {y}");
        }

        SurfacePick hole = SurfacePick.Start;
        hole.Consider(3, ValleyFloor, true, ValleyFloor);
        Assert.AreEqual(-1, hole.Chosen);
    }

    // ------------------------------------------------------------------ two real terrains

    // Far from anything a test scene might hold. The valley: 64 m square, flat at ValleyFloor. The deck over it: the same square at
    // DeckTop, cut away (holes) everywhere but a path from west to east, z 28-36 m (2 m hole cells 14-17).
    private static readonly Vector3 Corner = new Vector3(20000f, 0f, 20000f);
    private const float Side = 64f, PathFrom = 28f, PathTo = 36f;
    private readonly List<Object> made = new List<Object>();

    private Terrain MakeTile(string name, float top, bool pathOnly, float east = 0f)
    {
        var data = new TerrainData { heightmapResolution = 33 };
        data.size = new Vector3(Side, 50f, Side);
        var heights = new float[33, 33];
        for (int z = 0; z < 33; z++)
            for (int x = 0; x < 33; x++)
                heights[z, x] = top / 50f;
        data.SetHeights(0, 0, heights);
        if (pathOnly)
        {
            var surface = new bool[32, 32]; // [z, x], true = ground
            for (int z = 0; z < 32; z++)
                for (int x = 0; x < 32; x++)
                    surface[z, x] = z * 2f >= PathFrom && z * 2f < PathTo;
            data.SetHoles(0, 0, surface);
        }

        GameObject tile = Terrain.CreateTerrainGameObject(data);
        tile.name = name;
        tile.transform.position = Corner + new Vector3(east, 0f, 0f);
        made.Add(tile);
        made.Add(data);
        return tile.GetComponent<Terrain>();
    }

    private (Terrain Valley, Terrain Deck) MakeBoth()
    {
        Assume.That(SceneManager.GetActiveScene().path, Is.Empty, "only in the test runner's own scene");
        return (MakeTile("Test Valley", ValleyFloor, false), MakeTile("Test Deck", DeckTop, true));
    }

    [TearDown]
    public void TearDown()
    {
        foreach (Object o in made)
        {
            if (o != null) Object.DestroyImmediate(o);
        }

        made.Clear();
    }

    private static Vector3 At(float x, float y, float z) => Corner + new Vector3(x, y, z);

    [Test]
    public void StackedTiles_TheDeckPathIsGround_ItsHolesAndTheSpaceUnderItAreTheValleys()
    {
        (Terrain valley, Terrain deck) = MakeBoth();
        Assert.IsTrue(Terrains.SurfaceBelow(At(5f, DeckTop + 0.1f, 32f), out Terrain on, out float height), "on the path");
        Assert.AreSame(deck, on);
        Assert.AreEqual(DeckTop, height, 0.01f);

        // x and z the right way round: across the path (z 20 m) is a hole at x = 5 m, where a swapped lookup would read the path.
        Assert.IsTrue(Terrains.SurfaceBelow(At(32f, DeckTop + 0.1f, 20f), out on, out height), "beside the path");
        Assert.AreSame(valley, on, "the cut-away deck is not ground: the point falls through to the valley");
        Assert.AreEqual(ValleyFloor, height, 0.01f);

        Assert.AreSame(valley, Terrains.At(At(5f, ValleyFloor + 0.1f, 32f)), "walking under the deck");
        Assert.AreEqual(DeckTop, Terrains.GroundHeight(At(5f, DeckTop - Terrains.Reach * 0.5f, 32f), -1f), 0.01f, "feet sunk a little into the deck");
    }

    [Test]
    public void StackedTiles_TheFarEdgeAndOffTheTiles_AnswerWithoutFailing()
    {
        (Terrain valley, Terrain deck) = MakeBoth();
        // The last row and column (0-1 across = exactly 1) read the last hole cell, not one past it.
        Assert.AreSame(deck, Terrains.At(At(Side, DeckTop + 0.1f, 32f)), "the east edge of the path");
        Assert.AreSame(valley, Terrains.At(At(Side, DeckTop + 0.1f, Side)), "the north-east corner, a hole in the deck");

        Assert.IsNull(Terrains.At(At(-1f, 0f, 32f)), "west of both tiles: no terrain");
        Assert.IsFalse(Terrains.SurfaceBelow(At(Side + 1f, 0f, 32f), out _, out _));
        Assert.AreEqual(-7f, Terrains.GroundHeight(At(Side + 1f, 0f, 32f), -7f), "off the tiles: the fallback");
        Assert.AreEqual(-7f, Terrains.GroundSeenFromAbove(Corner.x - 1f, Corner.z + 32f, -7f));
    }

    [Test]
    public void StackedTiles_SeenFromAbove_IsTheTopSurface_ADeckOverTheValley()
    {
        MakeBoth();
        Assert.AreEqual(DeckTop, Terrains.GroundSeenFromAbove(Corner.x + 5f, Corner.z + 32f, -1f), 0.01f, "over the path");
        Assert.AreEqual(ValleyFloor, Terrains.GroundSeenFromAbove(Corner.x + 5f, Corner.z + 10f, -1f), 0.01f, "over a hole");
        // HeightUnder answers as SurfaceBelow does wherever there is a surface: over the path, the deck; under it, the valley.
        Assert.IsTrue(Terrains.HeightUnder(At(5f, DeckTop + 1f, 32f), out float under));
        Assert.AreEqual(DeckTop, under, 0.01f);
        Assert.IsTrue(Terrains.HeightUnder(At(5f, ValleyFloor + 1f, 32f), out under));
        Assert.AreEqual(ValleyFloor, under, 0.01f);
    }

    // A world of several tiles (Docs/HavenWorldMapPlan_2026-12-11.md, step 3.3): the land is the tile under the point, whichever Unity
    // calls active, and never the deck over it.
    [Test]
    public void TilesSideBySide_TheLandIsTheTileUnderThePoint_NeverTheDeck()
    {
        (Terrain valley, Terrain deck) = MakeBoth();
        deck.gameObject.AddComponent<OverpassDeck>();
        const float HighLand = 20f;
        Terrain next = MakeTile("Test Next Tile", HighLand, false, Side);

        Assert.AreSame(valley, Terrains.LandAt(At(5f, 300f, 32f)), "from far over the deck's path, the valley is still the land");
        Assert.IsTrue(Terrains.LandHeight(At(5f, 300f, 32f), out float height));
        Assert.AreEqual(ValleyFloor, height, 0.01f);
        Assert.AreSame(next, Terrains.LandAt(At(Side + 5f, 0f, 32f)), "past the seam, the next tile");
        Assert.IsTrue(Terrains.LandHeight(At(Side + 5f, 0f, 32f), out height));
        Assert.AreEqual(HighLand, height, 0.01f);

        Assert.IsNull(Terrains.LandAt(At(Side * 2f + 1f, 0f, 32f)), "past both tiles");
        Assert.IsFalse(Terrains.LandHeight(At(Side * 2f + 1f, 3f, 32f), out height));
        Assert.AreEqual(3f, height, "off every tile the point keeps its height");
    }

    [Test]
    public void APointer_MeetsTheLandOfEitherTile_ThroughTheDeck()
    {
        (_, Terrain deck) = MakeBoth();
        deck.gameObject.AddComponent<OverpassDeck>();
        const float HighLand = 20f;
        MakeTile("Test Next Tile", HighLand, false, Side);
        Physics.SyncTransforms();

        Assert.IsTrue(Terrains.RaycastLand(new Ray(At(5f, 100f, 32f), Vector3.down), 600f, out RaycastHit hit), "over the deck's path");
        Assert.AreEqual(ValleyFloor, hit.point.y, 0.05f, "the land under the deck");
        Assert.IsTrue(Terrains.RaycastLand(new Ray(At(Side + 20f, 100f, 32f), Vector3.down), 600f, out hit));
        Assert.AreEqual(HighLand, hit.point.y, 0.05f, "the next tile's land");

        // From the next tile's side, low and flat towards the valley: its own ground first, not the farther tile's.
        var down = new Ray(At(Side + 30f, 30f, 32f), new Vector3(-1f, -0.5f, 0f).normalized);
        Assert.IsTrue(Terrains.RaycastLand(down, 600f, out hit));
        Assert.AreEqual(HighLand, hit.point.y, 0.05f, "the nearer of the two grounds on the ray");
        Assert.IsFalse(Terrains.RaycastLand(new Ray(At(5f, 100f, 32f), Vector3.down), 50f, out _), "not past the distance asked for");
    }

    [Test]
    public void InEditMode_ADeckSwitchedOff_IsNoLongerGround_AtOnce()
    {
        // Time.frameCount stays 0 out of play: a lookup that kept its terrains for the frame never saw this change.
        (Terrain valley, Terrain deck) = MakeBoth();
        Vector3 onPath = At(5f, DeckTop + 0.1f, 32f);
        Assert.AreSame(deck, Terrains.At(onPath));
        deck.gameObject.SetActive(false);
        Assert.AreSame(valley, Terrains.At(onPath), "the deck switched off");
        Assert.AreEqual(ValleyFloor, Terrains.GroundHeight(onPath, -1f), 0.01f);
        deck.gameObject.SetActive(true);
        Assert.AreSame(deck, Terrains.At(onPath), "and on again");
    }
}
