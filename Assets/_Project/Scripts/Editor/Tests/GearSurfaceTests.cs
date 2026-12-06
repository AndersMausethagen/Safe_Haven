using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Edit Mode tests for GearSurface, the surface of generated gear: the worn texture once an item is worn down (and back
/// once repaired) through the property block, so the rain's wet material copies don't lose it; inscriptions lit per
/// renderer; one Gear Look's meshes told apart from the rest of an outfit.
/// </summary>
public sealed class GearSurfaceTests
{
    private readonly List<Object> created = new List<Object>();

    [TearDown]
    public void TearDown()
    {
        foreach (Object thing in created)
        {
            Object.DestroyImmediate(thing);
        }

        created.Clear();
    }

    [Test]
    public void IsWorn_FromTheSettingsShare_NeverForWhatDoesNotWear()
    {
        ItemDefinition axe = Create<ItemDefinition>("axe");
        var data = new SerializedObject(axe);
        data.FindProperty("toolType").intValue = (int)ToolType.Axe;
        data.FindProperty("toolTier").intValue = 1;
        data.ApplyModifiedPropertiesWithoutUndo();
        Assume.That(GearWear.MostOf(axe), Is.GreaterThan(0), "the axe wears");
        float below = DurabilitySettings.Current.WornLookBelow;

        Assert.IsFalse(GearSurface.IsWorn(new ItemStack(axe, 1, 1f)));
        Assert.IsFalse(GearSurface.IsWorn(new ItemStack(axe, 1, below + 0.05f)));
        Assert.IsTrue(GearSurface.IsWorn(new ItemStack(axe, 1, below - 0.05f)));
        Assert.IsTrue(GearSurface.IsWorn(new ItemStack(axe, 1, 0f)), "broken");

        ItemDefinition potion = Create<ItemDefinition>("potion");
        Assert.IsFalse(GearSurface.IsWorn(new ItemStack(potion, 1, 0.05f)), "a potion does not wear");
        Assert.IsFalse(GearSurface.IsWorn(ItemStack.Empty));
    }

    [Test]
    public void Show_WornTextureByPropertyBlock_SurvivesWetCopies_AndBackOnceRepaired()
    {
        Texture2D made = Tex("made"), wornDown = Tex("worn");
        (GameObject go, GearSurface surface) = Piece(null, made, wornDown, false);
        var meshRenderer = go.GetComponent<Renderer>();
        var block = new MaterialPropertyBlock();

        surface.Show(false, Color.black);
        Assert.IsFalse(meshRenderer.HasPropertyBlock(), "as made, nothing to show: the renderer stays batched");

        surface.Show(true, Color.black);
        // Rain: CharacterWetness puts a wet copy of the material on (and the dry one back after); the block stays.
        Material dry = meshRenderer.sharedMaterial;
        meshRenderer.sharedMaterial = new Material(dry);
        created.Add(meshRenderer.sharedMaterial);
        meshRenderer.GetPropertyBlock(block);
        Assert.AreEqual(wornDown, block.GetTexture("_BaseMap"));
        Assert.IsTrue(surface.ShowingWorn);

        meshRenderer.sharedMaterial = dry;
        surface.Show(false, Color.black); // repaired
        meshRenderer.GetPropertyBlock(block);
        Assert.AreEqual(made, block.GetTexture("_BaseMap"));
        Assert.AreEqual(dry, meshRenderer.sharedMaterial, "the material itself is never swapped");
    }

    [Test]
    public void Show_WithoutWornTexture_StaysAsMade()
    {
        (GameObject go, GearSurface surface) = Piece(null, Tex("made"), null, false);
        surface.Show(true, Color.black);
        Assert.IsFalse(surface.ShowingWorn);
        Assert.IsFalse(go.GetComponent<Renderer>().HasPropertyBlock());
    }

    [Test]
    public void Show_LightsInscriptionsPerRenderer_OnlyWhenInscribed()
    {
        (GameObject inscribed, GearSurface lit) = Piece(null, Tex("made"), null, true);
        (GameObject plain, GearSurface unlit) = Piece(null, Tex("made"), null, false);
        var red = new Color(2f, 0.2f, 0.2f);

        lit.Show(false, red);
        unlit.Show(false, red);

        var block = new MaterialPropertyBlock();
        inscribed.GetComponent<Renderer>().GetPropertyBlock(block);
        AssertColour(red, block.GetColor("_EmissionColor"));
        Assert.IsFalse(plain.GetComponent<Renderer>().HasPropertyBlock(), "a mesh without inscriptions gets no block");

        lit.Show(false, Color.black);
        inscribed.GetComponent<Renderer>().GetPropertyBlock(block);
        AssertColour(Color.black, block.GetColor("_EmissionColor"), "dark again once the work is gone");
    }

    [Test]
    public void ApplyByLook_TouchesOnlyThatPieceOfTheOutfit()
    {
        GearLookDefinition chest = Create<GearLookDefinition>("chest"), boots = Create<GearLookDefinition>("boots");
        Texture2D made = Tex("made"), wornDown = Tex("worn");
        (GameObject chestMesh, GearSurface chestSurface) = Piece(chest, made, wornDown, false);
        (GameObject bootsMesh, GearSurface bootsSurface) = Piece(boots, made, wornDown, false);

        GearSurface.Apply(new List<GearSurface> { chestSurface, bootsSurface }, chest, true, Color.black);

        Assert.IsTrue(chestSurface.ShowingWorn);
        Assert.IsFalse(bootsSurface.ShowingWorn);
        Assert.IsFalse(bootsMesh.GetComponent<Renderer>().HasPropertyBlock());
    }

    private (GameObject, GearSurface) Piece(GearLookDefinition look, Texture2D made, Texture2D wornDown, bool inscribed)
    {
        var go = new GameObject("piece");
        created.Add(go);
        go.AddComponent<MeshFilter>();
        var material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "gear", mainTexture = made };
        created.Add(material);
        go.AddComponent<MeshRenderer>().sharedMaterial = material;
        var surface = go.AddComponent<GearSurface>();
        surface.EditorSet(look, made, wornDown, inscribed);
        return (go, surface);
    }

    // A colour read back from a property block, to float precision.
    private static void AssertColour(Color expected, Color actual, string message = null)
    {
        Assert.Less(((Vector4)(expected - actual)).magnitude, 1e-4f, $"{message} expected {expected}, was {actual}");
    }

    private Texture2D Tex(string name)
    {
        var texture = new Texture2D(4, 4) { name = name };
        created.Add(texture);
        return texture;
    }

    private T Create<T>(string name) where T : ScriptableObject
    {
        var asset = ScriptableObject.CreateInstance<T>();
        asset.name = name;
        created.Add(asset);
        return asset;
    }
}
