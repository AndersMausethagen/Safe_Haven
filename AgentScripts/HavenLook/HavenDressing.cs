// The Haven's scenery from data (Resources/Scene Dressing.asset, SceneDressing: placed as the scene loads; SafeHaven.unity stays as
// it is). World review 2026-12-04, designer P2 "the ring stream: stepping stones, and one footbridge", P3 "butterflies over the
// meadows". Makes:
// - Prefabs/World/Set Pieces/Haven Footbridge.prefab: two moss-grown trunks across the water, a deck of planks over them, a box
//   to walk on (pivot at the deck's middle, the length along local Z);
// - Art/Vegetation/Meadow Life/Haven Butterflies.prefab: the prologue's butterflies, kept to 240 m round the portal (the meadows,
//   not the woods);
// and the Haven's entries: the footbridge where a road meets the ring stream's bend (~(-93,-100)), stepping stones where a road
// crosses Stream 8 (~(106,10)), the butterflies at the portal. Re-runnable: the Haven's entries are rewritten.
UnityEngine.GameObject P(string path) { var g = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>("Assets/_Project/" + path + ".prefab"); if (g == null) throw new System.Exception("missing " + path); return g; }
var sb = new System.Text.StringBuilder();
// ---- the footbridge prefab ----
const string bridgePath = "Assets/_Project/Prefabs/World/Set Pieces/Haven Footbridge.prefab";
{
    var root = new UnityEngine.GameObject("Haven Footbridge");
    var trunk = P("Art/Vegetation/Misty Woods/Rocks and Logs/Fallen Trunk"); // 8.2 m along local X, ~0.9 thick, pivot on the ground
    foreach (float side in new[] { -0.55f, 0.55f })
    {
        var log = (UnityEngine.GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(trunk, root.transform);
        log.transform.localPosition = new UnityEngine.Vector3(side, -0.75f, 0f);
        log.transform.localRotation = UnityEngine.Quaternion.Euler(0f, 90f + side * 3f, 0f); // its length along Z
        log.transform.localScale = new UnityEngine.Vector3(0.95f, 0.9f, 0.9f);
    }
    var plank = P("Art/World/Ruins/Prefabs/Plank"); // 4 m along Z, 0.2 x 0.2
    var rnd = new System.Random(9104);
    for (float z = -3.4f; z <= 3.41f; z += 0.24f)
    {
        var board = (UnityEngine.GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(plank, root.transform);
        board.transform.localPosition = new UnityEngine.Vector3((float)(rnd.NextDouble() - 0.5) * 0.12f, -0.07f + (float)rnd.NextDouble() * 0.03f, z);
        board.transform.localRotation = UnityEngine.Quaternion.Euler((float)(rnd.NextDouble() - 0.5) * 2f, 90f + (float)(rnd.NextDouble() - 0.5) * 4f, 0f);
        board.transform.localScale = new UnityEngine.Vector3(1.15f, 0.55f, 0.42f + (float)rnd.NextDouble() * 0.05f); // ~1.7 m across
    }
    var deck = root.AddComponent<UnityEngine.BoxCollider>();
    deck.center = new UnityEngine.Vector3(0f, -0.1f, 0f); deck.size = new UnityEngine.Vector3(1.8f, 0.2f, 7.2f);
    UnityEditor.PrefabUtility.SaveAsPrefabAsset(root, bridgePath);
    UnityEngine.Object.DestroyImmediate(root);
    sb.Append("footbridge prefab; ");
}
// ---- the Haven's butterflies ----
const string flyPath = "Assets/_Project/Art/Vegetation/Meadow Life/Haven Butterflies.prefab";
if (UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>(flyPath) == null)
    UnityEditor.AssetDatabase.CopyAsset("Assets/_Project/Art/Vegetation/Meadow Life/Butterflies.prefab", flyPath);
var flies = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>(flyPath);
var fso = new UnityEditor.SerializedObject(flies.GetComponent<MeadowFluff>());
fso.FindProperty("onlyWithin").floatValue = 240f;
fso.ApplyModifiedPropertiesWithoutUndo();
UnityEditor.EditorUtility.SetDirty(flies);
// ---- where they go (read from the Haven's terrain and streams) ----
var terrain = UnityEngine.GameObject.Find("Safe Haven Terrain").GetComponent<UnityEngine.Terrain>();
float Ground(float x, float z) => terrain.SampleHeight(new UnityEngine.Vector3(x, 0, z)) + terrain.transform.position.y;
RiverFeature River(string n) { foreach (var r in UnityEngine.Object.FindObjectsByType<RiverFeature>(UnityEngine.FindObjectsInactive.Exclude)) if (r.name == n) return r; throw new System.Exception("no " + n); }
(UnityEngine.Vector3 at, UnityEngine.Vector2 along) Nearest(RiverFeature r, UnityEngine.Vector2 near)
{
    float best = 1e9f; float bestT = 0;
    for (float t = 0; t <= 1; t += 0.0005f) { var p = r.transform.TransformPoint((UnityEngine.Vector3)UnityEngine.Splines.SplineUtility.EvaluatePosition(r.Spline, t)); float d = (new UnityEngine.Vector2(p.x, p.z) - near).sqrMagnitude; if (d < best) { best = d; bestT = t; } }
    var a = r.transform.TransformPoint((UnityEngine.Vector3)UnityEngine.Splines.SplineUtility.EvaluatePosition(r.Spline, bestT));
    var b = r.transform.TransformPoint((UnityEngine.Vector3)UnityEngine.Splines.SplineUtility.EvaluatePosition(r.Spline, UnityEngine.Mathf.Min(1f, bestT + 0.002f)));
    return (a, new UnityEngine.Vector2(b.x - a.x, b.z - a.z).normalized);
}
var placements = new System.Collections.Generic.List<SceneDressing.Placement>();
// The footbridge: across the current, its deck a little above the higher bank.
{
    var (at, along) = Nearest(River("River 2"), new UnityEngine.Vector2(-93f, -100f));
    var across = new UnityEngine.Vector2(-along.y, along.x);
    float bankA = Ground(at.x + across.x * 4f, at.z + across.y * 4f), bankB = Ground(at.x - across.x * 4f, at.z - across.y * 4f);
    float yaw = UnityEngine.Mathf.Atan2(across.x, across.y) * UnityEngine.Mathf.Rad2Deg;
    var deckAt = new UnityEngine.Vector3(at.x, UnityEngine.Mathf.Max(bankA, bankB) + 0.3f, at.z);
    placements.Add(new SceneDressing.Placement { prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>(bridgePath), position = deckAt, rotation = new UnityEngine.Vector3(0f, yaw, 0f), scale = UnityEngine.Vector3.one });
    sb.Append("footbridge at " + deckAt.ToString("F1") + " yaw " + yaw.ToString("F0") + " (banks " + bankA.ToString("F1") + "/" + bankB.ToString("F1") + ", water " + at.y.ToString("F1") + "); ");
}
// Stepping stones across Stream 8 where the road fords it: flat-topped stones just out of the water, a stride apart.
{
    var r = River("Stream 8");
    var (at, along) = Nearest(r, new UnityEngine.Vector2(106f, 10f));
    var across = new UnityEngine.Vector2(-along.y, along.x);
    // Flat lake stones (0.4-0.7 m, ~0.2 tall at 1) made stepping-stone size and tall enough to stand on the bed.
    var kinds = new[] { P("Art/Vegetation/Safe Haven/Rocks/Lake Stone A"), P("Art/Vegetation/Safe Haven/Rocks/Lake Stone B") };
    var rnd = new System.Random(10404);
    // The water's own surface (a stream's runs below its spline, which lies on the ground).
    float waterY = WaterSurface.TryFind(new UnityEngine.Vector3(at.x, at.y + 2f, at.z), 4f, out float surface) ? surface : Ground(at.x, at.z);
    int stones = 0;
    for (float s = -1.9f; s <= 1.91f; s += 0.75f)
    {
        var p = new UnityEngine.Vector2(at.x, at.z) + across * s + along * (float)((rnd.NextDouble() - 0.5) * 0.35);
        var kind = kinds[rnd.Next(kinds.Length)];
        float wide = 2.2f + (float)rnd.NextDouble() * 0.5f, tall = 4f;
        // Its top a hand above the water (a Lake Stone's top is ~0.1 m over its pivot at scale 1).
        placements.Add(new SceneDressing.Placement { prefab = kind, position = new UnityEngine.Vector3(p.x, waterY + 0.1f - 0.1f * tall, p.y), rotation = new UnityEngine.Vector3(0f, (float)rnd.NextDouble() * 360f, 0f), scale = new UnityEngine.Vector3(wide, tall, wide) });
        stones++;
    }
    sb.Append("stepping stones " + stones + " at " + at.ToString("F1") + " water " + waterY.ToString("F2") + " ground " + Ground(at.x, at.z).ToString("F2") + "; ");
}
// The ring stream's cascade (HavenCascadeOutcrops.cs: five ~1.3 m steps from (148,-66) to (154,-58)): a ledge of stones across each
// step's lip, tops just out of the water, so the water reads as falling step by step rather than down one chute.
{
    var a = new UnityEngine.Vector2(148f, -66f); var b = new UnityEngine.Vector2(154f, -58f); var dir = (b - a).normalized; var across = new UnityEngine.Vector2(-dir.y, dir.x);
    var ledge = new[] { P("Art/Vegetation/Safe Haven/Rocks/Lake Stones A"), P("Art/Vegetation/Safe Haven/Rocks/Lake Stones B"), P("Art/Vegetation/Safe Haven/Rocks/Lake Stone A"), P("Art/Vegetation/Safe Haven/Rocks/Lake Stone B") };
    var rnd = new System.Random(141204); int stones = 0;
    for (int k = 0; k < 5; k++)
    {
        float s0 = 0.7f + k * 1.55f;
        for (float off = -1.5f; off <= 1.51f; off += 0.75f)
        {
            if (rnd.NextDouble() < 0.25) continue; // a gap the water pours through
            var p = a + dir * (s0 + (float)(rnd.NextDouble() - 0.5) * 0.3f) + across * (off + (float)(rnd.NextDouble() - 0.5) * 0.25f);
            float water = WaterSurface.TryFind(new UnityEngine.Vector3(p.x, Ground(p.x, p.y) + 3f, p.y), 3f, out float w) ? w : Ground(p.x, p.y) + 0.3f;
            var kind = ledge[rnd.Next(ledge.Length)]; float sc = 1.3f + (float)rnd.NextDouble() * 0.5f;
            placements.Add(new SceneDressing.Placement { prefab = kind, position = new UnityEngine.Vector3(p.x, water - 0.05f * sc, p.y), rotation = new UnityEngine.Vector3(0f, (float)rnd.NextDouble() * 360f, 0f), scale = new UnityEngine.Vector3(sc, sc * 1.6f, sc) });
            stones++;
        }
    }
    sb.Append("cascade ledges " + stones + " stones; ");
}
placements.Add(new SceneDressing.Placement { prefab = flies, position = UnityEngine.Vector3.zero, rotation = UnityEngine.Vector3.zero, scale = UnityEngine.Vector3.one });
// ---- the data ----
const string dataPath = "Assets/_Project/Resources/Scene Dressing.asset";
var data = UnityEditor.AssetDatabase.LoadAssetAtPath<SceneDressing>(dataPath);
if (data == null) { data = UnityEngine.ScriptableObject.CreateInstance<SceneDressing>(); UnityEditor.AssetDatabase.CreateAsset(data, dataPath); }
data.Scenes.RemoveAll(e => e.scene == "SafeHaven");
data.Scenes.Add(new SceneDressing.ForScene { scene = "SafeHaven", placements = placements });
UnityEditor.EditorUtility.SetDirty(data);
UnityEditor.AssetDatabase.SaveAssets();
return sb.ToString();
