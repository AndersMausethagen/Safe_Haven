using NUnit.Framework;
using UnityEngine;

/// <summary>The HUD width (Options › Gameplay › HUD Width): side-pinned parts move in on a screen wider than it, and not
/// at all on one no wider.</summary>
public sealed class HudSideInsetTests
{
    [Test]
    public void ACornerMovesInOnAnUltrawideScreenOnly()
    {
        Vector2 ultrawide = new Vector2(5120f, 1440f), wide = new Vector2(1920f, 1080f);
        Assert.AreEqual((5120f - 1440f * 21f / 9f) * 0.5f, HudSideInset.InsetFor(ultrawide, 21f / 9f), 0.5f, "32:9 at 21:9: in by the difference's half");
        Assert.AreEqual(0f, HudSideInset.InsetFor(wide, 21f / 9f), 1e-3f, "16:9 is within 21:9: nothing moves");
        Assert.AreEqual(0f, HudSideInset.InsetFor(ultrawide, float.PositiveInfinity), 1e-3f, "Full: nothing moves");
    }

    [Test]
    public void PanelsInsideAStretchedHudPrefabAreReached()
    {
        var root = new GameObject("Canvas", typeof(RectTransform));
        try
        {
            RectTransform hud = Child(root.transform, "Quest HUD", Vector2.zero, Vector2.one);
            RectTransform panel = Child(hud, "Panel", Vector2.one, Vector2.one);
            RectTransform middle = Child(hud, "Middle", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f));
            RectTransform corner = Child(root.transform, "Corner", Vector2.zero, Vector2.zero);

            HudSideInset.OnSideChildren(root.transform);

            Assert.IsNotNull(panel.GetComponent<HudSideInset>(), "a right-pinned panel inside a stretched prefab moves in");
            Assert.IsNotNull(corner.GetComponent<HudSideInset>(), "a left-pinned child of the canvas moves in");
            Assert.IsNull(middle.GetComponent<HudSideInset>(), "a part pinned to the middle stays");
            Assert.IsNull(hud.GetComponent<HudSideInset>(), "the stretched prefab itself stays");
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static RectTransform Child(Transform parent, string name, Vector2 min, Vector2 max)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        rect.anchorMin = min;
        rect.anchorMax = max;
        return rect;
    }
}
