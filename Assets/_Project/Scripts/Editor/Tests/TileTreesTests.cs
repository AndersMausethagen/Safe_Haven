using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Which tiles of a world draw their trees (TileTrees): the one stood on and any near it, one the camera looks over however it got there,
/// and none behind it, far off or past the trees' distance. Two kilometres' worth of trees nobody can see was a third of each frame.
/// </summary>
public class TileTreesTests
{
    // The tile east of the Haven's, its trees up to 60 m.
    private static readonly Bounds East = new Bounds(new Vector3(1000f, 30f, 0f), new Vector3(1000f, 60f, 1000f));
    private GameObject holder;

    [TearDown]
    public void Clean() => Object.DestroyImmediate(holder);

    private bool Needed(Vector3 eye, float pitch, float yaw, float farthest, float pad = TileTrees.Pad)
    {
        holder = holder != null ? holder : new GameObject("TileTreesTests camera", typeof(Camera));
        holder.GetComponent<Camera>().enabled = false;
        var camera = holder.GetComponent<Camera>();
        camera.fieldOfView = 40f;
        camera.aspect = 32f / 9f;
        camera.farClipPlane = farthest;
        camera.transform.SetPositionAndRotation(eye, Quaternion.Euler(pitch, yaw, 0f));
        return TileTrees.Needed(GeometryUtility.CalculateFrustumPlanes(camera), TileTrees.Seen(camera, East.min.y), eye, East, 680f,
            TileTrees.NearFor(camera.transform.forward), pad);
    }

    [TestCase(0f, false, TestName = "From above, by the portal: not the next tile")]
    [TestCase(350f, false, TestName = "From above, 150 m from the seam: its ground and its trees' shadows are out of view")]
    [TestCase(440f, true, TestName = "From above, 60 m from the seam: near")]
    [TestCase(800f, true, TestName = "From above, on it")]
    public void FromAbove_ATileIsNeededNearItsSeam(float x, bool needed) =>
        Assert.AreEqual(needed, Needed(new Vector3(x, 37f, 0f), 60f, 0f, 250f));

    [Test]
    public void LookingOut_ATileIsNeeded_OnlyWhenTheCameraTurnsToIt()
    {
        var eye = new Vector3(200f, 4f, 0f);
        Assert.IsTrue(Needed(eye, 5f, 90f, 1000f), "300 m off, looked at");
        Assert.IsFalse(Needed(eye, 5f, 270f, 1000f), "behind the camera");
        Assert.IsTrue(Needed(new Vector3(380f, 4f, 0f), 5f, 270f, 1000f), "behind it, but near enough to stand mirrored in the water");
        Assert.IsFalse(Needed(new Vector3(-300f, 4f, 0f), 5f, 90f, 2000f), "800 m off: past the trees' distance, whatever the camera sees");
    }

    // A tile out of view whose trees' shadows still fall into it: the evening sun's are long.
    [Test]
    public void ALowSun_BringsTheNextTilesShadowsIntoView()
    {
        float noon = TileTrees.PadUnder(Quaternion.Euler(60f, 90f, 0f) * Vector3.forward), dusk = TileTrees.PadUnder(Quaternion.Euler(12f, 90f, 0f) * Vector3.forward);
        var eye = new Vector3(350f, 37f, 0f);
        Assert.IsFalse(Needed(eye, 60f, 0f, 250f, noon));
        Assert.IsTrue(Needed(eye, 60f, 0f, 250f, dusk));
    }
}
