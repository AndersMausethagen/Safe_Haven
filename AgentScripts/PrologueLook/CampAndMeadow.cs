// Run once: a rerun remakes the objects but darkens the trodden paint and halves the trodden grass again.
// Prologue camp and meadow dressing (world review 2026-12-04: designer P1 "the camp has no sense of place", P2 granite slabs and a
// lone tree to draw the eye; artist C1 field stones). Under "Prologue Dressing/Camp and Meadow" (remade each run):
// - the morning camp's ring, west, north-west and north of the fire (the sparring ground east, the start south and the routes stay
//   open): a lean-to facing the fire, woodpile and chopping block, a drying rack, barrels and crates, sacks, a bucket by the stream;
//   trodden earth under the camp and a worn foot trail to the stream (paint), grass thinned on them;
// - north-west of the camp, older people's traces: a dry-stone foundation with its threshold, a broken skigard;
// - grey granite slabs (svaberg) breaking the turf here and there, sunk deep; a few erratic boulders;
// - a lone birch at (-305, 28), the first thing the eye finds looking east, with young birch and shrubs at its feet.
// Grass is cleared under everything placed. Story spots keep their room (checked against the list below).
var meadow = UnityEngine.GameObject.Find("Meadow Terrain").GetComponent<UnityEngine.Terrain>();
var d = meadow.terrainData;
float Ground(float x, float z) => meadow.SampleHeight(new UnityEngine.Vector3(x, 0, z)) + meadow.transform.position.y;
var dressingRoot = UnityEngine.GameObject.Find("Prologue Dressing");
// Under 04 World/NavMesh, so the prologue's NavMesh bake (collect: children) carves round what stands here.
if (dressingRoot == null) { dressingRoot = new UnityEngine.GameObject("Prologue Dressing"); dressingRoot.transform.SetParent(UnityEngine.GameObject.Find("04 World/NavMesh").transform, false); UnityEditor.Undo.RegisterCreatedObjectUndo(dressingRoot, "Dressing"); }
var oldHolder = dressingRoot.transform.Find("Camp and Meadow");
if (oldHolder != null) UnityEngine.Object.DestroyImmediate(oldHolder.gameObject);
var holder = new UnityEngine.GameObject("Camp and Meadow").transform;
holder.SetParent(dressingRoot.transform, false);
UnityEngine.GameObject P(string path) { var g = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>("Assets/_Project/" + path + ".prefab"); if (g == null) throw new System.Exception("missing " + path); return g; }
var rnd = new System.Random(41204);
float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
var placed = new System.Collections.Generic.List<UnityEngine.Bounds>();
var fire = new UnityEngine.Vector3(-362f, 0f, 48f);
float Face(float x, float z) => UnityEngine.Mathf.Atan2(fire.x - x, fire.z - z) * UnityEngine.Mathf.Rad2Deg;
UnityEngine.GameObject Place(string path, float x, float z, float yaw, float scale = 1f, float sink = 0.03f, float tilt = 0f, bool clearGrass = true)
{
    var go = (UnityEngine.GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(P(path), holder);
    float y = Ground(x, z);
    go.transform.SetPositionAndRotation(new UnityEngine.Vector3(x, y, z), UnityEngine.Quaternion.Euler(tilt, yaw, 0f));
    go.transform.localScale = UnityEngine.Vector3.one * scale;
    var b = new UnityEngine.Bounds(); bool any = false;
    foreach (var r in go.GetComponentsInChildren<UnityEngine.Renderer>()) { if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); }
    if (any)
    {
        // Rest on the lowest ground under the footprint, then sink by the share asked.
        float low = UnityEngine.Mathf.Min(Ground(b.min.x, b.min.z), Ground(b.max.x, b.max.z), Ground(b.min.x, b.max.z), Ground(b.max.x, b.min.z), y);
        go.transform.position += UnityEngine.Vector3.up * (low - b.min.y - b.size.y * sink);
        b.center += UnityEngine.Vector3.up * (low - b.min.y - b.size.y * sink);
        if (clearGrass) placed.Add(b);
    }
    go.isStatic = true;
    return go;
}

// ---- the camp ----
Place("Prefabs/Raids/Camps/Raider Lean-to", -369.5f, 54f, Face(-369.5f, 54f), 1.15f);
Place("Art/Haven/Structures/Woodpile/Woodpile", -366.5f, 57.5f, Face(-366.5f, 57.5f) + 90f);
Place("Art/Haven/Structures/Chopping Block/Chopping Block", -363.8f, 56.6f, R(0, 360));
Place("Art/Haven/Structures/Log Rack/Log Rack", -358.5f, 56.5f, Face(-358.5f, 56.5f) + 80f);
Place("Art/Haven/Structures/Smoke Rack/Smoke Rack", -370.5f, 46.5f, Face(-370.5f, 46.5f) + 90f);
Place("Art/Haven/Structures/Barrels and Crates/Barrels and Crates", -372f, 50.5f, R(0, 360));
Place("Art/Transport/Cargo/Cargo Sack", -367.6f, 51.6f, R(0, 360), 1.3f);
Place("Art/Transport/Cargo/Cargo Sack", -368.4f, 50.9f, R(0, 360), 1.2f);
Place("Art/Transport/Cargo/Cargo Sack", -366.9f, 52.6f, R(0, 360), 1.25f, 0.03f, 25f);
Place("Art/World/Ruins/Prefabs/Old Bucket", -343.2f, 47.5f, R(0, 360));
Place("Art/World/Ruins/Prefabs/Old Bucket", -366.2f, 53.8f, R(0, 360), 0.9f, 0.03f, 80f);

// ---- older traces north-west: a foundation and a broken skigard ----
// A 6 x 5 m foundation: the west and north walls standing, the east one half gone, the south one broken by a doorway.
Place("Art/World/Ruins/Prefabs/Dry Stone Wall A", -381f, 60f, 0f, 1f, 0.42f);
Place("Art/World/Ruins/Prefabs/Dry Stone Wall B", -378.2f, 62.7f, 90f, 1.05f, 0.45f);
Place("Art/World/Ruins/Prefabs/Dry Stone Wall C", -375.3f, 61.2f, 0f, 0.6f, 0.5f);
Place("Art/World/Ruins/Prefabs/Dry Stone Wall A", -380f, 57.3f, 90f, 0.4f, 0.5f);
Place("Art/World/Ruins/Prefabs/Threshold Stone", -377.4f, 57.2f, 0f, 1f, 0.3f);
Place("Art/World/Ruins/Prefabs/Stone Pile", -375f, 57.5f, R(0, 360), 1f, 0.2f);
Place("Art/World/Ruins/Prefabs/Cut Stone A", -373.8f, 59.8f, R(0, 360), 1f, 0.3f, 12f);
Place("Art/World/Ruins/Prefabs/Cut Stone B", -382.6f, 63.6f, R(0, 360), 1f, 0.3f, -9f);
Place("Prefabs/Raids/Compounds/Wall - Skigard", -386.5f, 44f, 22f, 1f, 0.05f);
Place("Prefabs/Raids/Compounds/Wall - Skigard", -384.8f, 48.1f, 22f, 1f, 0.05f, 4f);
Place("Prefabs/Raids/Compounds/Wall - Skigard", -382.2f, 54.4f, 26f, 1f, 0.12f, 18f);

// ---- granite slabs and erratics ----
var slabKinds = new (string path, UnityEngine.Vector2 scale, float sink)[] {
    ("Art/Vegetation/Misty Woods/Rocks and Logs/Cliff Slab", new UnityEngine.Vector2(0.35f, 0.6f), 0.72f),
    ("Art/Vegetation/Misty Woods/Undergrowth/Ground Slab", new UnityEngine.Vector2(1.4f, 2.2f), 0.45f),
    ("Art/Vegetation/Haven World/Rocks/Mountain Slab", new UnityEngine.Vector2(2.4f, 3.6f), 0.55f) };
var slabSpots = new[] { new UnityEngine.Vector2(-378f, 29f), new UnityEngine.Vector2(-321f, 40f), new UnityEngine.Vector2(-291f, 31f),
    new UnityEngine.Vector2(-254f, 41f), new UnityEngine.Vector2(-313f, 57f), new UnityEngine.Vector2(-276f, -12f), new UnityEngine.Vector2(-214f, -18f) };
foreach (var s in slabSpots)
{
    // A cluster: one large slab and one or two smaller ones beside it.
    var k = slabKinds[rnd.Next(slabKinds.Length)];
    Place(k.path, s.x, s.y, R(0, 360), R(k.scale.x, k.scale.y), k.sink, R(-4f, 4f));
    int more = rnd.Next(1, 3);
    for (int i = 0; i < more; i++)
    {
        var k2 = slabKinds[1 + rnd.Next(2)];
        float a = R(0f, 6.28f), r = R(3f, 5f);
        Place(k2.path, s.x + UnityEngine.Mathf.Cos(a) * r, s.y + UnityEngine.Mathf.Sin(a) * r, R(0, 360), R(k2.scale.x, k2.scale.y) * 0.7f, k2.sink, R(-5f, 5f));
    }
}
foreach (var e in new[] { new UnityEngine.Vector2(-347f, 30f), new UnityEngine.Vector2(-243f, 33f), new UnityEngine.Vector2(-188f, -22f) })
    Place("Art/Vegetation/Misty Woods/Rocks and Logs/Mossy Boulder B", e.x, e.y, R(0, 360), R(0.9f, 1.3f), 0.3f, R(-6f, 6f));

// ---- the lone birch ----
Place("Art/Vegetation/Birch/Birch B", -305f, 28f, R(0, 360), 1.3f, 0.02f, 0f, false);
Place("Art/Vegetation/Birch/Young Birch A", -301.5f, 30.5f, R(0, 360), 0.8f, 0.02f, 0f, false);
Place("Art/Vegetation/Misty Woods/Undergrowth/Forest Shrub A", -307.5f, 26f, R(0, 360), 1.1f, 0.03f, 0f, false);
Place("Art/Vegetation/Misty Woods/Undergrowth/Forest Shrub B", -303f, 25.2f, R(0, 360), 0.9f, 0.03f, 0f, false);
Place("Art/Vegetation/Misty Woods/Rocks and Logs/Grey Boulder", -308.4f, 29.5f, R(0, 360), 0.7f, 0.35f);

// ---- story spots keep their room ----
var spots = new (float x, float z, float r, string what)[] { (-362f, 48f, 5.5f, "fire"), (-362.6f, 44.2f, 3f, "start"), (-353f, 45f, 6f, "dummy"),
    (-345f, 12f, 4f, "fishing"), (-313f, -6f, 3f, "old stone"), (-262f, 17f, 10f, "boar meadow"), (-232f, 4f, 5f, "cart"), (-203f, -4f, 8f, "wolves") };
var clash = new System.Text.StringBuilder();
foreach (var b in placed)
    foreach (var s in spots)
    {
        float dx = UnityEngine.Mathf.Max(b.min.x - s.x, 0f, s.x - b.max.x), dz = UnityEngine.Mathf.Max(b.min.z - s.z, 0f, s.z - b.max.z);
        if (dx * dx + dz * dz < s.r * s.r) clash.Append(s.what + " ");
    }

// ---- ground: trodden earth under the camp, a foot trail to the stream; grass cleared under what stands ----
UnityEditor.Undo.RegisterCompleteObjectUndo(d, "Camp ground");
int L(string n) { for (int i = 0; i < d.terrainLayers.Length; i++) if (d.terrainLayers[i].name == n) return i; return -1; }
int track = L("Prologue Cart Track"), haven = L("Haven Path");
float x0 = meadow.transform.position.x, z0 = meadow.transform.position.z;
int aw = d.alphamapWidth, ah = d.alphamapHeight, layers = d.terrainLayers.Length;
int ax0 = (int)((-376f - x0) / d.size.x * aw), az0 = (int)((36f - z0) / d.size.z * ah), aw2 = (int)(38f / d.size.x * aw), ah2 = (int)(26f / d.size.z * ah);
var a = d.GetAlphamaps(ax0, az0, aw2, ah2);
float Trail(float x, float z)
{
    // From the fire's east side to the bucket by the stream, wandering a little.
    var p0 = new UnityEngine.Vector2(-358f, 48.5f); var p1 = new UnityEngine.Vector2(-343.5f, 47.5f);
    var p = new UnityEngine.Vector2(x, z); var ab = p1 - p0; float t = UnityEngine.Mathf.Clamp01(UnityEngine.Vector2.Dot(p - p0, ab) / ab.sqrMagnitude);
    var c = p0 + ab * t + new UnityEngine.Vector2(0f, UnityEngine.Mathf.Sin(t * 6.28f) * 1.2f);
    return (c - p).magnitude;
}
for (int zi = 0; zi < ah2; zi++)
    for (int xi = 0; xi < aw2; xi++)
    {
        float x = x0 + (ax0 + xi + 0.5f) / aw * d.size.x, z = z0 + (az0 + zi + 0.5f) / ah * d.size.z;
        float n = UnityEngine.Mathf.PerlinNoise(x * 0.6f, z * 0.6f);
        float camp = 1f - UnityEngine.Mathf.SmoothStep(0f, 1f, UnityEngine.Mathf.InverseLerp(3.5f, 8f, UnityEngine.Vector2.Distance(new UnityEngine.Vector2(x, z), new UnityEngine.Vector2(-364f, 50f)) + (n - 0.5f) * 3f));
        float trail = 1f - UnityEngine.Mathf.SmoothStep(0f, 1f, UnityEngine.Mathf.InverseLerp(0.4f, 1.1f, Trail(x, z) + (n - 0.5f) * 0.6f));
        float w = UnityEngine.Mathf.Max(camp * 0.7f, trail * 0.6f) * UnityEngine.Mathf.Lerp(0.6f, 1f, n);
        if (w <= 0.01f) continue;
        for (int l = 0; l < layers; l++) a[zi, xi, l] *= 1f - w;
        a[zi, xi, track] += w * 0.65f;
        a[zi, xi, haven] += w * 0.35f;
    }
d.SetAlphamaps(ax0, az0, a);

int dr = d.detailResolution, protos = d.detailPrototypes.Length;
int cleared = 0, thinned = 0;
for (int l = 0; l < protos; l++)
{
    var layer = d.GetDetailLayer(0, 0, dr, dr, l);
    bool changed = false;
    foreach (var b in placed)
    {
        int bx0 = UnityEngine.Mathf.Max(0, (int)((b.min.x + b.size.x * 0.08f - x0) / d.size.x * dr)), bx1 = UnityEngine.Mathf.Min(dr - 1, (int)((b.max.x - b.size.x * 0.08f - x0) / d.size.x * dr));
        int bz0 = UnityEngine.Mathf.Max(0, (int)((b.min.z + b.size.z * 0.08f - z0) / d.size.z * dr)), bz1 = UnityEngine.Mathf.Min(dr - 1, (int)((b.max.z - b.size.z * 0.08f - z0) / d.size.z * dr));
        for (int zi = bz0; zi <= bz1; zi++) for (int xi = bx0; xi <= bx1; xi++) if (layer[zi, xi] > 0) { layer[zi, xi] = 0; cleared++; changed = true; }
    }
    // Trodden ground: half the grass, none in the trail's middle.
    for (int zi = (int)((36f - z0) / d.size.z * dr); zi < (int)((62f - z0) / d.size.z * dr); zi++)
        for (int xi = (int)((-376f - x0) / d.size.x * dr); xi < (int)((-338f - x0) / d.size.x * dr); xi++)
        {
            float x = x0 + (xi + 0.5f) / dr * d.size.x, z = z0 + (zi + 0.5f) / dr * d.size.z;
            if (layer[zi, xi] == 0) continue;
            float tr = Trail(x, z), cp = UnityEngine.Vector2.Distance(new UnityEngine.Vector2(x, z), new UnityEngine.Vector2(-364f, 50f));
            if (tr < 0.6f || cp < 4f) { layer[zi, xi] = 0; thinned++; changed = true; }
            else if (tr < 1.2f || cp < 7f) { layer[zi, xi] = layer[zi, xi] / 2; thinned++; changed = true; }
        }
    if (changed) d.SetDetailLayer(0, 0, l, layer);
}
UnityEditor.EditorUtility.SetDirty(d);
return "placed " + holder.childCount + ", grass cleared " + cleared + " thinned " + thinned + (clash.Length > 0 ? " CLASH: " + clash : " no clashes");
