// The Haven's middle zone (the user, 2026-12-04: "It looks very barren and flat in a lot of areas. Especially the middle-zone";
// world review, Docs/WorldLookReview_2026-12-04.md, designer 3 / artist B6, C1). Everything here is in the Haven's TerrainData, so
// the scene file is untouched. Ring 55-230 m from the portal (the 55 m yard keeps as it is):
// - grass: the meadow grew short grass on half its 1 m cells at 1-2 a cell (a tenth of the prologue meadow's cover); now 3-4 a cell
//   wherever it grew, tall grass in drifts (by water, round rocks and groves, in hollows), flowers in clumps, heather on rises;
//   gust fronts on the Haven's own grass;
// - paint: lush moss in broad patches and hollows on the open meadow (hue variation 40-80 m), paths and banks untouched;
// - trees: the cedar saplings and seedlings, spread evenly, are gathered into clumps (about a third kept); up to seven mixed groves (birch,
//   Norway spruce, maple, a young-tree and shrub skirt) at 115-175 m between the radial roads; a lone landmark tree on the highest
//   knoll of each quadrant, 70-105 m out;
// - rock: granite slab clusters and erratics on rises (Grey Boulder and Grey Rock can be mined, so a builder can clear them).
// Its groves and landmarks came out empty (see Wet below); HavenGroves.cs placed them (four groves, four landmarks).
// Keeps clear of paths, rivers, water, and anything standing with a collider. Run once: it refuses if the groves' prototypes are
// already on the terrain (restore the TerrainData from git to run again).
var terrain = UnityEngine.GameObject.Find("Safe Haven Terrain").GetComponent<UnityEngine.Terrain>();
var d = terrain.terrainData;
foreach (var p in d.treePrototypes) if (p.prefab != null && p.prefab.name == "Birch A") return "already applied (Birch A is a prototype): restore the TerrainData to run again";
UnityEditor.Undo.RegisterCompleteObjectUndo(d, "Haven middle zone");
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
// Water: the surfaces themselves (a river's bounds span hundreds of metres and their top is its highest point; testing against the
// bounds, as this did first, counted nearly every spot as wet: HavenGroves.cs placed the groves afterwards).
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
d.treePrototypes = protos.ToArray();

var rnd = new System.Random(20261204);
float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
var trees = new System.Collections.Generic.List<UnityEngine.TreeInstance>();
var removedKinds = new System.Collections.Generic.HashSet<int>();
foreach (var n in new[] { "Cedar Sapling", "Cedar Seedling", "Young Cedar Small", "Young Cedar Bushy", "Maple Sapling A", "Maple Sapling B" }) { int i = Existing(n); if (i >= 0) removedKinds.Add(i); }
int removed = 0, kept = 0;
foreach (var ti in d.treeInstances)
{
    float x = origin.x + ti.position.x * size.x, z = origin.z + ti.position.z * size.z;
    float r = UnityEngine.Mathf.Sqrt(x * x + z * z);
    if (r > Inner && r < Outer && removedKinds.Contains(ti.prototypeIndex))
    {
        // Clumps: keep where a broad noise is high (and always near the woods' edge, where the ring fades out).
        float clump = UnityEngine.Mathf.PerlinNoise(x * 0.045f + 7.7f, z * 0.045f - 3.1f);
        float keepFrom = UnityEngine.Mathf.Lerp(0.6f, 0.3f, UnityEngine.Mathf.InverseLerp(Outer - 30f, Outer, r));
        if (clump < keepFrom) { removed++; continue; }
        kept++;
    }
    trees.Add(ti);
}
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

// ---- paint: lush moss in broad patches and hollows on the open meadow ----
int L(string n) { for (int i = 0; i < d.terrainLayers.Length; i++) if (d.terrainLayers[i].name == n) return i; return -1; }
int meadowL = L("Haven Meadow"), lushL = L("Haven Lush Moss");
int aw = d.alphamapWidth, ah = d.alphamapHeight, layers = d.terrainLayers.Length;
int ax0 = (int)((-Outer - origin.x) / size.x * aw), az0 = (int)((-Outer - origin.z) / size.z * ah), an = (int)(2 * Outer / size.x * aw);
var alpha = d.GetAlphamaps(ax0, az0, an, an);
int repainted = 0;
for (int zi = 0; zi < an; zi++)
    for (int xi = 0; xi < an; xi++)
    {
        float x = origin.x + (ax0 + xi + 0.5f) / aw * size.x, z = origin.z + (az0 + zi + 0.5f) / ah * size.z;
        float r = UnityEngine.Mathf.Sqrt(x * x + z * z);
        if (r < Inner - 5f || r > Outer || alpha[zi, xi, meadowL] < 0.55f || LineDist(x, z) < 4f) continue;
        float ring = UnityEngine.Mathf.InverseLerp(Inner - 5f, Inner + 15f, r) * UnityEngine.Mathf.InverseLerp(Outer, Outer - 20f, r);
        float patch = UnityEngine.Mathf.SmoothStep(0f, 1f, UnityEngine.Mathf.InverseLerp(0.5f, 0.72f, Fbm(x / 55f, z / 55f, 3)));
        float hollow = UnityEngine.Mathf.Clamp01(-Prominence(x, z, 10f) * 0.8f);
        float w = UnityEngine.Mathf.Clamp01(patch * 0.55f + hollow * 0.4f) * ring;
        if (w < 0.02f) continue;
        float move = alpha[zi, xi, meadowL] * w;
        alpha[zi, xi, meadowL] -= move; alpha[zi, xi, lushL] += move;
        repainted++;
    }
d.SetAlphamaps(ax0, az0, alpha);

// ---- grass, tall-grass drifts, flowers, heather ----
int D(string n, string folder) { for (int i = 0; i < d.detailPrototypes.Length; i++) { var p = d.detailPrototypes[i].prototype; if (p != null && p.name == n && UnityEditor.AssetDatabase.GetAssetPath(p).Contains(folder)) return i; } return -1; }
const string HavenDetails = "Vegetation/Safe Haven/Details";
int shortD = D("Short Grass", HavenDetails), tallD = D("Tall Grass", HavenDetails), heatherD = D("Heather", HavenDetails), whiteD = D("White Flowers", HavenDetails), yellowD = D("Yellow Flowers", HavenDetails);
int dr = d.detailResolution;
int dx0 = (int)((-Outer - origin.x) / size.x * dr), dz0 = (int)((-Outer - origin.z) / size.z * dr), dn2 = (int)(2 * Outer / size.x * dr);
var sh = d.GetDetailLayer(dx0, dz0, dn2, dn2, shortD); var tl = d.GetDetailLayer(dx0, dz0, dn2, dn2, tallD);
var he = d.GetDetailLayer(dx0, dz0, dn2, dn2, heatherD); var wh = d.GetDetailLayer(dx0, dz0, dn2, dn2, whiteD); var ye = d.GetDetailLayer(dx0, dz0, dn2, dn2, yellowD);
// Rocks just placed gather tall grass at their feet.
var rockSpots = new System.Collections.Generic.List<UnityEngine.Vector2>();
foreach (var ti in trees) if (ti.prototypeIndex == cliffSlab || ti.prototypeIndex == groundSlab || ti.prototypeIndex == greyBoulder || ti.prototypeIndex == outcropA || ti.prototypeIndex == outcropB || ti.prototypeIndex == greyRock)
    { float x = origin.x + ti.position.x * size.x, z = origin.z + ti.position.z * size.z; if (x * x + z * z < Outer * Outer) rockSpots.Add(new UnityEngine.Vector2(x, z)); }
int thick = 0, drifts = 0, flowers = 0;
for (int zi = 0; zi < dn2; zi++)
    for (int xi = 0; xi < dn2; xi++)
    {
        float x = origin.x + (dx0 + xi + 0.5f) / dr * size.x, z = origin.z + (dz0 + zi + 0.5f) / dr * size.z;
        float r = UnityEngine.Mathf.Sqrt(x * x + z * z);
        if (r < Inner - 5f || r > Outer || sh[zi, xi] == 0) continue;
        float j = UnityEngine.Mathf.Repeat(UnityEngine.Mathf.Sin(xi * 12.9898f + zi * 78.233f) * 43758.547f, 1f);
        float fade = UnityEngine.Mathf.InverseLerp(Inner - 5f, Inner + 10f, r);
        float lawn = UnityEngine.Mathf.PerlinNoise(x * 0.08f, z * 0.08f + 40f);
        sh[zi, xi] = UnityEngine.Mathf.Max(sh[zi, xi], UnityEngine.Mathf.FloorToInt(UnityEngine.Mathf.Lerp(1.5f, UnityEngine.Mathf.Lerp(2.6f, 4.2f, lawn), fade) + j));
        thick++;
        if (LineDist(x, z) < 3f) continue;
        float nearRock = 0f; foreach (var s in rockSpots) { float dd = (s - new UnityEngine.Vector2(x, z)).sqrMagnitude; if (dd < 49f) nearRock = UnityEngine.Mathf.Max(nearRock, 1f - UnityEngine.Mathf.Sqrt(dd) / 7f); }
        float wet = Wet(x, z, 8f) ? 0.5f : 0f;
        float drift = UnityEngine.Mathf.PerlinNoise(x * 0.04f + 13f, z * 0.04f - 5f) * 0.7f + UnityEngine.Mathf.PerlinNoise(x * 0.15f, z * 0.15f) * 0.3f + nearRock * 0.4f + wet;
        if (drift > 0.62f) { tl[zi, xi] = UnityEngine.Mathf.Max(tl[zi, xi], UnityEngine.Mathf.FloorToInt(2.2f * UnityEngine.Mathf.InverseLerp(0.62f, 0.8f, drift) * fade + j)); sh[zi, xi] = UnityEngine.Mathf.Max(1, sh[zi, xi] - tl[zi, xi]); drifts++; }
        float yel = UnityEngine.Mathf.PerlinNoise(x * 0.11f + 71f, z * 0.11f - 33f), whi = UnityEngine.Mathf.PerlinNoise(x * 0.1f - 52f, z * 0.1f + 18f);
        ye[zi, xi] = yel > 0.71f ? UnityEngine.Mathf.FloorToInt(2.2f * UnityEngine.Mathf.InverseLerp(0.71f, 0.85f, yel) + j) : ye[zi, xi];
        wh[zi, xi] = whi > 0.73f ? UnityEngine.Mathf.FloorToInt(2f * UnityEngine.Mathf.InverseLerp(0.73f, 0.86f, whi) + j * 0.9f) : wh[zi, xi];
        if (Prominence(x, z, 8f) > 0.35f && UnityEngine.Mathf.PerlinNoise(x * 0.09f + 5f, z * 0.09f + 5f) > 0.45f) he[zi, xi] = UnityEngine.Mathf.Max(he[zi, xi], 1 + (j > 0.6f ? 1 : 0));
        if (ye[zi, xi] + wh[zi, xi] > 0) flowers++;
    }
d.SetDetailLayer(dx0, dz0, shortD, sh); d.SetDetailLayer(dx0, dz0, tallD, tl); d.SetDetailLayer(dx0, dz0, heatherD, he);
d.SetDetailLayer(dx0, dz0, whiteD, wh); d.SetDetailLayer(dx0, dz0, yellowD, ye);
UnityEditor.EditorUtility.SetDirty(d);

// Gust fronts on the Haven's own meadow grass (cards: a little less sheen than the blade grass).
foreach (var (path, bend, sheen) in new[] { ("Short Grass", 0.12f, 0.16f), ("Tall Grass", 0.24f, 0.22f) })
{
    var m = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.Material>("Assets/_Project/Art/Vegetation/Safe Haven/Details/Materials/" + path + ".mat");
    m.SetFloat("_GustStrength", bend); m.SetFloat("_GustScale", 8f); m.SetFloat("_GustSpeed", 5f); m.SetFloat("_GustSheen", sheen);
    m.SetColor("_SheenColor", new UnityEngine.Color(0.72f, 0.76f, 0.52f)); m.SetFloat("_CalmPatches", 0.65f);
    UnityEditor.EditorUtility.SetDirty(m);
}
UnityEditor.AssetDatabase.SaveAssets();
return "saplings removed " + removed + " kept " + kept + "; groves " + groves + " (" + groveTrees + " trees/shrubs, gaps " + gaps.Count + ", road angles " + roadAngles.Count + "); landmarks " + landmarks + "; slab clusters " + slabs +
    "; paint cells " + repainted + "; grass cells thickened " + thick + ", tall drifts " + drifts + ", flower cells " + flowers + "; trees now " + d.treeInstanceCount;
