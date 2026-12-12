using System;
using UnityEngine;

/// <summary>Per-terrain runtime quality overrides; authored material assets remain unchanged.</summary>
[ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(Terrain))]
public sealed class TerrainSurface : MonoBehaviour
{
    public enum DetailQuality { Off, Low, Balanced, Ultra }

    [SerializeField] private TerrainSurfaceProfile profile;
    [Tooltip("The height maps this terrain shares with the other tiles of its world. Empty: it has an array of its own. Enable or Refresh " +
             "Displacement after changing it.")]
    [SerializeField] private TerrainReliefSet relief;
    [SerializeField] private DetailQuality quality = DetailQuality.Ultra;
    [Tooltip("Draw every painted layer in one pass (up to 14) instead of four to a pass. Each pass is tessellated again, so " +
             "ground painted across three passes cost three times as much; the picture is the same.")]
    [SerializeField] private bool singlePass = true;
    private Terrain terrain;
    // Each painted slot's settings for the one-pass mix (six rows of 14), and each layer's relief settings (three rows of
    // 16, copied from the material's baked Displacement Layers texture): both go to the shader as numbers, which cost none
    // of the 64 textures a shader may read.
    private readonly Vector4[] layerData = new Vector4[MaxSinglePassLayers * 6];
    private readonly Vector4[] displacementData = new Vector4[DisplacementLayers * 3];
    private Texture2D warnedUnreadable;
    private const int DisplacementLayers = 16; // the width of TerrainDisplacementEditor's layer texture
    internal const int MaxLayers = DisplacementLayers; // ground layers a terrain may hold: a 17th gets no relief and a fifth control map
    private int boundLayers = -1;
    private bool[] unslotted; // layers the one-pass mix gave no slot (they had no paint), null when every layer is drawn
    internal const int MaxSinglePassLayers = 14; // WORLD_SLOTS in WorldTerrainAllLayers.hlsl
    internal const string AllLayersKeyword = "_WORLD_ALL_LAYERS";
    private const string WorldShader = "Safe Haven/Terrain (World)";
    private MaterialPropertyBlock block;
    private Vector3 previousBounds;
    private bool ownsBounds;

    public TerrainSurfaceProfile Profile { get => profile; set => profile = value; }
    public TerrainReliefSet Relief { get => relief; set => relief = value; }
    public DetailQuality Quality => quality;

    public void SetQuality(DetailQuality value)
    {
        if (!Enum.IsDefined(typeof(DetailQuality), value))
            throw new ArgumentOutOfRangeException(nameof(value));
        quality = value;
        Apply();
    }

    /// <summary>x relief on, y subdivision (the cap is multiplied by it, the screen pixel target divided), z relief range,
    /// w height-based normals. Balanced draws triangles about 1.5 times as large as Ultra's, over three quarters of the range.</summary>
    public static Vector4 QualityParameters(DetailQuality value)
    {
        switch (value)
        {
            case DetailQuality.Off: return new Vector4(0, 1, 0, 0);
            case DetailQuality.Low: return new Vector4(1, 0.35f, 0.45f, 0);
            case DetailQuality.Balanced: return new Vector4(1, 0.65f, 0.75f, 1);
            case DetailQuality.Ultra: return Vector4.one;
            default: throw new ArgumentOutOfRangeException(nameof(value));
        }
    }

    private void OnEnable()
    {
        terrain = GetComponent<Terrain>();
        previousBounds = terrain.patchBoundsMultiplier;
        ownsBounds = true;
        TerrainCallbacks.textureChanged += OnTextureChanged;
        Apply();
    }

    private void OnDisable()
    {
        TerrainCallbacks.textureChanged -= OnTextureChanged;
        if (terrain == null) return;
        block ??= new MaterialPropertyBlock();
        terrain.GetSplatMaterialPropertyBlock(block);
        block.SetVector("_TerrainDetailQuality", Vector4.one);
        block.SetFloat("_WorldAllLayers", 0f); // back to four layers a pass, which needs nothing bound here
        terrain.SetSplatMaterialPropertyBlock(block);
        if (ownsBounds) terrain.patchBoundsMultiplier = previousBounds;
        ownsBounds = false;
    }

    // Apply can resize the terrain's patch bounds, which Unity forbids inside OnValidate ("SendMessage cannot be called
    // during ... OnValidate"): it waits for the Editor's next tick.
    private void OnValidate()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.delayCall += () =>
        {
            if (this != null && isActiveAndEnabled) Apply();
        };
#endif
    }

    private void OnTextureChanged(Terrain changed, string textureName, RectInt region, bool synched)
    {
        // A brush stroke paints into the same control textures; only a new set of them (a layer added past 4, 8, 12)
        // needs re-binding. Re-applying on every stroke made the terrain reload while painting.
        if (changed != terrain || !synched || block == null) return;
        if (terrain.terrainData.terrainLayers.Length != boundLayers)
        {
            Apply();
            return;
        }

        Texture2D[] controls = terrain.terrainData.alphamapTextures;
        for (int i = 0; i < 4; i++)
        {
            Texture bound = block.GetTexture("_DisplacementControl" + i);
            Texture wanted = i < controls.Length ? controls[i] : Texture2D.blackTexture;
            if (bound != wanted)
            {
                Apply();
                return;
            }
        }

        // A layer with no paint had no slot, so its first stroke drew black (the user's "mossy ground is just black").
        if (textureName == TerrainData.AlphamapTextureName && PaintsUnslotted(controls, region))
        {
            Apply();
        }
    }

    // Whether the stroke's rectangle (alphamap cells) holds weight of a layer the one-pass mix has no slot for.
    private bool PaintsUnslotted(Texture2D[] controls, RectInt region)
    {
        if (unslotted == null) return false;
        // One read per control map, testing every unslotted channel in it.
        for (int map = 0; map < controls.Length; map++)
        {
            bool any = false;
            var channels = new bool[4];
            for (int c = 0; c < 4; c++)
            {
                int layer = map * 4 + c;
                channels[c] = layer < unslotted.Length && unslotted[layer];
                any |= channels[c];
            }

            if (!any) continue;
            Texture2D control = controls[map];
            int x0 = Mathf.Max(0, region.xMin), y0 = Mathf.Max(0, region.yMin);
            int x1 = Mathf.Min(control.width, region.xMax), y1 = Mathf.Min(control.height, region.yMax);
            if (x1 <= x0 || y1 <= y0) continue;
            foreach (Color pixel in control.GetPixels(x0, y0, x1 - x0, y1 - y0))
            {
                if (channels[0] && pixel.r > 0f || channels[1] && pixel.g > 0f || channels[2] && pixel.b > 0f || channels[3] && pixel.a > 0f)
                    return true;
            }
        }

        return false;
    }

    // Every painted layer's own textures and settings for the one-pass mix (WorldTerrainAllLayers.hlsl): nothing copied or
    // resampled. A shader may read 64 textures, so only painted layers take a slot (three textures each, 14 at most); a
    // terrain painting more keeps four layers a pass. The keyword lives on the terrain's material, set here in the editor.
    private void BindAllLayers(TerrainData data)
    {
        TerrainLayer[] layers = data.terrainLayers;
        boundLayers = layers.Length;
        Material material = terrain.materialTemplate;
        bool world = material != null && material.shader != null && material.shader.name == WorldShader;
        var slots = new System.Collections.Generic.List<int>();
        if (singlePass && world && layers.Length > 4)
        {
            bool[] painted = PaintedLayers(data);
            for (int i = 0; i < layers.Length; i++)
            {
                if (painted[i] && layers[i] != null) slots.Add(i);
            }
        }

        bool all = slots.Count > 0 && slots.Count <= MaxSinglePassLayers;
        if (singlePass && world && slots.Count > MaxSinglePassLayers)
            Debug.LogWarning($"{name}: {slots.Count} painted layers, more than the {MaxSinglePassLayers} one pass can read; drawn four to a pass.", this);
#if UNITY_EDITOR
        if (world && !Application.isPlaying && material.IsKeywordEnabled(AllLayersKeyword) != all)
        {
            if (all) material.EnableKeyword(AllLayersKeyword);
            else material.DisableKeyword(AllLayersKeyword);
            UnityEditor.EditorUtility.SetDirty(material);
        }
#endif
        // The keyword decides the first pass; the add passes follow it, so they are never culled while it is off.
        all &= world && material.IsKeywordEnabled(AllLayersKeyword);
        block.SetFloat("_WorldAllLayers", all ? 1f : 0f);
        unslotted = null;
        if (!all) return;

        unslotted = new bool[layers.Length];
        for (int i = 0; i < layers.Length; i++) unslotted[i] = layers[i] != null && !slots.Contains(i); // a missing layer draws nothing either way

        Texture2D[] controls = data.alphamapTextures;
        block.SetFloat("_WorldSlotCount", slots.Count);
        block.SetTexture("_WorldControl4", controls.Length > 4 ? controls[4] : Texture2D.blackTexture);
        System.Array.Clear(layerData, 0, layerData.Length);
        for (int slot = 0; slot < slots.Count; slot++)
        {
            int index = slots[slot];
            TerrainLayer layer = layers[index];
            Vector2 tile = new Vector2(Mathf.Max(layer.tileSize.x, 0.001f), Mathf.Max(layer.tileSize.y, 0.001f));
            // As Unity sets a pass's _SplatN_ST, remaps and constants for a layer.
            layerData[0 * MaxSinglePassLayers + slot] = (Vector4)new Color(data.size.x / tile.x, data.size.z / tile.y, layer.tileOffset.x / tile.x, layer.tileOffset.y / tile.y);
            layerData[1 * MaxSinglePassLayers + slot] = (Vector4)layer.diffuseRemapMax;
            layerData[2 * MaxSinglePassLayers + slot] = (Vector4)layer.maskMapRemapMax - layer.maskMapRemapMin;
            layerData[3 * MaxSinglePassLayers + slot] = (Vector4)layer.maskMapRemapMin;
            layerData[4 * MaxSinglePassLayers + slot] = (Vector4)new Color(layer.normalScale, layer.smoothness, layer.metallic, (float)layer.smoothnessSource);
            layerData[5 * MaxSinglePassLayers + slot] = (Vector4)new Color(layer.maskMapTexture != null ? 1f : 0f, index, 0f, 0f);
            block.SetTexture("_WorldAlbedo" + slot, layer.diffuseTexture != null ? layer.diffuseTexture : Texture2D.whiteTexture);
            block.SetTexture("_WorldNormal" + slot, layer.normalMapTexture != null ? layer.normalMapTexture : Texture2D.normalTexture);
            block.SetTexture("_WorldMask" + slot, layer.maskMapTexture != null ? layer.maskMapTexture : Texture2D.grayTexture);
        }

        block.SetVectorArray("_WorldLayerData", layerData);
    }

    // Which layers have any weight anywhere, read from the control maps themselves.
    internal static bool[] PaintedLayers(TerrainData data)
    {
        var painted = new bool[data.terrainLayers.Length];
        Texture2D[] controls = data.alphamapTextures;
        for (int map = 0; map < controls.Length; map++)
        {
            Color32[] pixels = controls[map].GetPixels32();
            for (int channel = 0; channel < 4; channel++)
            {
                int layer = map * 4 + channel;
                if (layer >= painted.Length) break;
                for (int i = 0; i < pixels.Length && !painted[layer]; i++)
                {
                    Color32 p = pixels[i];
                    byte v = channel == 0 ? p.r : channel == 1 ? p.g : channel == 2 ? p.b : p.a;
                    if (v > 0) painted[layer] = true;
                }
            }
        }

        return painted;
    }

    // The material's baked relief settings (a small readable texture) read into numbers for the shader.
    private void BindDisplacementData()
    {
        Material material = terrain.materialTemplate;
        Texture2D source = material != null && material.HasProperty("_DisplacementLayers") ? material.GetTexture("_DisplacementLayers") as Texture2D : null;
        // Read on every Apply (48 pixels): a rebake writes new numbers into the same texture.
        {
            DisplacementData(source, displacementData);
            if (source != null && !source.isReadable && warnedUnreadable != source)
            {
                warnedUnreadable = source;
                Debug.LogWarning($"{name}: the terrain material's Displacement Layers texture isn't readable; the relief has no settings.", this);
            }
        }

        block.SetVectorArray("_DisplacementLayerData", displacementData);
    }

    /// <summary>The relief settings baked into a Displacement Layers texture (16 x 3, readable), as the shader's
    /// _DisplacementLayerData numbers. Zeros where there is none.</summary>
    public static Vector4[] DisplacementData(Texture2D source, Vector4[] into = null)
    {
        into ??= new Vector4[DisplacementLayers * 3];
        System.Array.Clear(into, 0, into.Length);
        if (source == null || !source.isReadable) return into;
        for (int row = 0; row < 3 && row < source.height; row++)
        {
            for (int layer = 0; layer < DisplacementLayers && layer < source.width; layer++)
            {
                into[row * DisplacementLayers + layer] = source.GetPixel(layer, row);
            }
        }

        return into;
    }

    public void Apply()
    {
        if (terrain == null) terrain = GetComponent<Terrain>();
        if (terrain.terrainData == null) return;
        block ??= new MaterialPropertyBlock();
        terrain.GetSplatMaterialPropertyBlock(block);
        block.SetVector("_TerrainDetailQuality", QualityParameters(quality));
        Vector3 size = terrain.terrainData.size;
        float sampleStep = 0.01f;
        if (terrain.materialTemplate != null && terrain.materialTemplate.HasProperty("_DisplacementTerrainSize"))
            sampleStep = Mathf.Max(0.001f, terrain.materialTemplate.GetVector("_DisplacementTerrainSize").z);
        block.SetVector("_DisplacementTerrainSize", new Vector4(size.x, size.z, sampleStep, 0));
        Texture2D[] controls = terrain.terrainData.alphamapTextures;
        for (int i = 0; i < 4; i++)
            block.SetTexture("_DisplacementControl" + i, i < controls.Length ? controls[i] : Texture2D.blackTexture);
        BindDisplacementData();
        BindAllLayers(terrain.terrainData);
        terrain.SetSplatMaterialPropertyBlock(block);
        if (terrain.materialTemplate != null && terrain.materialTemplate.HasProperty("_DisplacementStrength"))
        {
            Vector3 bounds = terrain.patchBoundsMultiplier;
            float detailHeight = terrain.materialTemplate.GetFloat("_DisplacementStrength");
            if (profile != null && profile.footprints) detailHeight += profile.footprintDepth;
            bounds.y = Mathf.Max(bounds.y, 1 + detailHeight * 4);
            if (bounds != terrain.patchBoundsMultiplier) terrain.patchBoundsMultiplier = bounds; // setting it rebuilds the terrain
        }
    }
}
