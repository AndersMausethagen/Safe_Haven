using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Measures the bark of every choppable tree model (prefabs with ChoppableTree, and the trees painted on terrains) into
/// Resources/TrunkProfiles.asset, so the chop's notch lies on the bark (the user, 2026-12-08: "the notch doesn't always match the 3D
/// model and instead hovers a bit outside it"). The meshes can't be read while playing, so this runs in the Editor; rerun it when tree
/// models change. Per mesh: rows up the lower third of the model, each with the trunk's centre (the median of the bark's vertices there)
/// and its radius in 16 directions (the 75th percentile of each direction's distances, so a low branch doesn't push the bark out).
/// unity command script run --file AgentScripts/BuildTrunkProfiles.cs --entry BuildTrunkProfiles.All
/// </summary>
public static class BuildTrunkProfiles
{
    private const string Asset = "Assets/_Project/Resources/TrunkProfiles.asset";
    private const int Rows = 14;
    private const float LowerShare = 0.35f;

    public static string All()
    {
        var meshes = new Dictionary<Mesh, Material[]>();
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/_Project" }))
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
            if (prefab != null && prefab.GetComponent<ChoppableTree>() != null)
            {
                Collect(prefab, meshes);
            }
        }

        foreach (string guid in AssetDatabase.FindAssets("t:TerrainData"))
        {
            var data = AssetDatabase.LoadAssetAtPath<TerrainData>(AssetDatabase.GUIDToAssetPath(guid));
            foreach (TreePrototype prototype in data != null ? data.treePrototypes : new TreePrototype[0])
            {
                if (prototype.prefab != null)
                {
                    Collect(prototype.prefab, meshes);
                }
            }
        }

        var made = new List<TrunkProfiles.Profile>();
        foreach (KeyValuePair<Mesh, Material[]> pair in meshes)
        {
            TrunkProfiles.Profile profile = Measure(pair.Key, pair.Value);
            if (profile != null)
            {
                made.Add(profile);
            }
        }

        var asset = AssetDatabase.LoadAssetAtPath<TrunkProfiles>(Asset);
        if (asset == null)
        {
            asset = ScriptableObject.CreateInstance<TrunkProfiles>();
            AssetDatabase.CreateAsset(asset, Asset);
        }

        asset.Set(made);
        EditorUtility.SetDirty(asset);
        AssetDatabase.SaveAssetIfDirty(asset);
        return $"{made.Count} trunk profiles from {meshes.Count} tree meshes.";
    }

    private static void Collect(GameObject model, Dictionary<Mesh, Material[]> meshes)
    {
        foreach (MeshRenderer renderer in model.GetComponentsInChildren<MeshRenderer>(true))
        {
            Mesh mesh = renderer.TryGetComponent(out MeshFilter filter) ? filter.sharedMesh : null;
            // Rows are measured along the mesh's own +Y: a mesh laid on its side in the model (Z-up imports turned on their transform)
            // would measure across the trunk, so it is left to the capsule's guess.
            Vector3 up = (model.transform.worldToLocalMatrix * renderer.transform.localToWorldMatrix).MultiplyVector(Vector3.up).normalized;
            if (Vector3.Dot(up, Vector3.up) < 0.98f)
            {
                continue;
            }

            if (mesh != null && !meshes.ContainsKey(mesh))
            {
                meshes[mesh] = renderer.sharedMaterials;
            }
        }
    }

    private static TrunkProfiles.Profile Measure(Mesh mesh, Material[] materials)
    {
        TreeChoppingSettings rules = TreeChoppingSettings.Current;
        var bark = new List<Vector3>();
        using (Mesh.MeshDataArray all = Mesh.AcquireReadOnlyMeshData(mesh))
        {
            Mesh.MeshData data = all[0];
            var vertices = new Vector3[data.vertexCount];
            using (var buffer = new Unity.Collections.NativeArray<Vector3>(data.vertexCount, Unity.Collections.Allocator.Temp))
            {
                data.GetVertices(buffer);
                buffer.CopyTo(vertices);
            }

            var taken = new HashSet<int>();
            for (int sub = 0; sub < data.subMeshCount; sub++)
            {
                Material material = sub < materials.Length ? materials[sub] : null;
                if (material == null || rules.IsFoliage(material.name))
                {
                    continue;
                }

                var indices = new List<int>();
                using (var buffer = new Unity.Collections.NativeArray<int>(data.GetSubMesh(sub).indexCount, Unity.Collections.Allocator.Temp))
                {
                    data.GetIndices(buffer, sub);
                    indices.AddRange(buffer);
                }

                foreach (int index in indices)
                {
                    if (taken.Add(index))
                    {
                        bark.Add(vertices[index]);
                    }
                }
            }
        }

        if (bark.Count < 30)
        {
            return null;
        }

        float bottom = bark.Min(v => v.y), top = bark.Max(v => v.y);
        float span = (top - bottom) * LowerShare;
        float step = span / (Rows - 1);
        var profile = new TrunkProfiles.Profile
        {
            mesh = mesh, start = bottom, step = step,
            centres = new Vector2[Rows], radii = new float[Rows * TrunkProfiles.Directions],
        };

        for (int row = 0; row < Rows; row++)
        {
            float height = bottom + row * step;
            List<Vector3> band = bark.Where(v => Mathf.Abs(v.y - height) <= step * 0.75f).ToList();
            if (band.Count < 8)
            {
                band = bark.OrderBy(v => Mathf.Abs(v.y - height)).Take(24).ToList();
            }

            var centre = new Vector2(Median(band.Select(v => v.x)), Median(band.Select(v => v.z)));
            profile.centres[row] = centre;
            var bySector = new List<float>[TrunkProfiles.Directions];
            for (int d = 0; d < bySector.Length; d++)
            {
                bySector[d] = new List<float>();
            }

            foreach (Vector3 v in band)
            {
                var offset = new Vector2(v.x - centre.x, v.z - centre.y);
                float angle = Mathf.Repeat(Mathf.Atan2(offset.y, offset.x) * Mathf.Rad2Deg, 360f);
                bySector[Mathf.RoundToInt(angle / (360f / TrunkProfiles.Directions)) % TrunkProfiles.Directions].Add(offset.magnitude);
            }

            float all = Percentile(band.Select(v => new Vector2(v.x - centre.x, v.z - centre.y).magnitude).ToList(), 0.75f);
            for (int d = 0; d < TrunkProfiles.Directions; d++)
            {
                profile.radii[row * TrunkProfiles.Directions + d] = bySector[d].Count >= 2 ? Percentile(bySector[d], 0.75f) : all;
            }
        }

        return profile;
    }

    private static float Median(IEnumerable<float> values) => Percentile(values.ToList(), 0.5f);

    private static float Percentile(List<float> values, float share)
    {
        if (values.Count == 0)
        {
            return 0f;
        }

        values.Sort();
        return values[Mathf.Clamp(Mathf.RoundToInt((values.Count - 1) * share), 0, values.Count - 1)];
    }
}
