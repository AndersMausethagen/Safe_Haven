// Prologue: an old seter field by the boar meadow (world review 2026-12-04, designer P3 "a skigard-fenced old seter field with a hay
// rack (hesje) by the boar meadow"). North of the road between the boar meadow (-262,17) and the cart's rune stone (-232,10), at
// least 12 m from both: x -252..-226, z 24..42. Old grey skigard round it (a gate gap towards the road, a stretch fallen), two
// hesjer, one half hung, a clearance cairn at the corner; mown ground in strips, tall grass and flowers cut inside.
// The pieces are the Haven's old farm kit (Art/Haven/Old Farm) as scene objects under "Prologue Dressing/Seter" (in the NavMesh's
// collection), without their gathering parts: nothing to pick up on the first walk. Re-runnable (the dressing is remade; the
// paint and grass are set, not added). Rebake the prologue NavMesh afterwards.
var meadow = UnityEngine.GameObject.Find("Meadow Terrain").GetComponent<UnityEngine.Terrain>();
var d = meadow.terrainData; var o = meadow.transform.position; var size = d.size;
float Ground(float x, float z) => meadow.SampleHeight(new UnityEngine.Vector3(x, 0, z)) + o.y;
var dressingRoot = UnityEngine.GameObject.Find("Prologue Dressing");
var old = dressingRoot.transform.Find("Seter");
if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);
var holder = new UnityEngine.GameObject("Seter").transform;
holder.SetParent(dressingRoot.transform, false);
UnityEngine.GameObject Pf(string n) { var g = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>("Assets/_Project/Art/Haven/Old Farm/" + n + ".prefab"); if (g == null) throw new System.Exception("missing " + n); return g; }
var rnd = new System.Random(61204);
float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
int pieces = 0;
void Put(string n, float x, float z, float yaw, float scale, float height)
{
    var go = (UnityEngine.GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(Pf(n), holder);
    go.transform.SetPositionAndRotation(new UnityEngine.Vector3(x, Ground(x, z), z), UnityEngine.Quaternion.Euler(0f, yaw, 0f));
    go.transform.localScale = new UnityEngine.Vector3(scale, height, scale);
    // Scenery here: no gathering on the first walk.
    UnityEngine.Object.DestroyImmediate(go.GetComponent<ResourceNode>());
    UnityEngine.Object.DestroyImmediate(go.GetComponent<ResourceSource>());
    UnityEngine.Object.DestroyImmediate(go.GetComponent<Interactable>());
    UnityEngine.Object.DestroyImmediate(go.GetComponent<UnityEngine.AI.NavMeshObstacle>());
    go.isStatic = true; foreach (var t in go.GetComponentsInChildren<UnityEngine.Transform>()) t.gameObject.isStatic = true;
    pieces++;
}
const float X0 = -252f, X1 = -226f, Z0 = 24f, Z1 = 42f;
// Skigard (its length is local X): yaw 0 runs along x, 90 along z.
void Side(float ax, float az, float bx, float bz, bool gate)
{
    var a = new UnityEngine.Vector2(ax, az); var b = new UnityEngine.Vector2(bx, bz); var dir = b - a; float len = dir.magnitude; dir /= len;
    float yaw = UnityEngine.Mathf.Atan2(dir.x, dir.y) * UnityEngine.Mathf.Rad2Deg - 90f;
    int n = UnityEngine.Mathf.RoundToInt(len / 4f);
    for (int i = 0; i < n; i++)
    {
        float t = (i + 0.5f) / n; var c = a + dir * (len * t);
        if (gate && UnityEngine.Mathf.Abs(t - 0.5f) < 0.12f) continue;
        if (rnd.NextDouble() < 0.1) continue;
        Put("Old Skigard", c.x, c.y, yaw + R(-3f, 3f), R(0.97f, 1.03f), R(0.9f, 1.02f));
    }
}
Side(X0, Z0, X1, Z0, true);    // south, towards the road: the gate
Side(X1, Z0, X1, Z1, false);
Side(X1, Z1, X0, Z1, false);
Side(X0, Z1, X0, Z0, false);
// Hesjer along the field (local X along x).
Put("Hesje", -243.5f, 30f, 1.5f, 1f, 1f);
Put("Hesje", -236.2f, 30.2f, 0.5f, 1f, 1f);
Put("Hesje", -240f, 36.5f, -1f, 1f, 0.85f);
Put("Clearance Cairn", -223.5f, 44f, R(0f, 360f), 1.7f, 2.4f);
Put("Clearance Cairn", -254.5f, 21.5f, R(0f, 360f), 1.3f, 1.8f);
// Ground: mown stubble in strips; tall grass and flowers cut, short grass thinned.
int L(string n) { for (int i = 0; i < d.terrainLayers.Length; i++) if (d.terrainLayers[i].name == n) return i; return -1; }
int grass = L("Meadow Grass"), straw = L("Mossy Forest Floor");
int aw = d.alphamapWidth, ah = d.alphamapHeight, layers = d.terrainLayers.Length;
int ax0 = (int)((X0 - 1f - o.x) / size.x * aw), ax1 = (int)((X1 + 1f - o.x) / size.x * aw), az0 = (int)((Z0 - 1f - o.z) / size.z * ah), az1 = (int)((Z1 + 1f - o.z) / size.z * ah);
var a2 = d.GetAlphamaps(ax0, az0, ax1 - ax0 + 1, az1 - az0 + 1);
for (int zi = 0; zi <= az1 - az0; zi++)
    for (int xi = 0; xi <= ax1 - ax0; xi++)
    {
        float x = o.x + (ax0 + xi + 0.5f) / aw * size.x, z = o.z + (az0 + zi + 0.5f) / ah * size.z;
        float n = (UnityEngine.Mathf.PerlinNoise(x * 0.6f, z * 0.6f) - 0.5f) * 1.2f;
        if (x < X0 + 0.6f + n || x > X1 - 0.6f - n || z < Z0 + 0.6f + n || z > Z1 - 0.6f - n) continue;
        float strip = 0.5f + 0.5f * UnityEngine.Mathf.Sin(z / 1.7f * UnityEngine.Mathf.PI);
        float s = 0.12f + strip * strip * 0.22f + UnityEngine.Mathf.PerlinNoise(x * 0.15f, z * 0.15f) * 0.08f;
        for (int l = 0; l < layers; l++) a2[zi, xi, l] *= 0.25f;
        a2[zi, xi, grass] += 0.75f * (1f - s); a2[zi, xi, straw] += 0.75f * s;
    }
d.SetAlphamaps(ax0, az0, a2);
int dr = d.detailResolution; var cut = new System.Collections.Generic.List<string>();
int dx0 = (int)((X0 - o.x) / size.x * dr), dx1 = (int)((X1 - o.x) / size.x * dr), dz0 = (int)((Z0 - o.z) / size.z * dr), dz1 = (int)((Z1 - o.z) / size.z * dr);
for (int p = 0; p < d.detailPrototypes.Length; p++)
{
    var dp = d.detailPrototypes[p]; string nm = dp.prototype != null ? dp.prototype.name : (dp.prototypeTexture != null ? dp.prototypeTexture.name : "?");
    bool shortGrass = nm.Contains("Short") || (nm.Contains("Grass") && !nm.Contains("Tall"));
    var layer = d.GetDetailLayer(dx0, dz0, dx1 - dx0 + 1, dz1 - dz0 + 1, p);
    for (int zi = 0; zi <= dz1 - dz0; zi++) for (int xi = 0; xi <= dx1 - dx0; xi++) layer[zi, xi] = shortGrass ? (layer[zi, xi] * 2) / 3 : 0;
    d.SetDetailLayer(dx0, dz0, p, layer);
    cut.Add(nm + (shortGrass ? "(thin)" : "(cut)"));
}
UnityEditor.EditorUtility.SetDirty(d);
UnityEditor.AssetDatabase.SaveAssets();
UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(holder.gameObject.scene);
return "seter pieces " + pieces + "; grass " + string.Join(", ", cut);
