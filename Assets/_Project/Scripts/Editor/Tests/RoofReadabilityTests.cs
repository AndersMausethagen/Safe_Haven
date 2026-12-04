using System.Linq;
using NUnit.Framework;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Buildings read from the top-down camera by their roofs (the user, 2026-12-04: "many of the buildings we place don't
/// read well from a top down perspective. they're mostly green grass"). Sod roofs used the meadow's own grass, coloured
/// by the ground beneath and lit as if flat, so from above a building was a rectangle of lawn. Now the sod's grass has
/// its own drier colour and is lit as the slope it grows on (its mesh carries the roof's normal in UV2, read by
/// Grass.shader's _BAKED_ROOTS), and the work buildings have the roof of their trade (Tools/Blender/building_kit.py:
/// slab_roof, shingle_roof, board_roof, thatch_roof).
/// </summary>
public sealed class RoofReadabilityTests
{
    private const string Structures = "Assets/_Project/Art/Haven/Structures/";

    // The work buildings that no longer wear sod: the kit model's folder and name.
    private static readonly string[] WorkBuildings = { "Smithy", "Workshop", "Woodcutters Lodge", "Wainwrights Yard", "Stable" };

    [Test]
    public void SodRoofGrass_IsLitAsTheSlopeItGrowsOn()
    {
        string[] paths = AssetDatabase.FindAssets("t:Mesh Roof Grass", new[] { Structures.TrimEnd('/') })
            .Select(AssetDatabase.GUIDToAssetPath).Where(p => p.EndsWith(" Roof Grass.asset")).ToArray();
        Assert.IsNotEmpty(paths, "the dwellings' sod roofs");
        int checkedRoofs = 0;
        foreach (string path in paths)
        {
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh.vertexCount == 0)
            {
                continue; // a roof too small for any grass
            }

            using (Mesh.MeshDataArray data = Mesh.AcquireReadOnlyMeshData(mesh))
            {
                Mesh.MeshData roof = data[0];
                Assert.IsTrue(roof.HasVertexAttribute(VertexAttribute.TexCoord2), path + ": no slope in UV2, so the roof is lit flat");
                var surface = new NativeArray<Vector3>(roof.vertexCount, Allocator.Temp);
                roof.GetUVs(2, surface);
                float up = 0f, across = 0f;
                foreach (Vector3 normal in surface)
                {
                    Assert.AreEqual(1f, normal.magnitude, 0.01f, path + ": a slope normal is a unit vector");
                    up += normal.y;
                    across += Mathf.Abs(normal.z) + Mathf.Abs(normal.x);
                }

                surface.Dispose();
                Assert.Less(up / roof.vertexCount, 0.97f, path + ": the grass is lit as flat ground");
                Assert.Greater(across / roof.vertexCount, 0.25f, path + ": the slopes don't lean either way");
            }

            checkedRoofs++;
        }

        Assert.Greater(checkedRoofs, 0, "no sod roof with grass was found");
    }

    [Test]
    public void SodRoofGrass_IsNotTheMeadowsGrass()
    {
        var roof = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Haven/Kit/Roof Grass.mat");
        var meadow = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Vegetation/Safe Haven/Details/Materials/Short Grass.mat");
        Assert.AreEqual(meadow.shader, roof.shader, "roof grass sways and turns with the seasons like the meadow's");
        Assert.AreNotEqual(meadow.GetColor("_TopColor"), roof.GetColor("_TopColor"), "a roof the meadow's colour vanishes into it from above");
        Assert.Greater(roof.GetFloat("_NormalUp"), 0.5f, "lit mostly by the roof's slope, the sunny side bright and the far side in shade");
        Assert.LessOrEqual(roof.GetFloat("_GroundColor"), meadow.GetFloat("_GroundColor"), "the roof takes no more of the ground's colour than the meadow");
    }

    [Test]
    public void WorkBuildings_HaveRoofsOfTheirTrade_NotSod()
    {
        var turf = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Haven/Kit/Kit Turf.mat");
        foreach (string name in WorkBuildings)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(Structures + name + "/" + name + ".prefab");
            Assert.IsNotNull(model, name);
            Assert.IsFalse(model.GetComponentsInChildren<Transform>(true).Any(t => t.name == "Roof Grass"), name + " still grows sod grass");
            var levels = model.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.name.StartsWith("LOD")).ToArray();
            Assert.AreEqual(3, levels.Length, name + ": LOD0-2");
            foreach (MeshRenderer level in levels)
            {
                Mesh mesh = level.GetComponent<MeshFilter>().sharedMesh;
                Assert.AreEqual(level.sharedMaterials.Length, mesh.subMeshCount, name + " " + level.name + ": a material for every part");
                Assert.IsFalse(level.sharedMaterials.Any(m => m == null), name + " " + level.name + ": a part without a material");
                Assert.IsFalse(level.sharedMaterials.Contains(turf), name + " " + level.name + " still has sod on it");
            }

            if (name == "Stable")
            {
                var thatch = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Art/Haven/Kit/Kit Thatch.mat");
                Assert.IsTrue(levels.All(l => l.sharedMaterials.Contains(thatch)), "the Stable's thatch lost the game's Kit Thatch material");
            }

            LODGroup group = model.GetComponent<LODGroup>();
            Assert.IsTrue(group.GetLODs().All(l => l.renderers.All(r => r != null)), name + ": the LODGroup lists a renderer that is gone");
        }
    }
}
