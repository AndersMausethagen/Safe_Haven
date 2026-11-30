using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The Keeper's view's own painted look (the user, 2026-11-30, with a picture: "dark weathered wood and wrought iron, muted bronze and warm
/// parchment, discreet Norse ornament ... the world stays the main thing"): sliced pieces painted for it (Tools/UI/keeper_art.py from
/// generated paintings) in Resources/KeeperArt, laid on the kit's cards. Without the art a card keeps the kit's look.
/// </summary>
public static class KeeperArt
{
    /// <summary>The painted pieces.</summary>
    public enum Piece
    {
        /// <summary>A panel's wood and iron frame.</summary>
        Frame,
        /// <summary>A square tool button.</summary>
        Button,
        /// <summary>A tab, and the tab chosen.</summary>
        Tab,
        TabOn,
        /// <summary>A row in a list (an alert, a person).</summary>
        Row,
    }

    private static readonly Sprite[] Loaded = new Sprite[5];
    private static readonly bool[] Looked = new bool[5];

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        System.Array.Clear(Loaded, 0, Loaded.Length);
        System.Array.Clear(Looked, 0, Looked.Length);
        medallion = null;
        medallionLooked = false;
    }

    private static Sprite medallion;
    private static bool medallionLooked;

    /// <summary>The Haven's emblem, a bronze medallion with the tree (the top left's crest), or null.</summary>
    public static Sprite Medallion
    {
        get
        {
            if (!medallionLooked)
            {
                medallionLooked = true;
                medallion = Resources.Load<Sprite>("KeeperArt/Medallion");
            }

            return medallion;
        }
    }

    /// <summary>The painting of <paramref name="piece"/>, or null when there is none.</summary>
    public static Sprite Of(Piece piece)
    {
        int i = (int)piece;
        if (!Looked[i])
        {
            Looked[i] = true;
            // A row is the frame's painting, its border drawn thinner (BorderScale).
            Loaded[i] = Resources.Load<Sprite>("KeeperArt/" + (piece == Piece.Row ? Piece.Frame : piece));
            UIHighlight.RegisterShape(Loaded[i]);
        }

        return Loaded[i];
    }

    /// <summary>Lays <paramref name="piece"/>'s painting on <paramref name="card"/>'s own image (sliced, in its own colours), its kit rim
    /// hidden; nothing without the art.</summary>
    public static void Dress(RectTransform card, Piece piece)
    {
        Sprite art = Of(piece);
        if (card == null || art == null || !card.TryGetComponent(out Image image))
        {
            return;
        }

        image.sprite = art;
        image.type = Image.Type.Sliced;
        // The painted borders drawn at the size of the piece (a frame's iron corners, a button's rim).
        image.pixelsPerUnitMultiplier = BorderScale(piece);
        image.color = Color.white;
        // Its hover light in the painting's shape, if it has one already (one put on later finds the shape itself).
        if (card.TryGetComponent(out UIHighlight highlight))
        {
            highlight.FollowShape(art, image.pixelsPerUnitMultiplier);
        }

        // The painting has its own rim and corners: the kit's are put away.
        foreach (Transform child in card)
        {
            if (child.name == "Rim" || child.name == "Scroll Corners")
            {
                child.gameObject.SetActive(false);
            }
        }
    }

    /// <summary>How much smaller than its painting a piece's border is drawn: the larger, the thinner its frame.</summary>
    public static float BorderScale(Piece piece) => piece switch
    {
        Piece.Frame => 3.4f,
        // Thin enough for a 40 px row: two borders of 112 / 6 = 19 px leave its middle (corners squashed below that).
        Piece.Row => 6f,
        Piece.Button => 5f,
        Piece.Tab => 2.8f,
        Piece.TabOn => 2.8f,
        _ => 2f,
    };
}
