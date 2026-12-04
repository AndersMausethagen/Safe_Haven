// Prologue backdrop (world review 2026-12-04, designer P1 "the west void"): the meadow terrain simply ended in grey void about 38 m
// west of the morning camp, and past the escarpments north and south. Adds three backdrop terrains round the meadow and the forest
// (West: x -560..-400, z -180..180; North: x -400..100, z 100..180; South: x -400..100, z -180..-100), each stitched to the edge it
// meets (heights sampled from the meadow or forest terrain there), rising away in forested hills: a rocky rim close to the edge, a
// dense spruce, birch and cedar forest (terrain trees, cheap), forest floor and grass paint, grass at the edge. They copy the
// meadow terrain's look (material, layers, surface); the World Builder adopts them as seam neighbours (a WorldTerrain is added on
// the next build) so features at the edge carry on across. Idempotent: deletes and remakes its own objects and TerrainData assets.
const string folder = "Assets/_Project/Data/Prologue/Vegetation";
var meadow = UnityEngine.GameObject.Find("Meadow Terrain").GetComponent<UnityEngine.Terrain>();
var forest = UnityEngine.GameObject.Find("Raid Terrain").GetComponent<UnityEngine.Terrain>();
var parent = meadow.transform.parent;
var old = parent.Find("Prologue Backdrop");
if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);
var root = new UnityEngine.GameObject("Prologue Backdrop");
root.transform.SetParent(parent, false);
UnityEditor.Undo.RegisterCreatedObjectUndo(root, "Prologue backdrop");
// Outside the walls: left out of the NavMesh bake (the backdrop lies under 04 World/NavMesh with the meadow).
root.AddComponent<Unity.AI.Navigation.NavMeshModifier>().ignoreFromBuild = true;

float EdgeHeight(float x, float z)
{
    // The ground at the playable edge nearest (x, z): the meadow or the forest, whichever covers it, clamped inside.
    float cx = UnityEngine.Mathf.Clamp(x, -399.9f, 99.9f), cz = UnityEngine.Mathf.Clamp(z, -99.9f, 99.9f);
    var t = cx < -100f ? meadow : forest;
    return t.SampleHeight(new UnityEngine.Vector3(cx, 0, cz)) + t.transform.position.y;
}
float Fbm(float x, float z, int oct)
{
    float s = 0, amp = 0.5f, f = 1f, norm = 0;
    for (int o = 0; o < oct; o++) { s += amp * UnityEngine.Mathf.PerlinNoise(x * f + 11.3f * o + 50f, z * f - 7.9f * o + 50f); norm += amp; amp *= 0.5f; f *= 2.1f; }
    return s / norm;
}
// Metres outside the playable area (meadow x -400..-100 and forest x -100..100, z -100..100).
float Out(float x, float z)
{
    float dx = UnityEngine.Mathf.Max(-400f - x, 0f, x - 100f), dz = UnityEngine.Mathf.Max(-100f - z, 0f, z - 100f);
    return UnityEngine.Mathf.Sqrt(dx * dx + dz * dz);
}
// The road leaves the meadow north-west at (-398, 67): a notch in the rim lets it run on out of sight ("the way we came").
var roadEnd = new UnityEngine.Vector2(-398f, 67f);
var roadDir = new UnityEngine.Vector2(-0.67f, 0.74f).normalized;
float RoadOut(float x, float z)
{
    var p = new UnityEngine.Vector2(x, z) - roadEnd;
    float along = UnityEngine.Vector2.Dot(p, roadDir);
    if (along < -2f) return 1e9f;
    // The track wanders a little as it climbs away.
    float side = UnityEngine.Vector2.Dot(p, new UnityEngine.Vector2(-roadDir.y, roadDir.x)) - UnityEngine.Mathf.Sin(along / 18f) * 3f * UnityEngine.Mathf.InverseLerp(0f, 20f, along);
    return UnityEngine.Mathf.Abs(side);
}
float Notch(float x, float z) => UnityEngine.Mathf.SmoothStep(0f, 1f, UnityEngine.Mathf.InverseLerp(4f, 13f, RoadOut(x, z)));
float Height(float x, float z)
{
    // The rim's foot wanders in and out (up to 6 m) so it never runs as a ruled line.
    float d = UnityEngine.Mathf.Max(0f, Out(x, z) - Fbm(x / 22f + 9f, z / 22f - 4f, 2) * 6f);
    float baseH = EdgeHeight(x, z);
    // A rim close to the edge (steep enough to read as rock), then hills climbing into the distance, ridged here and there.
    float rim = 9f * UnityEngine.Mathf.SmoothStep(0f, 1f, UnityEngine.Mathf.InverseLerp(1.5f, 8f, d)) * UnityEngine.Mathf.Lerp(0.6f, 1.3f, Fbm(x / 40f, z / 40f, 2));
    float hills = 30f * UnityEngine.Mathf.SmoothStep(0f, 1f, UnityEngine.Mathf.InverseLerp(10f, 120f, d)) * UnityEngine.Mathf.Lerp(0.45f, 1.2f, Fbm(x / 90f, z / 90f, 3));
    float ridge = 1f - UnityEngine.Mathf.Abs(Fbm(x / 26f + 3f, z / 26f - 1f, 3) * 2f - 1f);
    float detail = (ridge * ridge - 0.4f) * 4f * UnityEngine.Mathf.InverseLerp(4f, 30f, d) + (Fbm(x / 7f, z / 7f, 2) - 0.5f) * 1.2f * UnityEngine.Mathf.InverseLerp(1f, 8f, d);
    float notch = Notch(x, z);
    // In the notch the ground climbs gently along the track instead of standing up as a rim.
    float along = UnityEngine.Mathf.Max(0f, UnityEngine.Vector2.Dot(new UnityEngine.Vector2(x, z) - roadEnd, roadDir));
    return baseH + (rim + detail) * notch + hills * UnityEngine.Mathf.Lerp(0.35f, 1f, notch) + (1f - notch) * along * 0.08f;
}

var protoPaths = new[] { "Prefabs/Environment/World/Norway Spruce A", "Prefabs/Environment/World/Norway Spruce B", "Prefabs/Environment/World/Norway Spruce C",
    "Art/Vegetation/Birch/Birch A", "Art/Vegetation/Birch/Birch B", "Art/Vegetation/Misty Woods/Trees/Cedar A", "Art/Vegetation/Misty Woods/Trees/Cedar Tall A" };
var protos = new UnityEngine.TreePrototype[protoPaths.Length];
for (int i = 0; i < protoPaths.Length; i++) protos[i] = new UnityEngine.TreePrototype { prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>("Assets/_Project/" + protoPaths[i] + ".prefab") };
var md = meadow.terrainData;
int L(string n) { for (int i = 0; i < md.terrainLayers.Length; i++) if (md.terrainLayers[i].name == n) return i; return -1; }
int grassL = L("Meadow Grass"), havenL = L("Haven Meadow"), mossL = L("Haven Lush Moss"), rockL = L("Cliff Rock"), needleL = L("Pine Needle Floor"), floorL = L("Mossy Forest Floor");
int trackL = L("Prologue Cart Track");
int shortD = -1, tallD = -1;
for (int i = 0; i < md.detailPrototypes.Length; i++) { var p = md.detailPrototypes[i].prototype; if (p == null) continue; if (p.name == "Short Grass") shortD = i; if (p.name == "Tall Grass") tallD = i; }

var sb = new System.Text.StringBuilder();
var tiles = new (string name, float x0, float z0, float sx, float sz)[] {
    ("West", -560f, -180f, 160f, 360f), ("North", -400f, 100f, 500f, 80f), ("South", -400f, -180f, 500f, 80f) };
var made = new System.Collections.Generic.List<UnityEngine.Terrain>();
foreach (var tile in tiles)
{
    string path = folder + "/Prologue Backdrop " + tile.name + ".asset";
    UnityEditor.AssetDatabase.DeleteAsset(path);
    var data = new UnityEngine.TerrainData();
    data.heightmapResolution = 257;
    data.alphamapResolution = 256;
    data.SetDetailResolution(256, 32);
    float top = 0f, bottom = 1e9f;
    int res = data.heightmapResolution;
    var raw = new float[res, res];
    for (int zi = 0; zi < res; zi++) for (int xi = 0; xi < res; xi++)
    {
        float x = tile.x0 + xi / (float)(res - 1) * tile.sx, z = tile.z0 + zi / (float)(res - 1) * tile.sz;
        float hh = Height(x, z); raw[zi, xi] = hh; top = UnityEngine.Mathf.Max(top, hh); bottom = UnityEngine.Mathf.Min(bottom, hh);
    }
    float y0 = UnityEngine.Mathf.Floor(bottom - 2f), span = UnityEngine.Mathf.Ceil(top - y0 + 2f);
    data.size = new UnityEngine.Vector3(tile.sx, span, tile.sz);
    var hm = new float[res, res];
    for (int zi = 0; zi < res; zi++) for (int xi = 0; xi < res; xi++) hm[zi, xi] = (raw[zi, xi] - y0) / span;
    data.SetHeights(0, 0, hm);
    data.terrainLayers = md.terrainLayers;
    data.detailPrototypes = md.detailPrototypes;
    data.treePrototypes = protos;
    UnityEditor.AssetDatabase.CreateAsset(data, path);

    // Paint: grass at the foot, rock on the rim's steeps, forest floor (needles and moss) under the woods, lush moss in hollows.
    int ar = data.alphamapResolution, layers = data.terrainLayers.Length;
    var a = new float[ar, ar, layers];
    for (int zi = 0; zi < ar; zi++) for (int xi = 0; xi < ar; xi++)
    {
        float u = (xi + 0.5f) / ar, v = (zi + 0.5f) / ar;
        float x = tile.x0 + u * tile.sx, z = tile.z0 + v * tile.sz;
        float d = Out(x, z);
        float steep = data.GetSteepness(u, v);
        float rock = UnityEngine.Mathf.SmoothStep(0f, 1f, UnityEngine.Mathf.InverseLerp(30f, 42f, steep + (Fbm(x / 6f, z / 6f, 2) - 0.5f) * 10f));
        float woods = UnityEngine.Mathf.SmoothStep(0f, 1f, UnityEngine.Mathf.InverseLerp(6f, 22f, d + (Fbm(x / 15f, z / 15f, 2) - 0.5f) * 14f));
        float n = Fbm(x / 20f, z / 20f, 2);
        float w0 = (1 - rock) * (1 - woods);
        // The meadow's own grass at the foot (it meets the meadow there), lush moss and some needles under the woods.
        a[zi, xi, d < 10f || n > 0.45f ? grassL : havenL] += w0;
        a[zi, xi, mossL] += (1 - rock) * woods * (n > 0.6f ? 0.5f : 0.75f);
        a[zi, xi, n > 0.6f ? needleL : floorL] += (1 - rock) * woods * (n > 0.6f ? 0.5f : 0.25f);
        a[zi, xi, rockL] += rock;
        // At the foot, the meadow's own paint at the nearest edge point, so no seam shows where the terrains meet.
        float foot = 1f - UnityEngine.Mathf.InverseLerp(3f, 12f, d);
        if (foot > 0f && x < -100f)
        {
            float cx = UnityEngine.Mathf.Clamp(x, -399.5f, -100.5f), cz = UnityEngine.Mathf.Clamp(z, -99.5f, 99.5f);
            int mx = UnityEngine.Mathf.Clamp((int)((cx + 400f) / 300f * md.alphamapWidth), 0, md.alphamapWidth - 1);
            int mz = UnityEngine.Mathf.Clamp((int)((cz + 100f) / 200f * md.alphamapHeight), 0, md.alphamapHeight - 1);
            var edgePaint = md.GetAlphamaps(mx, mz, 1, 1);
            for (int l = 0; l < layers; l++) a[zi, xi, l] = UnityEngine.Mathf.Lerp(a[zi, xi, l], edgePaint[0, 0, l], foot * (1f - rock));
        }
        // The track in the notch.
        float onTrack = 1f - UnityEngine.Mathf.SmoothStep(0f, 1f, UnityEngine.Mathf.InverseLerp(1.2f, 2.6f, RoadOut(x, z) + (Fbm(x / 3f, z / 3f, 1) - 0.5f) * 1.2f));
        if (onTrack > 0f && trackL >= 0) { for (int l = 0; l < layers; l++) a[zi, xi, l] *= 1f - onTrack; a[zi, xi, trackL] += onTrack; }
    }
    data.SetAlphamaps(0, 0, a);

    // Grass along the foot of the rim, where the meadow meets it.
    int dr = data.detailResolution;
    var shortCells = new int[dr, dr]; var tallCells = new int[dr, dr];
    for (int zi = 0; zi < dr; zi++) for (int xi = 0; xi < dr; xi++)
    {
        float u = (xi + 0.5f) / dr, v = (zi + 0.5f) / dr;
        float x = tile.x0 + u * tile.sx, z = tile.z0 + v * tile.sz;
        float d = Out(x, z);
        if (d > 14f || data.GetSteepness(u, v) > 32f || RoadOut(x, z) < 1.8f) continue;
        float keep = 1f - UnityEngine.Mathf.InverseLerp(6f, 14f, d);
        shortCells[zi, xi] = UnityEngine.Mathf.FloorToInt(2f * keep + UnityEngine.Random.value * 0.6f);
        tallCells[zi, xi] = UnityEngine.Mathf.PerlinNoise(x * 0.15f, z * 0.15f) > 0.55f ? 1 : 0;
    }
    if (shortD >= 0) data.SetDetailLayer(0, 0, shortD, shortCells);
    if (tallD >= 0) data.SetDetailLayer(0, 0, tallD, tallCells);

    // Woods: jittered 4.5 m grid, thicker with distance, glades by noise; birch towards the meadow, spruce and cedar deeper.
    var rnd = new System.Random(tile.name.Length * 7919);
    var trees = new System.Collections.Generic.List<UnityEngine.TreeInstance>();
    for (float z = tile.z0 + 2f; z < tile.z0 + tile.sz - 2f; z += 4.5f)
        for (float x = tile.x0 + 2f; x < tile.x0 + tile.sx - 2f; x += 4.5f)
        {
            float px = x + (float)(rnd.NextDouble() - 0.5) * 4f, pz = z + (float)(rnd.NextDouble() - 0.5) * 4f;
            float d = Out(px, pz);
            if (d < 3f || RoadOut(px, pz) < 4f) continue;
            float u = (px - tile.x0) / tile.sx, v = (pz - tile.z0) / tile.sz;
            if (data.GetSteepness(u, v) > 38f) continue;
            float chance = UnityEngine.Mathf.InverseLerp(3f, 20f, d) * (Fbm(px / 30f, pz / 30f, 2) > 0.36f ? 1f : 0.15f);
            if (rnd.NextDouble() > chance) continue;
            int kind;
            double r = rnd.NextDouble();
            if (d < 25f) kind = r < 0.45 ? 3 + rnd.Next(2) : rnd.Next(3);
            else kind = r < 0.15 ? 3 + rnd.Next(2) : r < 0.75 ? rnd.Next(3) : 5 + rnd.Next(2);
            float s = UnityEngine.Mathf.Lerp(0.8f, 1.25f, (float)rnd.NextDouble());
            float hh = data.GetInterpolatedHeight(u, v) / span;
            trees.Add(new UnityEngine.TreeInstance { position = new UnityEngine.Vector3(u, hh, v), prototypeIndex = kind, widthScale = s, heightScale = s * UnityEngine.Mathf.Lerp(0.9f, 1.1f, (float)rnd.NextDouble()), rotation = (float)rnd.NextDouble() * 6.283f, color = UnityEngine.Color.white, lightmapColor = UnityEngine.Color.white });
        }
    data.SetTreeInstances(trees.ToArray(), true);
    UnityEditor.EditorUtility.SetDirty(data);

    // The terrain object: a copy of the meadow's with the new data, without World Builder or mist components.
    var go = UnityEngine.Object.Instantiate(meadow.gameObject, root.transform);
    go.name = "Backdrop " + tile.name;
    foreach (UnityEngine.Transform child in go.transform) UnityEngine.Object.DestroyImmediate(child.gameObject);
    var wt = go.GetComponent<WorldTerrain>(); if (wt) UnityEngine.Object.DestroyImmediate(wt);
    // One GrassTerrainColour drives the grass's ground colour for the whole scene (the last enabled wins): the meadow's. A
    // backdrop's winning would tint the meadow's grass from its own map and lose the water mask (grass in the lake).
    var colour = go.GetComponent<GrassTerrainColour>(); if (colour) UnityEngine.Object.DestroyImmediate(colour);
    UnityEditor.AssetDatabase.DeleteAsset(folder + "/Prologue Backdrop " + tile.name + "_GrassColour.png");
    go.transform.position = new UnityEngine.Vector3(tile.x0, y0, tile.z0);
    var terrain = go.GetComponent<UnityEngine.Terrain>();
    terrain.terrainData = data;
    go.GetComponent<UnityEngine.TerrainCollider>().terrainData = data;
    terrain.treeDistance = 400f;
    made.Add(terrain);
    sb.AppendLine(tile.name + " y0=" + y0 + " span=" + span + " trees=" + trees.Count);
}
UnityEditor.AssetDatabase.SaveAssets();
foreach (var t in made) { TerrainDisplacementEditor.Apply(t); }

// The scene's own Boundary walls keep the player inside the meadow; nothing walks up into the backdrop.
// The World Builder adopts the new terrains as seam neighbours (a WorldTerrain and a stash each): do it now and settle, so the scene
// doesn't rebuild them the next time it opens; then drop stashes left by earlier runs.
WorldBuilder.RebuildTerrain(meadow);
WorldBuilder.Settle(meadow.gameObject.scene);
var usedStash = new System.Collections.Generic.HashSet<string>();
foreach (var w in UnityEngine.Object.FindObjectsByType<WorldTerrain>(UnityEngine.FindObjectsInactive.Include)) if (w.Stash) usedStash.Add(UnityEditor.AssetDatabase.GetAssetPath(w.Stash));
foreach (var g in UnityEditor.AssetDatabase.FindAssets("Prologue Backdrop", new[] { folder }))
{
    var stashPath = UnityEditor.AssetDatabase.GUIDToAssetPath(g);
    if (stashPath.Contains(" World") && !usedStash.Contains(stashPath)) UnityEditor.AssetDatabase.DeleteAsset(stashPath);
}
// Rebake the prologue NavMesh afterwards (WorldBuilder.RebakeNavMesh, asynchronous).
return sb.ToString();
