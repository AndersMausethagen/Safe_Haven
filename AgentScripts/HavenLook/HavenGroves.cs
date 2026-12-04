// The Haven's middle zone, second pass (2026-12-04): HavenMiddle.cs placed no groves or landmarks because its water test counted
// nearly every spot as wet. This places them (and the slab clusters) with the water surfaces' own test. Uses the prototypes
// HavenMiddle.cs added; appends to the terrain's trees. Run once after HavenMiddle.cs.
var terrain = UnityEngine.GameObject.Find("Safe Haven Terrain").GetComponent<UnityEngine.Terrain>();
var d = terrain.terrainData;
UnityEditor.Undo.RegisterCompleteObjectUndo(d, "Haven groves");
var origin = terrain.transform.position; var size = d.size;
float Ground(float x, float z) => terrain.SampleHeight(new UnityEngine.Vector3(x, 0, z)) + origin.y;
float Steep(float x, float z) => d.GetSteepness((x - origin.x) / size.x, (z - origin.z) / size.z);
float Fbm(float x, float z, int oct) { float s = 0, amp = 0.5f, f = 1f, n = 0; for (int o = 0; o < oct; o++) { s += amp * UnityEngine.Mathf.PerlinNoise(x * f + 31.7f * o + 100f, z * f - 17.3f * o + 100f); n += amp; amp *= 0.5f; f *= 2.03f; } return s / n; }
const float Inner = 55f, Outer = 230f;

// ---- what to keep clear: paths and rivers (a 2 m grid of distances), water, standing things ----
const float Cell = 2f; int gn = (int)(2 * (Outer + 20f) / Cell); float g0 = -(Outer + 20f);
var lineDist = new float[gn, gn]; for (int i = 0; i < gn; i++) for (int j = 0; j < gn; j++) lineDist[i, j] = 99f;
var roadAngles = new System.Collections.Generic.List<float>();
foreach (var f in UnityEngine.Object.FindObjectsByType<WorldFeature>(UnityEngine.FindObjectsInactive.Exclude))
{
    if (!(f is PathFeature) && !(f is RiverFeature)) continue;
    float len = UnityEngine.Splines.SplineUtility.CalculateLength(f.Spline, f.transform.localToWorldMatrix);
    int steps = UnityEngine.Mathf.Max(8, (int)(len / 1.5f));
    UnityEngine.Vector3 prev = f.transform.TransformPoint((UnityEngine.Vector3)UnityEngine.Splines.SplineUtility.EvaluatePosition(f.Spline, 0f));
    float reach = f is RiverFeature ? 9f : 6f;
    for (int s = 1; s <= steps; s++)
    {
        var p = f.transform.TransformPoint((UnityEngine.Vector3)UnityEngine.Splines.SplineUtility.EvaluatePosition(f.Spline, s / (float)steps));
        if (f is PathFeature) { float r = new UnityEngine.Vector2(p.x, p.z).magnitude; if (r > 135f && r < 145f) roadAngles.Add(UnityEngine.Mathf.Atan2(p.z, p.x)); }
        int ci0 = (int)((UnityEngine.Mathf.Min(prev.x, p.x) - reach - g0) / Cell), ci1 = (int)((UnityEngine.Mathf.Max(prev.x, p.x) + reach - g0) / Cell);
        int cj0 = (int)((UnityEngine.Mathf.Min(prev.z, p.z) - reach - g0) / Cell), cj1 = (int)((UnityEngine.Mathf.Max(prev.z, p.z) + reach - g0) / Cell);
        var a = new UnityEngine.Vector2(prev.x, prev.z); var ab = new UnityEngine.Vector2(p.x, p.z) - a;
        for (int ci = UnityEngine.Mathf.Max(0, ci0); ci <= UnityEngine.Mathf.Min(gn - 1, ci1); ci++)
            for (int cj = UnityEngine.Mathf.Max(0, cj0); cj <= UnityEngine.Mathf.Min(gn - 1, cj1); cj++)
            {
                var q = new UnityEngine.Vector2(g0 + (ci + 0.5f) * Cell, g0 + (cj + 0.5f) * Cell);
                float t = UnityEngine.Mathf.Clamp01(UnityEngine.Vector2.Dot(q - a, ab) / UnityEngine.Mathf.Max(ab.sqrMagnitude, 1e-4f));
                float dist = (a + ab * t - q).magnitude - (f is RiverFeature ? 3f : 0f);
                if (dist < lineDist[ci, cj]) lineDist[ci, cj] = dist;
            }
        prev = p;
    }
}
float LineDist(float x, float z) { int ci = (int)((x - g0) / Cell), cj = (int)((z - g0) / Cell); return ci < 0 || cj < 0 || ci >= gn || cj >= gn ? 99f : lineDist[ci, cj]; }
// Water: the surfaces themselves (a river's bounds span hundreds of metres and their top is its highest point).
bool Wet(float x, float z, float margin)
{
    float g = Ground(x, z), h;
    return WaterSurface.TryFind(new UnityEngine.Vector3(x, g, z), margin, out h) && g < h + 0.5f;
}
bool Blocked(float x, float z, float radius)
{
    var hits = UnityEngine.Physics.OverlapSphere(new UnityEngine.Vector3(x, Ground(x, z) + 1f, z), radius, ~0, UnityEngine.QueryTriggerInteraction.Ignore);
    foreach (var h in hits) if (!(h is UnityEngine.TerrainCollider)) return true;
    return false;
}
float Prominence(float x, float z, float r)
{
    float h = Ground(x, z), avg = 0f;
    for (int i = 0; i < 8; i++) { float a = i * 0.785f; avg += Ground(x + UnityEngine.Mathf.Cos(a) * r, z + UnityEngine.Mathf.Sin(a) * r); }
    return h - avg / 8f;
}

// ---- prototypes ----
UnityEngine.GameObject P(string path) { var g = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>("Assets/_Project/" + path + ".prefab"); if (g == null) throw new System.Exception("missing " + path); return g; }
var protos = new System.Collections.Generic.List<UnityEngine.TreePrototype>(d.treePrototypes);
int Proto(string path)
{
    var prefab = P(path);
    for (int i = 0; i < protos.Count; i++) if (protos[i].prefab == prefab) return i;
    protos.Add(new UnityEngine.TreePrototype { prefab = prefab });
    return protos.Count - 1;
}
int Existing(string name) { for (int i = 0; i < protos.Count; i++) if (protos[i].prefab != null && protos[i].prefab.name == name) return i; return -1; }
int birchA = Proto("Art/Vegetation/Birch/Birch A"), birchB = Proto("Art/Vegetation/Birch/Birch B");
int youngBirchA = Proto("Art/Vegetation/Birch/Young Birch A"), youngBirchB = Proto("Art/Vegetation/Birch/Young Birch B");
int spruceA = Proto("Prefabs/Environment/World/Norway Spruce A"), spruceB = Proto("Prefabs/Environment/World/Norway Spruce B"), spruceC = Proto("Prefabs/Environment/World/Norway Spruce C");
int mapleA = Proto("Art/Vegetation/Safe Haven/Trees/Sugar Maple A"), mapleB = Proto("Art/Vegetation/Safe Haven/Trees/Sugar Maple B");
int shrubA = Existing("Forest Shrub A"), shrubB = Existing("Forest Shrub B"), broadleaf = Existing("Broadleaf Shrub"), bushyCedar = Existing("Young Cedar Bushy");
int cliffSlab = Existing("Cliff Slab"), groundSlab = Existing("Ground Slab"), outcropA = Existing("Rock Outcrop A"), outcropB = Existing("Rock Outcrop B");
int greyBoulder = Existing("Grey Boulder"), greyRock = Existing("Grey Rock"), mossyStones = Existing("Mossy Stones"), fallenTrunk = Existing("Fallen Trunk");
if (birchA != protos.Count - 9 && d.treePrototypes.Length != protos.Count) return "prototypes missing: run HavenMiddle.cs first";

// Run once: the groves' birches mark it (HavenMiddle.cs adds none).
int birchesAlready = 0; foreach (var ti in d.treeInstances) if (ti.prototypeIndex == birchA) birchesAlready++;
if (birchesAlready > 0) return "already applied (" + birchesAlready + " birches stand): restore the TerrainData to run again";
var rnd = new System.Random(20261205);
float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
var trees = new System.Collections.Generic.List<UnityEngine.TreeInstance>(d.treeInstances);
int before = trees.Count;
UnityEngine.TreeInstance Tree(int proto, float x, float z, float scale, float sink = 0f)
{
    float g = Ground(x, z) - sink - origin.y;
    return new UnityEngine.TreeInstance { prototypeIndex = proto, position = new UnityEngine.Vector3((x - origin.x) / size.x, g / size.y, (z - origin.z) / size.z),
        widthScale = scale, heightScale = scale * R(0.92f, 1.08f), rotation = R(0f, 6.283f), color = UnityEngine.Color.white, lightmapColor = UnityEngine.Color.white };
}
bool Free(float x, float z, float pathRoom, float objectRoom) => LineDist(x, z) > pathRoom && !Wet(x, z, 3f) && Steep(x, z) < 26f && !Blocked(x, z, objectRoom);
// ---- groves between the radial roads ----
roadAngles.Sort();
var gaps = new System.Collections.Generic.List<float>();
for (int i = 0; i < roadAngles.Count; i++)
{
    float a = roadAngles[i], b = i + 1 < roadAngles.Count ? roadAngles[i + 1] : roadAngles[0] + 6.2832f;
    if (b - a > 0.35f) gaps.Add((a + b) * 0.5f);
}
int groves = 0, groveTrees = 0;
foreach (float angle in gaps)
{
    if (groves >= 7) break;
    float rr = R(118f, 168f);
    var c = new UnityEngine.Vector2(UnityEngine.Mathf.Cos(angle), UnityEngine.Mathf.Sin(angle)) * rr;
    if (!Free(c.x, c.y, 8f, 3f)) { c *= 0.92f; if (!Free(c.x, c.y, 8f, 3f)) continue; }
    groves++;
    float radius = R(14f, 22f), stretch = R(0.7f, 1.3f), turn = R(0f, 3.14f);
    for (float gx = -radius - 8f; gx <= radius + 8f; gx += 2.2f)
        for (float gz = -radius - 8f; gz <= radius + 8f; gz += 2.2f)
        {
            // An ellipse with a ragged rim; trees in the core, young trees and shrubs in a skirt round it.
            float ex = (gx * UnityEngine.Mathf.Cos(turn) - gz * UnityEngine.Mathf.Sin(turn)) / stretch, ez = (gx * UnityEngine.Mathf.Sin(turn) + gz * UnityEngine.Mathf.Cos(turn)) * stretch;
            float dn = UnityEngine.Mathf.Sqrt(ex * ex + ez * ez) / radius + (UnityEngine.Mathf.PerlinNoise(gx * 0.12f + angle * 10f, gz * 0.12f) - 0.5f) * 0.45f;
            float x = c.x + gx + R(-1f, 1f), z = c.y + gz + R(-1f, 1f);
            double roll = rnd.NextDouble();
            if (dn < 0.8f)
            {
                if (roll > 0.21 || !Free(x, z, 4.5f, 2.5f)) continue;
                double kind = rnd.NextDouble();
                int proto = kind < 0.25 ? birchA : kind < 0.45 ? birchB : kind < 0.58 ? spruceA : kind < 0.7 ? spruceB : kind < 0.8 ? spruceC : kind < 0.9 ? mapleA : mapleB;
                trees.Add(Tree(proto, x, z, R(0.8f, 1.15f), 0.1f)); groveTrees++;
            }
            else if (dn < 1.25f)
            {
                if (roll > 0.16 || !Free(x, z, 3f, 1.5f)) continue;
                double kind = rnd.NextDouble();
                int proto = kind < 0.3 ? youngBirchA : kind < 0.5 ? youngBirchB : kind < 0.65 ? shrubA : kind < 0.8 ? shrubB : kind < 0.92 ? broadleaf : bushyCedar;
                if (proto >= 0) { trees.Add(Tree(proto, x, z, R(0.7f, 1.2f), 0.05f)); groveTrees++; }
            }
        }
    // A fallen trunk or a boulder at the grove's edge.
    var e = c + new UnityEngine.Vector2(UnityEngine.Mathf.Cos(angle + 1.6f), UnityEngine.Mathf.Sin(angle + 1.6f)) * radius * 0.9f;
    if (Free(e.x, e.y, 4f, 2f)) trees.Add(Tree(rnd.NextDouble() < 0.5 && fallenTrunk >= 0 ? fallenTrunk : greyBoulder, e.x, e.y, R(0.8f, 1.1f), 0.2f));
}

// ---- a landmark tree on the highest knoll of each quadrant ----
int landmarks = 0;
for (int q = 0; q < 4; q++)
{
    float best = -1e9f; UnityEngine.Vector2 at = default;
    for (int k = 0; k < 220; k++)
    {
        float a = q * 1.5708f + R(0.2f, 1.37f), r = R(70f, 105f);
        var p = new UnityEngine.Vector2(UnityEngine.Mathf.Cos(a), UnityEngine.Mathf.Sin(a)) * r;
        if (LineDist(p.x, p.y) < 7f || Wet(p.x, p.y, 4f)) continue;
        float prom = Prominence(p.x, p.y, 15f);
        if (prom > best && !Blocked(p.x, p.y, 4f)) { best = prom; at = p; }
    }
    if (best < -1e8f) continue;
    trees.Add(Tree(q % 2 == 0 ? birchB : mapleA, at.x, at.y, R(1.2f, 1.4f), 0.1f));
    trees.Add(Tree(shrubA >= 0 ? shrubA : broadleaf, at.x + R(2f, 3f), at.y + R(-2f, 2f), R(0.8f, 1.1f), 0.05f));
    landmarks++;
}

// ---- granite slabs and erratics on rises ----
int slabs = 0;
for (int k = 0; k < 400 && slabs < 22; k++)
{
    float a = R(0f, 6.283f), r = R(80f, 222f);
    var p = new UnityEngine.Vector2(UnityEngine.Mathf.Cos(a), UnityEngine.Mathf.Sin(a)) * r;
    if (Prominence(p.x, p.y, 10f) < 0.25f || !Free(p.x, p.y, 6f, 4f)) continue;
    slabs++;
    trees.Add(Tree(rnd.NextDouble() < 0.6 ? cliffSlab : (rnd.NextDouble() < 0.5 ? outcropA : outcropB), p.x, p.y, R(0.4f, 0.7f), R(0.6f, 1.1f)));
    int more = rnd.Next(1, 4);
    for (int m = 0; m < more; m++)
    {
        float aa = R(0f, 6.283f), rr2 = R(2.5f, 5f);
        float x = p.x + UnityEngine.Mathf.Cos(aa) * rr2, z = p.y + UnityEngine.Mathf.Sin(aa) * rr2;
        if (!Free(x, z, 4f, 1.5f)) continue;
        double kind = rnd.NextDouble();
        int proto = kind < 0.35 ? groundSlab : kind < 0.6 ? greyBoulder : kind < 0.8 ? greyRock : mossyStones;
        trees.Add(Tree(proto, x, z, R(0.8f, 1.4f), proto == groundSlab ? 0.1f : 0.2f));
    }
}
d.SetTreeInstances(trees.ToArray(), true);
UnityEditor.EditorUtility.SetDirty(d);
UnityEditor.AssetDatabase.SaveAssets();
return "groves " + groves + " (" + groveTrees + ", gaps " + gaps.Count + "); landmarks " + landmarks + "; slab clusters " + slabs + "; trees " + before + " -> " + trees.Count;
