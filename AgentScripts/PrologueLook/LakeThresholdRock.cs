// Prologue lake, forest threshold and Wolves' Rock (world review 2026-12-04, designer P2 "the lake", P1 "a threshold at the road",
// P2 "the outcrops"). Under "Prologue Dressing/Lake and Threshold" (remade each run):
// - the Morning Lake: reeds in clumps where the stream comes in and along the south and west shores, lily pads in the calm bays,
//   boulders half in the water, a few stones in the shallows. The shore is found by marching out from the lake's middle to where
//   the ground rises above the water.
// - the threshold where the road enters the forest: two tall spruces flanking it and an old waystone, the morning-to-dusk door.
// - Wolves' Rock: a terrain outcrop of layered rock (no kit: the ring of crags read as a donut), low on its south side so it can
//   be climbed, tall on the north; a wind-bent pine and shrubs on top.
WorldFeature F(string n) { foreach (var f in UnityEngine.Object.FindObjectsByType<WorldFeature>(UnityEngine.FindObjectsInactive.Include)) if (f.name == n) return f; throw new System.Exception("no " + n); }
var rock = F("The Wolves' Rock");
var rso = new UnityEditor.SerializedObject(rock);
rso.FindProperty("kit").objectReferenceValue = null;
// A closed outcrop needs a plateau well past its radius (~12 m) or its middle sags into a crater.
rso.FindProperty("plateau").floatValue = 32f;
rso.FindProperty("ledges").intValue = 3;
rso.FindProperty("ledgeStrength").floatValue = 0.6f;
rso.FindProperty("faceDepth").floatValue = 3f;
rso.FindProperty("raggedness").floatValue = 0.25f;
rso.FindProperty("faceNoise").floatValue = 0.35f;
rso.FindProperty("rubblePer10m").floatValue = 3f;
var hv = rso.FindProperty("heightAtKnots").FindPropertyRelative("values");
float[] heights = { 0.35f, 0.3f, 0.85f, 1.25f, 1.1f, 0.75f };
hv.arraySize = heights.Length; for (int i = 0; i < heights.Length; i++) hv.GetArrayElementAtIndex(i).floatValue = heights[i];
rso.ApplyModifiedProperties();
var meadow = UnityEngine.GameObject.Find("Meadow Terrain").GetComponent<UnityEngine.Terrain>();
WorldBuilder.RebuildTerrain(meadow);
float Ground(float x, float z) => meadow.SampleHeight(new UnityEngine.Vector3(x, 0, z)) + meadow.transform.position.y;

var dressingRoot = UnityEngine.GameObject.Find("Prologue Dressing");
var oldHolder = dressingRoot.transform.Find("Lake and Threshold");
if (oldHolder != null) UnityEngine.Object.DestroyImmediate(oldHolder.gameObject);
var holder = new UnityEngine.GameObject("Lake and Threshold").transform;
holder.SetParent(dressingRoot.transform, false);
UnityEngine.GameObject Pf(string path) { var g = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>("Assets/_Project/" + path + ".prefab"); if (g == null) throw new System.Exception("missing " + path); return g; }
var rnd = new System.Random(71204);
float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
UnityEngine.GameObject Put(string path, UnityEngine.Vector3 at, float yaw, float scale, float sinkShare, float tilt = 0f)
{
    var go = (UnityEngine.GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(Pf(path), holder);
    go.transform.SetPositionAndRotation(at, UnityEngine.Quaternion.Euler(tilt, yaw, 0f));
    go.transform.localScale = UnityEngine.Vector3.one * scale;
    if (sinkShare >= 0f)
    {
        var b = new UnityEngine.Bounds(); bool any = false;
        foreach (var r in go.GetComponentsInChildren<UnityEngine.Renderer>()) { if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); }
        if (any) go.transform.position += UnityEngine.Vector3.up * (at.y - b.min.y - b.size.y * sinkShare);
    }
    go.isStatic = true;
    return go;
}

// ---- the lake ----
WaterSurface lake = null;
foreach (var w in UnityEngine.Object.FindObjectsByType<WaterSurface>(UnityEngine.FindObjectsInactive.Include)) if (w.name == "Morning Lake") lake = w;
float level = lake.GetComponent<UnityEngine.Renderer>().bounds.max.y;
var centre = new UnityEngine.Vector2(-349f, -19f);
var shore = new UnityEngine.Vector2[72];
for (int i = 0; i < shore.Length; i++)
{
    float a = i / (float)shore.Length * 6.2832f;
    var dir = new UnityEngine.Vector2(UnityEngine.Mathf.Cos(a), UnityEngine.Mathf.Sin(a));
    float r = 2f;
    while (r < 60f && Ground(centre.x + dir.x * r, centre.y + dir.y * r) < level) r += 0.25f;
    shore[i] = centre + dir * r;
}
// Where along the shore (angle in degrees, 0 = east, 90 = north) each thing grows.
bool Arc(int i, float from, float to) { float deg = i / (float)shore.Length * 360f; return from <= to ? deg >= from && deg <= to : deg >= from || deg <= to; }
int reeds = 0, pads = 0, boulders = 0;
for (int i = 0; i < shore.Length; i++)
{
    var s = shore[i];
    var inward = (centre - s).normalized;
    // Reeds: by the inlet (north-east), the south and west shores; in clumps (noise), standing in the shallows.
    bool reedShore = Arc(i, 40f, 95f) || Arc(i, 200f, 300f);
    if (reedShore && UnityEngine.Mathf.PerlinNoise(i * 0.35f, 3.3f) > 0.42f)
    {
        int clump = rnd.Next(2, 5);
        for (int k = 0; k < clump; k++)
        {
            var p = s + inward * R(0.3f, 2.2f) + new UnityEngine.Vector2(R(-1.2f, 1.2f), R(-1.2f, 1.2f));
            float g = Ground(p.x, p.y);
            if (g > level + 0.15f || g < level - 0.9f) continue;
            Put(rnd.NextDouble() < 0.5 ? "Art/Vegetation/Moss Marsh/Reeds/Reeds A" : "Art/Vegetation/Moss Marsh/Reeds/Reeds B", new UnityEngine.Vector3(p.x, g, p.y), R(0, 360), R(0.75f, 1.25f), 0.05f);
            reeds++;
        }
    }
    // Boulders half in the water, here and there.
    if (rnd.NextDouble() < 0.09)
    {
        var p = s + inward * R(-0.5f, 1.5f);
        Put(new[] { "Art/Vegetation/Safe Haven/Rocks/Lake Boulder A", "Art/Vegetation/Safe Haven/Rocks/Lake Boulder B", "Art/Vegetation/Safe Haven/Rocks/Lake Boulder C", "Art/Vegetation/Safe Haven/Rocks/Lake Boulder D" }[rnd.Next(4)],
            new UnityEngine.Vector3(p.x, Ground(p.x, p.y), p.y), R(0, 360), R(0.8f, 1.4f), 0.3f, R(-8f, 8f));
        boulders++;
    }
}
// Lily pads: clusters in two calm bays (west and south-east), on the water 3-9 m from the shore.
foreach (int bay in new[] { 36, 58 })
{
    var s = shore[bay];
    var inward = (centre - s).normalized;
    var heart = s + inward * R(4f, 7f);
    for (int k = 0; k < 14; k++)
    {
        var p = heart + new UnityEngine.Vector2(R(-3.5f, 3.5f), R(-3.5f, 3.5f));
        if (Ground(p.x, p.y) > level - 0.3f) continue;
        string kind = k % 6 == 0 ? "Art/Vegetation/Moss Marsh/Lily Pads/Water Lily" : "Art/Vegetation/Moss Marsh/Lily Pads/Lily Pad " + "ABCD"[rnd.Next(4)];
        Put(kind, new UnityEngine.Vector3(p.x, level + 0.01f, p.y), R(0, 360), R(0.8f, 1.3f), -1f);
        pads++;
    }
}

// ---- the threshold ----
Put("Prefabs/Environment/World/Norway Spruce A", new UnityEngine.Vector3(-111.5f, Ground(-111.5f, -4.8f), -4.8f), R(0, 360), 1.35f, 0.02f);
Put("Prefabs/Environment/World/Norway Spruce B", new UnityEngine.Vector3(-107.5f, Ground(-107.5f, -16.5f), -16.5f), R(0, 360), 1.3f, 0.02f);
Put("Art/World/Props/Waystone/Waystone", new UnityEngine.Vector3(-114.5f, Ground(-114.5f, -5.6f), -5.6f), 100f, 1f, 0.12f, 4f);
Put("Art/Vegetation/Misty Woods/Undergrowth/Forest Shrub A", new UnityEngine.Vector3(-113.2f, Ground(-113.2f, -3.5f), -3.5f), R(0, 360), 0.9f, 0.03f);

// ---- on top of Wolves' Rock ----
var top = new UnityEngine.Vector2(-180f, 44f);
Put("Art/Vegetation/Misty Woods/Trees/Dead Cedar", new UnityEngine.Vector3(top.x, Ground(top.x, top.y), top.y), R(0, 360), 0.8f, 0.02f, 8f);
Put("Prefabs/Environment/World/Norway Spruce C", new UnityEngine.Vector3(-175f, Ground(-175f, 45f), 45f), R(0, 360), 0.75f, 0.02f, 5f);
Put("Art/Vegetation/Misty Woods/Undergrowth/Young Cedar Bushy", new UnityEngine.Vector3(-183f, Ground(-183f, 41f), 41f), R(0, 360), 0.8f, 0.03f);
Put("Art/Vegetation/Misty Woods/Undergrowth/Forest Shrub B", new UnityEngine.Vector3(-178f, Ground(-178f, 40f), 40f), R(0, 360), 0.9f, 0.03f);
Put("Art/Vegetation/Misty Woods/Rocks and Logs/Grey Boulder", new UnityEngine.Vector3(-184f, Ground(-184f, 46f), 46f), R(0, 360), 0.8f, 0.35f);
// Bare rock breaking the top, so it reads as one outcrop rather than a ring round a lawn.
Put("Art/Vegetation/Misty Woods/Rocks and Logs/Cliff Slab", new UnityEngine.Vector3(-181f, Ground(-181f, 39f), 39f), 25f, 0.55f, 0.7f, 3f);
Put("Art/Vegetation/Misty Woods/Rocks and Logs/Cliff Slab", new UnityEngine.Vector3(-176.5f, Ground(-176.5f, 41.5f), 41.5f), 110f, 0.42f, 0.68f, -4f);
Put("Art/Vegetation/Misty Woods/Undergrowth/Ground Slab", new UnityEngine.Vector3(-183.5f, Ground(-183.5f, 44f), 44f), 70f, 1.6f, 0.4f);
return "lake level " + level.ToString("F2") + ": reeds " + reeds + ", lily pads " + pads + ", boulders " + boulders;
