using NUnit.Framework;
using UnityEngine;

public sealed class TreeWindTests
{
    private GameObject zoneObject;

    [TearDown]
    public void TearDown()
    {
        if (zoneObject != null) Object.DestroyImmediate(zoneObject);
    }

    private WindZone CreateZone(float yaw, WindZoneMode mode)
    {
        zoneObject = new GameObject("__TreeWindZone");
        zoneObject.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        var zone = zoneObject.AddComponent<WindZone>();
        zone.mode = mode;
        zone.windMain = 2f;
        zone.windPulseMagnitude = 0.6f;
        return zone;
    }

    [Test]
    public void WithoutWindZone_UsesMossWindSettings()
    {
        var (wind, gusts, tree) = MossWind.Evaluate(90f, 0.05f, 1.2f, 0.3f, null);

        Assert.That(wind.x, Is.EqualTo(1f).Within(1e-4f));
        Assert.That(wind.y, Is.EqualTo(0f).Within(1e-4f));
        Assert.That(wind.z, Is.EqualTo(0.05f).Within(1e-6f));
        Assert.That(wind.w, Is.EqualTo(1.2f));
        Assert.That(gusts, Is.EqualTo(0.3f));
        Assert.That(tree, Is.EqualTo(1f));
    }

    [Test]
    public void DirectionalWindZone_DrivesDirectionStrengthAndGusts()
    {
        WindZone zone = CreateZone(180f, WindZoneMode.Directional);

        var (wind, gusts, tree) = MossWind.Evaluate(90f, 0.05f, 1.2f, 0.3f, zone);

        Assert.That(wind.x, Is.EqualTo(0f).Within(1e-4f));
        Assert.That(wind.y, Is.EqualTo(-1f).Within(1e-4f));
        Assert.That(wind.z, Is.EqualTo(0.1f).Within(1e-6f), "moss displacement scales with Main");
        Assert.That(wind.w, Is.EqualTo(1.2f), "speed stays a Moss Wind setting");
        Assert.That(gusts, Is.EqualTo(0.6f).Within(1e-6f));
        Assert.That(tree, Is.EqualTo(2f));
    }

    [Test]
    public void SphericalWindZone_IsIgnored()
    {
        WindZone zone = CreateZone(180f, WindZoneMode.Spherical);

        var (wind, _, tree) = MossWind.Evaluate(90f, 0.05f, 1.2f, 0.3f, zone);

        Assert.That(wind.x, Is.EqualTo(1f).Within(1e-4f));
        Assert.That(tree, Is.EqualTo(1f));
    }

    [Test]
    public void GltfLeafMaterial_CopiesToClippedTwoSidedWindMaterial()
    {
        Shader gltf = Shader.Find("Shader Graphs/glTF-pbrMetallicRoughness");
        Shader wind = Shader.Find(TreeWindMaterials.ShaderName);
        Assert.That(gltf, Is.Not.Null);
        Assert.That(wind, Is.Not.Null);

        var texture = new Texture2D(4, 4);
        var source = new Material(gltf);
        var target = new Material(wind);
        try
        {
            source.SetTexture("baseColorTexture", texture);
            source.SetColor("baseColorFactor", new Color(0.5f, 0.6f, 0.7f, 1f));
            source.SetFloat("roughnessFactor", 0.6f);
            source.SetFloat("metallicFactor", 0f);
            source.SetFloat("alphaCutoff", 0.4f);
            source.SetFloat("_Cull", 0f);
            source.EnableKeyword("_ALPHATEST_ON");

            TreeWindMaterials.CopyGltf(source, target);

            Assert.That(target.GetTexture("_BaseMap"), Is.SameAs(texture));
            Assert.That(target.GetColor("_BaseColor"), Is.EqualTo(new Color(0.5f, 0.6f, 0.7f, 1f)));
            Assert.That(target.GetFloat("_Roughness"), Is.EqualTo(0.6f).Within(1e-6f));
            Assert.That(target.IsKeywordEnabled("_ALPHATEST_ON"), Is.True);
            Assert.That(target.IsKeywordEnabled("_FAST_LEAF_LIGHTING"), Is.True, "leaf cards light per vertex");
            Assert.That(target.GetFloat("_Cutoff"), Is.EqualTo(0.4f).Within(1e-6f));
            Assert.That(target.GetFloat("_Cull"), Is.EqualTo(0f));
            Assert.That(target.GetFloat("_OcclusionStrength"), Is.EqualTo(0f), "no ORM map, no occlusion");
            Assert.That(target.renderQueue, Is.EqualTo((int)UnityEngine.Rendering.RenderQueue.AlphaTest));
        }
        finally
        {
            Object.DestroyImmediate(source);
            Object.DestroyImmediate(target);
            Object.DestroyImmediate(texture);
        }
    }

    [TestCase("Assets/_Project/Models/Generated/Vegetation/oak/oak_Leaves.glb", ExpectedResult = true)]
    [TestCase("Assets/_Project/Models/Generated/props/crate.glb", ExpectedResult = false)]
    [TestCase("Assets/_Project/Models/Generated/Vegetation/oak/oak_BarkHeight.png", ExpectedResult = false)]
    public bool OnlyVegetationGlbsAreConverted(string path) => TreeWindMaterials.IsTreeGlb(path);

    [Test]
    public void VariantSitsNextToTheGlb()
    {
        Assert.That(TreeWindMaterials.VariantPath("Assets/Trees/oak/oak_Trunk.glb"),
            Is.EqualTo("Assets/Trees/oak/oak_Trunk_Wind.prefab"));
    }

    // Depth priming (2026-11-30, -2 to -3 ms GPU in the woods): the colour pass draws only pixels the depth prepass kept.
    // Without MSAA the colour pass's alpha-to-coverage dithered soft leaf edges in the driver's own pattern, so the maples
    // lost leaves (hard depth cut) or got blots (soft depth cut). Now the colour pass dithers in a fixed pattern and every
    // Tree Wind pass that feeds or follows the prepass cuts the same way (ClipAsDrawn); shadows (not primed) stay hard.
    [Test]
    public void ThePrimedDepthPassesCutLeavesAsTheColourPassDraws()
    {
        var renderer = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.Universal.UniversalRendererData>(
            "Assets/_Project/Settings/Rendering/PC_Renderer.asset");
        Assert.AreEqual(UnityEngine.Rendering.Universal.DepthPrimingMode.Auto, renderer.depthPrimingMode, "the PC renderer primes depth");

        string source = System.IO.File.ReadAllText("Assets/_Project/Shaders/TreeWind.shader");
        foreach (string lightMode in new[] { "DepthOnly", "DepthNormals", "MotionVectors" })
        {
            var pass = System.Text.RegularExpressions.Regex.Match(source,
                $"\"LightMode\"\\s*=\\s*\"{lightMode}\"[\\s\\S]*?#pragma fragment (\\w+)");
            Assert.IsTrue(pass.Success, $"{lightMode} pass and its fragment function");
            string fragment = pass.Groups[1].Value;
            var body = System.Text.RegularExpressions.Regex.Match(source, $"\\b{fragment}\\s*\\([^)]*\\)[^{{]*\\{{([\\s\\S]*?)\\n\\s*\\}}");
            Assert.IsTrue(body.Success, $"{fragment}'s body");
            StringAssert.Contains("ClipAsDrawn(", body.Groups[1].Value, $"{lightMode} ({fragment}) cuts as the colour pass draws");
            StringAssert.DoesNotContain("SampleBase(", body.Groups[1].Value, $"{lightMode} ({fragment}) has no hard cut of its own");
            // Instanced (nearly every tree), the season's leaf fall reads each tree's own matrix only after this.
            StringAssert.Contains("UNITY_SETUP_INSTANCE_ID(", body.Groups[1].Value, $"{lightMode} ({fragment}) cuts the leaves of its own tree");
        }
    }
}
