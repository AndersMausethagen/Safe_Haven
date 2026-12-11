using NUnit.Framework;
using SurfacePick = Terrains.SurfacePick;

/// <summary>
/// The choice behind <see cref="Terrains.SurfaceBelow"/>: which of the surfaces that hold a point is the ground under it, for terrain
/// over terrain (a deck tile over a valley, Docs/TerrainOverpasses_2026-12-11.md). Plain numbers; the real terrains are checked in the
/// Editor (no terrains built in tests).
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
        }

        SurfacePick hole = SurfacePick.Start;
        hole.Consider(3, ValleyFloor, true, ValleyFloor);
        Assert.AreEqual(-1, hole.Chosen);
    }
}
