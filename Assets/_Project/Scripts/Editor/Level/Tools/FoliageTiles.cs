using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// Picture tiles for World Tools › Foliage, as Unreal's Foliage mode shows its foliage types: a grid that wraps to the
/// panel's width (the palettes had been one row of buttons running off the side) and each thing as its picture with its
/// name, so what a palette or biome paints is seen before painting (the user, 12-09: "what does Haven trees actually
/// paint? I don't know before I paint it").
/// </summary>
internal static class FoliageTiles
{
    private static GUIStyle caption;
    private static bool cacheSized;
    private static readonly Color Picked = new Color(0.25f, 0.6f, 1f, 1f);

    /// <summary>A grid of tiles, one per item; returns the item clicked this event, else default.</summary>
    public static T Grid<T>(IReadOnlyList<T> items, Func<T, Object> picture, Func<T, string> name, Func<T, bool> on,
                            Func<T, string> tip = null, float size = 64f, Func<T, bool> picked = null)
    {
        T clicked = default;
        if (items.Count == 0)
        {
            return clicked;
        }

        if (!cacheSized)
        {
            // Unity keeps few previews by default; with more tiles on screen they would push each other out and never settle.
            AssetPreview.SetPreviewTextureCacheSize(512);
            cacheSized = true;
        }

        caption ??= new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.UpperCenter, wordWrap = true, clipping = TextClipping.Clip, fontSize = 9 };
        float width = Mathf.Max(size, EditorGUIUtility.currentViewWidth - 34f);
        int columns = Mathf.Max(1, Mathf.FloorToInt(width / (size + 4f)));
        float tileHeight = size + 24f;
        bool loading = false;
        for (int start = 0; start < items.Count; start += columns)
        {
            Rect row = GUILayoutUtility.GetRect(width, tileHeight + 4f);
            for (int i = start; i < Mathf.Min(items.Count, start + columns); i++)
            {
                T item = items[i];
                var tile = new Rect(row.x + (i - start) * (size + 4f), row.y, size, tileHeight);
                Rect image = new Rect(tile.x + 2f, tile.y + 2f, size - 4f, size - 4f);
                bool isOn = on == null || on(item);
                bool isPicked = picked != null && picked(item);
                if (Event.current.type == EventType.Repaint)
                {
                    EditorGUI.DrawRect(tile, isPicked ? Picked : new Color(0f, 0f, 0f, 0.18f));
                    Texture texture = Picture(picture(item), ref loading);
                    if (texture != null)
                    {
                        Color was = GUI.color;
                        if (!isOn) GUI.color = new Color(1f, 1f, 1f, 0.3f);
                        GUI.DrawTexture(image, texture, ScaleMode.ScaleToFit);
                        GUI.color = was;
                    }

                    caption.normal.textColor = isOn ? EditorStyles.label.normal.textColor : new Color(0.5f, 0.5f, 0.5f);
                    caption.Draw(new Rect(tile.x, tile.y + size, size, 24f), name(item), false, false, false, false);
                    if (!isOn)
                    {
                        GUI.Label(new Rect(tile.x + 2f, tile.y + 2f, size, 14f), "off", EditorStyles.miniBoldLabel);
                    }
                }

                string hint = tip != null ? tip(item) : name(item);
                if (GUI.Button(tile, new GUIContent("", hint), GUIStyle.none))
                {
                    clicked = item;
                }
            }
        }

        if (loading)
        {
            WorldToolsWindow.RepaintOpen(); // previews come in over a few frames
        }

        return clicked;
    }

    /// <summary>A small bold header over a group of tiles.</summary>
    public static void Header(string text)
    {
        EditorGUILayout.Space(2f);
        EditorGUILayout.LabelField(text, EditorStyles.miniBoldLabel);
    }

    /// <summary>A slider over a range that spans many sizes (0.1 to 400): equal steps along it multiply the value.</summary>
    public static float LogSlider(GUIContent label, float value, float min, float max)
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            float log = Mathf.Log10(Mathf.Clamp(value, min, max));
            EditorGUILayout.PrefixLabel(label);
            float moved = GUILayout.HorizontalSlider(log, Mathf.Log10(min), Mathf.Log10(max), GUILayout.ExpandWidth(true));
            float result = Mathf.Abs(moved - log) > 1e-5f ? Mathf.Pow(10f, moved) : value;
            float typed = EditorGUILayout.DelayedFloatField(Round(result), GUILayout.Width(52f));
            if (!Mathf.Approximately(typed, Round(result))) result = typed;
            return Mathf.Clamp(result, min, max);
        }
    }

    private static float Round(float value) => value < 10f ? Mathf.Round(value * 10f) / 10f : Mathf.Round(value);

    private static Texture Picture(Object asset, ref bool loading)
    {
        if (asset == null)
        {
            return null;
        }

        if (asset is TerrainLayer layer)
        {
            return layer.diffuseTexture;
        }

        Texture preview = AssetPreview.GetAssetPreview(asset);
        if (preview != null)
        {
            return preview;
        }

        if (AssetPreview.IsLoadingAssetPreview(asset.GetEntityId()))
        {
            loading = true;
            return AssetPreview.GetMiniThumbnail(asset);
        }

        // Unity gives no preview for some prefabs (the trees, with their LODs): those are pictured here instead.
        return asset is GameObject prefab ? Render(prefab) ?? AssetPreview.GetMiniThumbnail(asset) : AssetPreview.GetMiniThumbnail(asset);
    }

    private static readonly Dictionary<GameObject, Texture2D> Rendered = new Dictionary<GameObject, Texture2D>();
    private static PreviewRenderUtility renderer;

    // The prefab's nearest look (its first LOD), seen from a little above, once per session.
    private static Texture2D Render(GameObject prefab)
    {
        if (Rendered.TryGetValue(prefab, out Texture2D made))
        {
            return made;
        }

        Rendered[prefab] = null; // tried, whatever comes of it
        if (renderer == null)
        {
            renderer = new PreviewRenderUtility();
            AssemblyReloadEvents.beforeAssemblyReload += () =>
            {
                renderer?.Cleanup();
                renderer = null;
                foreach (Texture2D texture in Rendered.Values) if (texture != null) Object.DestroyImmediate(texture);
                Rendered.Clear();
            };
        }

        GameObject copy = renderer.InstantiatePrefabInScene(prefab);
        try
        {
            foreach (LODGroup group in copy.GetComponentsInChildren<LODGroup>())
            {
                LOD[] lods = group.GetLODs();
                var near = new HashSet<Renderer>(lods.Length > 0 ? lods[0].renderers.Where(r => r != null) : Enumerable.Empty<Renderer>());
                for (int i = 1; i < lods.Length; i++)
                {
                    foreach (Renderer far in lods[i].renderers) if (far != null && !near.Contains(far)) far.enabled = false; // a part LOD0 shares stays
                }
            }

            Renderer[] shown = copy.GetComponentsInChildren<Renderer>().Where(r => r.enabled && (r is MeshRenderer || r is SkinnedMeshRenderer)).ToArray();
            if (shown.Length == 0)
            {
                return null;
            }

            Bounds bounds = shown[0].bounds;
            foreach (Renderer each in shown) bounds.Encapsulate(each.bounds);
            Camera camera = renderer.camera;
            camera.fieldOfView = 30f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.2f, 0.2f, 0.2f, 1f);
            Vector3 view = new Vector3(0.55f, -0.35f, 1f).normalized;
            float distance = bounds.extents.magnitude / Mathf.Sin(15f * Mathf.Deg2Rad);
            camera.transform.SetPositionAndRotation(bounds.center - view * distance, Quaternion.LookRotation(view));
            camera.nearClipPlane = distance * 0.05f;
            camera.farClipPlane = distance * 3f;
            renderer.lights[0].intensity = 1.3f;
            renderer.lights[0].transform.rotation = Quaternion.Euler(40f, 40f, 0f);
            renderer.lights[1].intensity = 0.7f;
            renderer.ambientColor = new Color(0.35f, 0.35f, 0.35f);
            renderer.BeginStaticPreview(new Rect(0f, 0f, 128f, 128f));
            renderer.Render(true);
            made = renderer.EndStaticPreview();
            made.hideFlags = HideFlags.HideAndDontSave;
            return Rendered[prefab] = made;
        }
        finally
        {
            Object.DestroyImmediate(copy);
        }
    }
}
