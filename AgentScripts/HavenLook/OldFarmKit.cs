// The old farm kit (world review 2026-12-04, designer P2 "an old farm landscape": hay fields in skigard fences with hesjer,
// field-clearance cairns, a ruined barn foundation, boundary walls; "register them with the clearing system so the player can
// remove them"). Made for painting on a terrain (TerrainNodeHarvesting: a prototype with a ResourceNode is gatherable, so the
// player clears them like the Haven's boulders, once: they don't grow back). Re-runnable: overwrites what it made.
// - Data/Gathering/Overgrowth: Fieldstones (stone: walls, cairns, foundation stones), Old Fence (sticks, a little wood), Hay Rack.
// - Art/Haven/Old Farm: Hesje mesh (generated here: four poles, hay hung on the wires, lumpy and sagging between poles);
//   prefabs Old Fieldstone Wall, Old Dry Stone Wall, Clearance Cairn, Foundation Stone, Old Skigard, Hesje. Each has its pivot
//   in the middle on the ground, an LODGroup at the root and one capsule along its length (painted kinds collide through it).
const string Folder = "Assets/_Project/Art/Haven/Old Farm";
// Works in a scratch scene (it makes and destroys objects), then the Haven is opened again as it was on disk.
var scratch = UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);
if (!UnityEditor.AssetDatabase.IsValidFolder(Folder)) UnityEditor.AssetDatabase.CreateFolder("Assets/_Project/Art/Haven", "Old Farm");
T Load<T>(string p) where T : UnityEngine.Object { var a = UnityEditor.AssetDatabase.LoadAssetAtPath<T>(p); if (a == null) throw new System.Exception("missing " + p); return a; }
var rockTemplate = Load<UnityEngine.GameObject>("Assets/_Project/Art/Vegetation/Misty Woods/Rocks and Logs/Grey Rock.prefab");

// ---- node definitions ----
GatheringNodeDefinition Def(string file, string from, string id, string display, (string item, int min, int max, float p)[] yields)
{
    string path = "Assets/_Project/Data/Gathering/Overgrowth/" + file + ".asset";
    if (UnityEditor.AssetDatabase.LoadAssetAtPath<GatheringNodeDefinition>(path) == null)
        UnityEditor.AssetDatabase.CopyAsset("Assets/_Project/Data/Gathering/Overgrowth/" + from + ".asset", path);
    var def = Load<GatheringNodeDefinition>(path);
    var so = new UnityEditor.SerializedObject(def);
    so.FindProperty("id").stringValue = id;
    so.FindProperty("displayName").stringValue = display;
    // Painted only: no world prefab or model of their own and no spawn weight, so random resource spots never pick them (copied from
    // Boulder/FallenLog they had both, and joined the Haven's tier-1 rock spots' pool).
    so.FindProperty("worldPrefab").objectReferenceValue = null;
    so.FindProperty("worldModelPrefab").objectReferenceValue = null;
    so.FindProperty("modelVariants").arraySize = 0;
    so.FindProperty("spawnWeight").floatValue = 0f;
    var entries = so.FindProperty("yields").FindPropertyRelative("entries");
    entries.arraySize = yields.Length;
    for (int i = 0; i < yields.Length; i++)
    {
        var e = entries.GetArrayElementAtIndex(i);
        e.FindPropertyRelative("item").objectReferenceValue = Load<UnityEngine.Object>("Assets/_Project/Data/Items/Materials/" + yields[i].item + ".asset");
        e.FindPropertyRelative("resource").objectReferenceValue = null;
        e.FindPropertyRelative("minQuantity").intValue = yields[i].min;
        e.FindPropertyRelative("maxQuantity").intValue = yields[i].max;
        e.FindPropertyRelative("probability").floatValue = yields[i].p;
    }
    so.ApplyModifiedPropertiesWithoutUndo();
    UnityEditor.EditorUtility.SetDirty(def);
    return def;
}
var fieldstones = Def("Fieldstones", "Boulder", "overgrowth_fieldstones", "Fieldstones", new[] { ("GreyStone", 2, 3, 1f), ("SmallRocks", 1, 2, 1f) });
var oldFence = Def("OldFence", "FallenLog", "overgrowth_oldfence", "Old Fence", new[] { ("Sticks", 2, 4, 1f), ("OakWood", 1, 1, 0.6f) });
var hayRack = Def("HayRack", "FallenLog", "overgrowth_hayrack", "Hay Rack", new[] { ("Sticks", 2, 4, 1f), ("OakWood", 1, 2, 1f) });

// ---- the hesje mesh ----
UnityEngine.Mesh HesjeMesh()
{
    var rnd = new System.Random(7301);
    float Rn() => (float)rnd.NextDouble();
    var v = new System.Collections.Generic.List<UnityEngine.Vector3>(); var uv = new System.Collections.Generic.List<UnityEngine.Vector2>();
    var hay = new System.Collections.Generic.List<int>(); var wood = new System.Collections.Generic.List<int>();
    const float Half = 3.6f; float[] posts = { -3.6f, -1.2f, 1.2f, 3.6f };
    // Hay: a wall over the wires, thick at the foot, thin and rounded at the top, sagging between the posts, lumpy.
    int cols = 30, rows = 12;
    float Top(float x)
    {
        float span = 2.4f, local = UnityEngine.Mathf.Repeat(x + Half, span) / span; // 0 at a post, 1 at the next
        float sag = UnityEngine.Mathf.Sin(local * UnityEngine.Mathf.PI) * 0.12f;
        return 1.62f - sag + (UnityEngine.Mathf.PerlinNoise(x * 1.7f, 3.1f) - 0.5f) * 0.14f;
    }
    float Bottom(float x) => 0.28f + (UnityEngine.Mathf.PerlinNoise(x * 2.3f, 9.4f) - 0.5f) * 0.16f;
    for (int side = 0; side < 2; side++)
    {
        int start = v.Count; float sgn = side == 0 ? 1f : -1f;
        for (int r = 0; r <= rows; r++)
            for (int c = 0; c <= cols; c++)
            {
                float x = -Half + 0.05f + (2f * Half - 0.1f) * c / cols;
                float t = r / (float)rows; float y = UnityEngine.Mathf.Lerp(Bottom(x), Top(x), t);
                float thick = UnityEngine.Mathf.Lerp(0.34f, 0.1f, t * t) * UnityEngine.Mathf.Sqrt(UnityEngine.Mathf.Max(0f, 1f - t * t * 0.85f));
                float lump = (UnityEngine.Mathf.PerlinNoise(x * 2.1f + side * 17f, y * 2.4f) - 0.5f) * 0.16f + (UnityEngine.Mathf.PerlinNoise(x * 6.3f + side * 5f, y * 5.1f) - 0.5f) * 0.06f;
                // Hung in bunches over the wires: a bulge over each of four wires, a waist between.
                thick *= 0.82f + 0.3f * UnityEngine.Mathf.Sqrt(UnityEngine.Mathf.Abs(UnityEngine.Mathf.Sin(t * UnityEngine.Mathf.PI * 4f + UnityEngine.Mathf.PerlinNoise(x * 0.9f, 2f) * 0.6f)));
                // The ends taper in.
                float end = UnityEngine.Mathf.InverseLerp(0f, 0.35f, Half - UnityEngine.Mathf.Abs(x));
                v.Add(new UnityEngine.Vector3(x, y, sgn * (thick + lump) * UnityEngine.Mathf.Lerp(0.4f, 1f, end)));
                uv.Add(new UnityEngine.Vector2(x * 0.45f + side * 0.37f, y * 0.45f));
            }
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < cols; c++)
            {
                int i0 = start + r * (cols + 1) + c, i1 = i0 + 1, i2 = i0 + cols + 1, i3 = i2 + 1;
                if (side == 0) { hay.Add(i0); hay.Add(i2); hay.Add(i1); hay.Add(i1); hay.Add(i2); hay.Add(i3); }
                else { hay.Add(i0); hay.Add(i1); hay.Add(i2); hay.Add(i1); hay.Add(i3); hay.Add(i2); }
            }
    }
    // The top ridge closes the two sides; the bottom edge stays open (unseen from above). The ends close too.
    int sideCount = (rows + 1) * (cols + 1);
    for (int c = 0; c < cols; c++)
    {
        int a0 = rows * (cols + 1) + c, a1 = a0 + 1, b0 = sideCount + a0, b1 = b0 + 1;
        hay.Add(a0); hay.Add(b0); hay.Add(a1); hay.Add(a1); hay.Add(b0); hay.Add(b1);
    }
    for (int e = 0; e < 2; e++)
    {
        int c = e == 0 ? 0 : cols;
        for (int r = 0; r < rows; r++)
        {
            int a0 = r * (cols + 1) + c, a1 = a0 + cols + 1, b0 = sideCount + a0, b1 = sideCount + a1;
            if (e == 0) { hay.Add(a0); hay.Add(a1); hay.Add(b0); hay.Add(a1); hay.Add(b1); hay.Add(b0); }
            else { hay.Add(a0); hay.Add(b0); hay.Add(a1); hay.Add(a1); hay.Add(b0); hay.Add(b1); }
        }
    }
    // Loose straws: hanging from the foot, sticking up from the top and out of the sides here and there (thin, both faces),
    // so the edges are ragged instead of a slab's.
    void Straw(UnityEngine.Vector3 root, UnityEngine.Vector3 tip, float width)
    {
        var dir = (tip - root).normalized; var across = UnityEngine.Vector3.Cross(dir, UnityEngine.Vector3.forward); if (across.sqrMagnitude < 1e-4f) across = UnityEngine.Vector3.right; across = across.normalized * width;
        // Each face its own corners (shared ones average two opposite normals to nothing: black straws).
        for (int f = 0; f < 2; f++)
        {
            int b = v.Count;
            v.Add(root - across); v.Add(root + across); v.Add(tip);
            uv.Add(new UnityEngine.Vector2(root.x * 0.45f, root.y * 0.45f)); uv.Add(new UnityEngine.Vector2(root.x * 0.45f + 0.02f, root.y * 0.45f)); uv.Add(new UnityEngine.Vector2(tip.x * 0.45f, tip.y * 0.45f));
            if (f == 0) { hay.Add(b); hay.Add(b + 1); hay.Add(b + 2); } else { hay.Add(b); hay.Add(b + 2); hay.Add(b + 1); }
        }
    }
    for (int k = 0; k < 170; k++)
    {
        float x = -Half + 0.15f + Rn() * (2f * Half - 0.3f), side = Rn() < 0.5f ? 1f : -1f;
        float kind = Rn();
        if (kind < 0.5f)
        {
            // Hanging under the foot.
            var root = new UnityEngine.Vector3(x, Bottom(x) + 0.04f, side * (0.05f + Rn() * 0.2f));
            Straw(root, root + new UnityEngine.Vector3((Rn() - 0.5f) * 0.12f, -(0.12f + Rn() * 0.22f), side * Rn() * 0.08f), 0.012f + Rn() * 0.01f);
        }
        else if (kind < 0.8f)
        {
            // Up from the top.
            var root = new UnityEngine.Vector3(x, Top(x) - 0.03f, side * Rn() * 0.06f);
            Straw(root, root + new UnityEngine.Vector3((Rn() - 0.5f) * 0.25f, 0.08f + Rn() * 0.16f, side * Rn() * 0.12f), 0.01f + Rn() * 0.008f);
        }
        else
        {
            // Out of a side.
            float y = UnityEngine.Mathf.Lerp(Bottom(x), Top(x), 0.15f + Rn() * 0.7f);
            var root = new UnityEngine.Vector3(x, y, side * 0.16f);
            Straw(root, root + new UnityEngine.Vector3((Rn() - 0.5f) * 0.2f, -(0.04f + Rn() * 0.1f), side * (0.08f + Rn() * 0.12f)), 0.01f);
        }
    }
    // Poles: eight-sided, leaning a little, standing above the hay.
    foreach (float px in posts)
    {
        float lean = (Rn() - 0.5f) * 0.08f, top = 1.92f + Rn() * 0.12f, rad = 0.05f + Rn() * 0.012f;
        int start = v.Count;
        for (int k = 0; k <= 1; k++)
            for (int s = 0; s <= 8; s++)
            {
                float a = s / 8f * UnityEngine.Mathf.PI * 2f; float y = k == 0 ? -0.15f : top;
                v.Add(new UnityEngine.Vector3(px + UnityEngine.Mathf.Cos(a) * rad + lean * y, y, UnityEngine.Mathf.Sin(a) * rad));
                uv.Add(new UnityEngine.Vector2(s / 8f * 0.3f, y * 0.8f));
            }
        for (int s = 0; s < 8; s++) { int i0 = start + s, i1 = i0 + 1, i2 = i0 + 9, i3 = i2 + 1; wood.Add(i0); wood.Add(i2); wood.Add(i1); wood.Add(i1); wood.Add(i2); wood.Add(i3); }
        int cap = v.Count; v.Add(new UnityEngine.Vector3(px + lean * top, top + 0.02f, 0f)); uv.Add(new UnityEngine.Vector2(0.15f, 0.5f));
        for (int s = 0; s < 8; s++) { wood.Add(start + 9 + s); wood.Add(cap); wood.Add(start + 9 + s + 1); }
    }
    var path = Folder + "/Hesje.asset";
    var mesh = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.Mesh>(path);
    bool isNew = mesh == null; if (isNew) mesh = new UnityEngine.Mesh();
    mesh.Clear(); mesh.name = "Hesje";
    mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.subMeshCount = 2; mesh.SetTriangles(hay, 0); mesh.SetTriangles(wood, 1);
    mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
    if (isNew) UnityEditor.AssetDatabase.CreateAsset(mesh, path);
    return mesh;
}
var hesjeMesh = HesjeMesh();

// ---- prefabs ----
var made = new System.Collections.Generic.List<string>();
void Copy(UnityEngine.Component src, UnityEngine.GameObject dst)
{
    var c = dst.GetComponent(src.GetType());
    if (c == null) c = dst.AddComponent(src.GetType());
    UnityEditor.EditorUtility.CopySerialized(src, c);
}
// root: pivot at the bottom middle of the model; one LODGroup at the root (from the model's, if any); a capsule along the long axis.
void Make(string name, UnityEngine.GameObject model, GatheringNodeDefinition def, float sink, int longAxisHint = -1)
{
    var root = new UnityEngine.GameObject(name);
    var inner = (UnityEngine.GameObject)UnityEngine.Object.Instantiate(model);
    inner.name = "Model"; inner.transform.SetParent(root.transform, false);
    // Drop the model's own colliders, obstacles and lod group (the root gets its own).
    UnityEngine.LOD[] lods = null; var lg = inner.GetComponent<UnityEngine.LODGroup>();
    if (lg != null) { lods = lg.GetLODs(); UnityEngine.Object.DestroyImmediate(lg); }
    foreach (var col in inner.GetComponentsInChildren<UnityEngine.Collider>(true)) UnityEngine.Object.DestroyImmediate(col);
    foreach (var ob in inner.GetComponentsInChildren<UnityEngine.AI.NavMeshObstacle>(true)) UnityEngine.Object.DestroyImmediate(ob);
    var b = new UnityEngine.Bounds(); bool any = false;
    foreach (var r in inner.GetComponentsInChildren<UnityEngine.Renderer>()) { if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds); }
    inner.transform.localPosition = new UnityEngine.Vector3(-b.center.x, -b.min.y - b.size.y * sink, -b.center.z);
    var group = root.AddComponent<UnityEngine.LODGroup>();
    if (lods == null) lods = new[] { new UnityEngine.LOD(0.02f, inner.GetComponentsInChildren<UnityEngine.Renderer>()) };
    group.SetLODs(lods); group.RecalculateBounds();
    // Capsule along the long axis.
    int axis = longAxisHint >= 0 ? longAxisHint : (b.size.x >= b.size.z ? 0 : 2);
    float length = axis == 0 ? b.size.x : b.size.z, across = axis == 0 ? b.size.z : b.size.x;
    float height = b.size.y * (1f - sink);
    var cap = root.AddComponent<UnityEngine.CapsuleCollider>();
    cap.direction = axis; cap.radius = UnityEngine.Mathf.Max(0.3f, UnityEngine.Mathf.Min(across * 0.5f + 0.1f, height * 0.6f));
    cap.height = UnityEngine.Mathf.Max(length, cap.radius * 2f); cap.center = new UnityEngine.Vector3(0f, cap.radius * 0.9f, 0f);
    // Gathering, as the painted boulders have it (Grey Rock): interact, drops, node (keeps its own model), a non-carving obstacle.
    Copy(rockTemplate.GetComponent<Interactable>(), root);
    Copy(rockTemplate.GetComponent<ResourceSource>(), root);
    Copy(rockTemplate.GetComponent<ResourceNode>(), root);
    Copy(rockTemplate.GetComponent<UnityEngine.AI.NavMeshObstacle>(), root);
    var obstacle = root.GetComponent<UnityEngine.AI.NavMeshObstacle>();
    obstacle.center = new UnityEngine.Vector3(0f, height * 0.5f, 0f);
    obstacle.size = new UnityEngine.Vector3(axis == 0 ? length : across, height, axis == 0 ? across : length);
    var node = new UnityEditor.SerializedObject(root.GetComponent<ResourceNode>());
    node.FindProperty("node").objectReferenceValue = def; node.ApplyModifiedPropertiesWithoutUndo();
    var source = new UnityEditor.SerializedObject(root.GetComponent<ResourceSource>());
    var drops = source.FindProperty("drops").FindPropertyRelative("entries");
    var yields = new UnityEditor.SerializedObject(def).FindProperty("yields").FindPropertyRelative("entries");
    drops.arraySize = yields.arraySize;
    for (int i = 0; i < yields.arraySize; i++)
    {
        var y = yields.GetArrayElementAtIndex(i); var dpe = drops.GetArrayElementAtIndex(i);
        foreach (var f in new[] { "item", "resource" }) dpe.FindPropertyRelative(f).objectReferenceValue = y.FindPropertyRelative(f).objectReferenceValue;
        dpe.FindPropertyRelative("minQuantity").intValue = y.FindPropertyRelative("minQuantity").intValue;
        dpe.FindPropertyRelative("maxQuantity").intValue = y.FindPropertyRelative("maxQuantity").intValue;
        dpe.FindPropertyRelative("probability").floatValue = y.FindPropertyRelative("probability").floatValue;
    }
    source.ApplyModifiedPropertiesWithoutUndo();
    foreach (var t in root.GetComponentsInChildren<UnityEngine.Transform>(true)) t.gameObject.isStatic = false;
    UnityEditor.PrefabUtility.SaveAsPrefabAsset(root, Folder + "/" + name + ".prefab");
    UnityEngine.Object.DestroyImmediate(root);
    made.Add(name + " (" + b.size.ToString("F2") + ")");
}
UnityEngine.GameObject Art(string p) => Load<UnityEngine.GameObject>("Assets/_Project/" + p + ".prefab");
Make("Old Fieldstone Wall", Art("Art/World/Ruins/Prefabs/Fieldstone Wall"), fieldstones, 0.15f);
Make("Old Dry Stone Wall", Art("Art/World/Ruins/Prefabs/Dry Stone Wall B"), fieldstones, 0.3f);
Make("Clearance Cairn", Art("Art/World/Ruins/Prefabs/Stone Pile"), fieldstones, 0f);
Make("Foundation Stone", Art("Art/World/Ruins/Prefabs/Cut Stone A"), fieldstones, 0.35f);
// Skigard: the Haven's own model, in an old grey weathered wood.
var skigardModel = Load<UnityEngine.GameObject>("Assets/_Project/Art/Haven/Skigard/Skigard.fbx");
var oldWood = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.Material>(Folder + "/Old Skigard Wood.mat");
if (oldWood == null) { oldWood = new UnityEngine.Material(Load<UnityEngine.Material>("Assets/_Project/Art/Haven/Skigard/Skigard Wood.mat")); UnityEditor.AssetDatabase.CreateAsset(oldWood, Folder + "/Old Skigard Wood.mat"); }
oldWood.enableInstancing = true;
if (oldWood.HasProperty("_BaseColor")) oldWood.SetColor("_BaseColor", new UnityEngine.Color(0.78f, 0.76f, 0.72f));
UnityEditor.EditorUtility.SetDirty(oldWood);
var skigardTmp = (UnityEngine.GameObject)UnityEngine.Object.Instantiate(skigardModel);
foreach (var r in skigardTmp.GetComponentsInChildren<UnityEngine.Renderer>()) { var ms = r.sharedMaterials; for (int i = 0; i < ms.Length; i++) ms[i] = oldWood; r.sharedMaterials = ms; }
Make("Old Skigard", skigardTmp, oldFence, 0.04f);
UnityEngine.Object.DestroyImmediate(skigardTmp);
// Hesje.
var hesjeTmp = new UnityEngine.GameObject("Hesje Model");
hesjeTmp.AddComponent<UnityEngine.MeshFilter>().sharedMesh = hesjeMesh;
// Hay drying on the rack: greener and paler than the barn's bales.
var hayMat = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.Material>(Folder + "/Hesje Hay.mat");
if (hayMat == null) { hayMat = new UnityEngine.Material(Load<UnityEngine.Material>("Assets/_Project/Art/Haven/Kit/Kit Hay.mat")); UnityEditor.AssetDatabase.CreateAsset(hayMat, Folder + "/Hesje Hay.mat"); }
hayMat.SetColor("_BaseColor", new UnityEngine.Color(0.86f, 0.9f, 0.6f)); hayMat.enableInstancing = true; UnityEditor.EditorUtility.SetDirty(hayMat);
UnityEngine.Material poleMat = null;
foreach (var g in UnityEditor.AssetDatabase.FindAssets("Wood_01a t:Material")) { var m = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.Material>(UnityEditor.AssetDatabase.GUIDToAssetPath(g)); if (m != null && m.name == "Wood_01a") poleMat = m; }
if (poleMat == null) throw new System.Exception("no Wood_01a material");
hesjeTmp.AddComponent<UnityEngine.MeshRenderer>().sharedMaterials = new[] { hayMat, poleMat };
Make("Hesje", hesjeTmp, hayRack, 0f, 0);
UnityEngine.Object.DestroyImmediate(hesjeTmp);
// The content database lists every gathering kind for saves.
var db = UnityEngine.Resources.Load<ContentDatabase>("ContentDatabase");
int added = db != null ? db.CollectAll() : -1;
if (db != null) UnityEditor.EditorUtility.SetDirty(db);
UnityEditor.AssetDatabase.SaveAssets();
UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/_Project/Scenes/SafeHaven.unity");
return "made " + string.Join(", ", made) + "; content database +" + added + "; hay mat " + hayMat.shader.name + ", pole mat " + poleMat.name;
