// An old farmstead in the Haven's south meadow (world review 2026-12-04, designer P2 "an old farm landscape" and P1 "walls ... the
// height becomes a line"). The middle ring has almost no shelf lips (its slopes are the ring stream's valley sides), and only this
// open meadow south of the portal takes fields (a search of 85-200 m for flat, dry ground clear of roads, groves, ponds and places),
// so the walls went with the farm as its boundary. In the Haven's TerrainData only (the scene untouched):
// - two mown hay fields in old grey skigard (gaps where it fell, a gate gap), hesjer full of hay in rows, mown stubble in strips;
// - clearance cairns at the field edges, a ruined barn foundation by the west field, a fieldstone boundary wall running north-west
//   along the slope;
// - all of them painted kinds from OldFarmKit.cs that the player gathers away (stone, sticks), like the Haven's boulders.
// The trees, shrubs and small stones inside the fields and under the new pieces are removed; the new ones are added at the end of the
// tree list, and Resources/Terrain Tree Remaps.asset carries every save's felled trees and gathered rocks over (both the saves from
// before 2026-12-04 and those since). A new piece that stands on a saved building is cleared when the save loads (TerrainTreeMemory).
// Run once (it guards against a second run).
var terrain = UnityEngine.GameObject.Find("Safe Haven Terrain").GetComponent<UnityEngine.Terrain>();
var d = terrain.terrainData; var o = terrain.transform.position; var size = d.size;
UnityEngine.GameObject P(string n) { var g = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>("Assets/_Project/Art/Haven/Old Farm/" + n + ".prefab"); if (g == null) throw new System.Exception("missing " + n); return g; }
var protos = new System.Collections.Generic.List<UnityEngine.TreePrototype>(d.treePrototypes);
foreach (var tp in protos) if (tp.prefab != null && tp.prefab.name == "Hesje") return "already run: the Haven has hesjer";
int Proto(string n) { var pf = P(n); protos.Add(new UnityEngine.TreePrototype { prefab = pf }); return protos.Count - 1; }
int skigard = Proto("Old Skigard"), hesje = Proto("Hesje"), wallA = Proto("Old Fieldstone Wall"), wallB = Proto("Old Dry Stone Wall"), cairn = Proto("Clearance Cairn"), founding = Proto("Foundation Stone");
UnityEditor.Undo.RegisterCompleteObjectUndo(d, "Haven farm");
float H(float x, float z) => d.GetInterpolatedHeight((x - o.x) / size.x, (z - o.z) / size.z) + o.y;
float S(float x, float z) => d.GetSteepness((x - o.x) / size.x, (z - o.z) / size.z);
var rnd = new System.Random(41204);
float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
// Where nothing may stand: streams, still water, roads.
var wet = new System.Collections.Generic.List<UnityEngine.Vector3>();
foreach (var rf in UnityEngine.Object.FindObjectsByType<RiverFeature>(UnityEngine.FindObjectsInactive.Exclude))
    for (float s0 = 0; s0 <= 1; s0 += 0.002f) { var p0 = rf.transform.TransformPoint((UnityEngine.Vector3)UnityEngine.Splines.SplineUtility.EvaluatePosition(rf.Spline, s0)); wet.Add(new UnityEngine.Vector3(p0.x, p0.z, rf.Width * 0.5f + rf.BankWidth + 2f)); }
int aw = d.alphamapWidth; var al = d.GetAlphamaps(0, 0, aw, aw);
int Lay(string n) { for (int k = 0; k < d.terrainLayers.Length; k++) if (d.terrainLayers[k].name == n) return k; return -1; }
int lPath = Lay("Haven Path");
bool Free(float x, float z)
{
    if (S(x, z) > 16f) return false;
    if (WaterSurface.TryFind(new UnityEngine.Vector3(x, H(x, z), z), 1.5f, out _)) return false;
    foreach (var w in wet) if ((x - w.x) * (x - w.x) + (z - w.y) * (z - w.y) < w.z * w.z) return false;
    int ax = UnityEngine.Mathf.Clamp((int)((x - o.x) / size.x * aw), 0, aw - 1), az = UnityEngine.Mathf.Clamp((int)((z - o.z) / size.z * aw), 0, aw - 1);
    return al[az, ax, lPath] < 0.5f;
}
var added = new System.Collections.Generic.List<UnityEngine.TreeInstance>();
var keepClear = new System.Collections.Generic.List<UnityEngine.Vector3>(); // x, z, radius: old trees and stones removed round each
void Add(int proto, float x, float z, float yawDeg, float width, float height, float clear)
{
    added.Add(new UnityEngine.TreeInstance
    {
        prototypeIndex = proto,
        position = new UnityEngine.Vector3((x - o.x) / size.x, (H(x, z) - o.y) / size.y, (z - o.z) / size.z),
        rotation = yawDeg * UnityEngine.Mathf.Deg2Rad, widthScale = width, heightScale = height,
        color = UnityEngine.Color.white, lightmapColor = UnityEngine.Color.white
    });
    keepClear.Add(new UnityEngine.Vector3(x, z, clear));
}
float Yaw(UnityEngine.Vector2 dir) => UnityEngine.Mathf.Atan2(dir.x, dir.y) * UnityEngine.Mathf.Rad2Deg; // a model whose length is its local Z
// A run of pieces from a to b, each `step` long; `alongX`: the model's length is its local X (skigard, hesje).
int Run(int proto, UnityEngine.Vector2 a, UnityEngine.Vector2 b, float step, bool alongX, float fallen, float jitter, float hMin, float hMax)
{
    var dir = (b - a); float len = dir.magnitude; dir /= len; int n = UnityEngine.Mathf.Max(1, UnityEngine.Mathf.RoundToInt(len / step)); int placed = 0;
    for (int i = 0; i < n; i++)
    {
        var c = a + dir * (len * (i + 0.5f) / n);
        if (rnd.NextDouble() < fallen || !Free(c.x, c.y)) continue;
        float yaw = Yaw(dir) + (alongX ? -90f : 0f) + R(-jitter, jitter);
        Add(proto, c.x, c.y, yaw, R(0.97f, 1.03f), R(hMin, hMax), step * 0.6f);
        placed++;
    }
    return placed;
}
// ---- the fields (centre, half sizes along the field's own axes, its yaw) ----
var fields = new[] { (c: new UnityEngine.Vector2(10f, -195f), half: new UnityEngine.Vector2(19f, 13f), yaw: 4f, gate: 0),
                     (c: new UnityEngine.Vector2(48f, -197f), half: new UnityEngine.Vector2(15f, 12f), yaw: -6f, gate: 2) };
UnityEngine.Vector2 Field(int f, float u, float v)
{
    float a = fields[f].yaw * UnityEngine.Mathf.Deg2Rad; var right = new UnityEngine.Vector2(UnityEngine.Mathf.Cos(a), -UnityEngine.Mathf.Sin(a)); var fwd = new UnityEngine.Vector2(UnityEngine.Mathf.Sin(a), UnityEngine.Mathf.Cos(a));
    return fields[f].c + right * u + fwd * v;
}
bool InField(int f, float x, float z, float margin)
{
    float a = fields[f].yaw * UnityEngine.Mathf.Deg2Rad; var p = new UnityEngine.Vector2(x, z) - fields[f].c;
    float u = p.x * UnityEngine.Mathf.Cos(a) - p.y * UnityEngine.Mathf.Sin(a), v = p.x * UnityEngine.Mathf.Sin(a) + p.y * UnityEngine.Mathf.Cos(a);
    return UnityEngine.Mathf.Abs(u) < fields[f].half.x + margin && UnityEngine.Mathf.Abs(v) < fields[f].half.y + margin;
}
int fence = 0, racks = 0, walls = 0, cairns = 0, stones = 0;
for (int f = 0; f < fields.Length; f++)
{
    var hx = fields[f].half.x; var hz = fields[f].half.y;
    var corners = new[] { Field(f, -hx, -hz), Field(f, hx, -hz), Field(f, hx, hz), Field(f, -hx, hz) };
    for (int side = 0; side < 4; side++)
    {
        var a = corners[side]; var b = corners[(side + 1) % 4];
        if (side == fields[f].gate)
        {
            // A gate gap in the middle of this side.
            var mid = (a + b) * 0.5f; var dir = (b - a).normalized;
            fence += Run(skigard, a, mid - dir * 2.2f, 4f, true, 0.12f, 3f, 0.92f, 1.05f);
            fence += Run(skigard, mid + dir * 2.2f, b, 4f, true, 0.12f, 3f, 0.92f, 1.05f);
        }
        else fence += Run(skigard, a, b, 4f, true, 0.12f, 3f, 0.92f, 1.05f);
    }
    // Hesjer in rows along the field.
    int rows = f == 0 ? 3 : 2;
    for (int r = 0; r < rows; r++)
    {
        float v = UnityEngine.Mathf.Lerp(-hz * 0.55f, hz * 0.55f, rows == 1 ? 0.5f : r / (float)(rows - 1)) + R(-1.5f, 1.5f);
        float u0 = R(-hx * 0.6f, -hx * 0.2f); int segs = f == 0 ? 3 : 2;
        for (int s = 0; s < segs; s++)
        {
            if (rnd.NextDouble() < 0.2) continue; // a stretch not hung this year
            var c = Field(f, u0 + s * 7.25f + 3.6f, v);
            if (!Free(c.x, c.y)) continue;
            Add(hesje, c.x, c.y, fields[f].yaw + R(-1.5f, 1.5f), 1f, R(0.95f, 1.05f), 4.5f);
            racks++;
        }
    }
    // Clearance cairns at the edges, outside the fence.
    int nc = f == 0 ? 3 : 2;
    for (int k = 0; k < nc; k++)
    {
        float t = R(-0.8f, 0.8f); int side = rnd.Next(4);
        var p = side == 0 ? Field(f, t * hx, -hz - 2.5f) : side == 1 ? Field(f, hx + 2.5f, t * hz) : side == 2 ? Field(f, t * hx, hz + 2.5f) : Field(f, -hx - 2.5f, t * hz);
        if (!Free(p.x, p.y)) continue;
        Add(cairn, p.x, p.y, R(0f, 360f), R(1.4f, 1.9f), R(2f, 2.8f), 2f);
        cairns++;
    }
}
// The old barn's foundation west of the west field: an 8 x 6 m rectangle of stones, a corner fallen in, the doorway open.
{
    var c = Field(0, -fields[0].half.x - 9f, 2f); float a = (fields[0].yaw + 8f) * UnityEngine.Mathf.Deg2Rad;
    var right = new UnityEngine.Vector2(UnityEngine.Mathf.Cos(a), -UnityEngine.Mathf.Sin(a)); var fwd = new UnityEngine.Vector2(UnityEngine.Mathf.Sin(a), UnityEngine.Mathf.Cos(a));
    var pts = new[] { c - right * 4f - fwd * 3f, c + right * 4f - fwd * 3f, c + right * 4f + fwd * 3f, c - right * 4f + fwd * 3f };
    for (int side = 0; side < 4; side++)
    {
        var p0 = pts[side]; var p1 = pts[(side + 1) % 4]; var dir = (p1 - p0); float len = dir.magnitude; dir /= len;
        for (float s = 0.6f; s < len; s += 1.25f)
        {
            if (side == 0 && UnityEngine.Mathf.Abs(s - len * 0.5f) < 1.3f) continue;      // the doorway
            if (side == 1 && s > len * 0.6f && rnd.NextDouble() < 0.6) continue;           // fallen in
            var p = p0 + dir * s + new UnityEngine.Vector2(R(-0.1f, 0.1f), R(-0.1f, 0.1f));
            if (!Free(p.x, p.y)) continue;
            Add(founding, p.x, p.y, Yaw(dir) + R(-8f, 8f), R(1.2f, 1.45f), R(0.9f, 1.3f), 1f);
            stones++;
        }
    }
    // Two stones tumbled inside.
    for (int k = 0; k < 2; k++) { var p = c + right * R(-2.5f, 2.5f) + fwd * R(-2f, 2f); Add(founding, p.x, p.y, R(0f, 360f), R(1.1f, 1.3f), R(0.7f, 1f), 1f); stones++; }
}
// The boundary wall: from the west field's north-west corner, north-west along the slope, ~60 m, broken in places.
{
    var start = Field(0, -fields[0].half.x - 1.5f, fields[0].half.y + 1.5f);
    var heading = new UnityEngine.Vector2(-0.75f, 0.66f).normalized;
    var p = start;
    for (int i = 0; i < 26; i++)
    {
        // Bend with the ground: keep to the contour where the slope allows (turn towards level going).
        var side = new UnityEngine.Vector2(heading.y, -heading.x);
        float hl = H(p.x + heading.x * 3f + side.x, p.y + heading.y * 3f + side.y), hr = H(p.x + heading.x * 3f - side.x, p.y + heading.y * 3f - side.y), h0 = H(p.x, p.y);
        float turn = UnityEngine.Mathf.Clamp((UnityEngine.Mathf.Abs(hr - h0) - UnityEngine.Mathf.Abs(hl - h0)) * 8f, -8f, 8f);
        heading = (UnityEngine.Quaternion.Euler(0, 0, turn) * new UnityEngine.Vector3(heading.x, heading.y, 0f));
        heading = new UnityEngine.Vector2(heading.x, heading.y).normalized;
        var next = p + heading * 2.8f; var mid = (p + next) * 0.5f;
        bool gap = UnityEngine.Mathf.PerlinNoise(i * 0.35f, 7.7f) < 0.2f;
        if (!gap && Free(mid.x, mid.y))
        {
            Add(rnd.NextDouble() < 0.75 ? wallA : wallB, mid.x, mid.y, Yaw(heading) + R(-4f, 4f), R(0.98f, 1.08f), R(0.85f, 1.1f), 1.6f);
            walls++;
        }
        else if (gap && rnd.NextDouble() < 0.5) { Add(cairn, mid.x + R(-1f, 1f), mid.y + R(-1f, 1f), R(0f, 360f), R(0.8f, 1.1f), R(0.8f, 1.2f), 1f); }
        p = next;
    }
}
// ---- take away the old trees, shrubs and small stones in the fields and under the new pieces; then add the new ones ----
var before = d.treeInstances;
var kept = new System.Collections.Generic.List<UnityEngine.TreeInstance>(before.Length + added.Count);
var newIndex = new int[before.Length]; int removed = 0;
for (int i = 0; i < before.Length; i++)
{
    var ti = before[i]; float x = o.x + ti.position.x * size.x, z = o.z + ti.position.z * size.z;
    bool gone = false;
    for (int f = 0; f < fields.Length && !gone; f++) if (InField(f, x, z, 2.5f)) gone = true;
    if (!gone) foreach (var k in keepClear) if ((x - k.x) * (x - k.x) + (z - k.y) * (z - k.y) < k.z * k.z) { gone = true; break; }
    if (gone) { newIndex[i] = -1; removed++; continue; }
    newIndex[i] = kept.Count; kept.Add(ti);
}
int keptCount = kept.Count;
kept.AddRange(added);
d.treePrototypes = protos.ToArray();
d.SetTreeInstances(kept.ToArray(), true);
d.RefreshPrototypes();
// ---- the fields' ground: mown stubble in strips, no tall grass or flowers, short grass thinned ----
var a2 = d.GetAlphamaps(0, 0, aw, aw);
int lMeadow = Lay("Haven Meadow"), lDamp = Lay("Damp Earth"), lLush = Lay("Haven Lush Moss");
int painted = 0;
var bb = new UnityEngine.Bounds(new UnityEngine.Vector3(fields[0].c.x, 0, fields[0].c.y), UnityEngine.Vector3.zero);
foreach (var fd in fields) bb.Encapsulate(new UnityEngine.Bounds(new UnityEngine.Vector3(fd.c.x, 0, fd.c.y), new UnityEngine.Vector3(60, 0, 60)));
int ax0 = (int)((bb.min.x - o.x) / size.x * aw), ax1 = (int)((bb.max.x - o.x) / size.x * aw), az0 = (int)((bb.min.z - o.z) / size.z * aw), az1 = (int)((bb.max.z - o.z) / size.z * aw);
for (int zi = az0; zi <= az1; zi++)
    for (int xi = ax0; xi <= ax1; xi++)
    {
        float x = o.x + (xi + 0.5f) / aw * size.x, z = o.z + (zi + 0.5f) / aw * size.z;
        for (int f = 0; f < fields.Length; f++)
        {
            float n = (UnityEngine.Mathf.PerlinNoise(x * 0.6f, z * 0.6f) - 0.5f) * 1.2f;
            if (!InField(f, x, z, -0.6f + n)) continue;
            float a = fields[f].yaw * UnityEngine.Mathf.Deg2Rad; var p = new UnityEngine.Vector2(x, z) - fields[f].c;
            float v = p.x * UnityEngine.Mathf.Sin(a) + p.y * UnityEngine.Mathf.Cos(a);
            float strip = 0.5f + 0.5f * UnityEngine.Mathf.Sin(v / 1.7f * UnityEngine.Mathf.PI);
            float straw = 0.16f + strip * strip * 0.3f + UnityEngine.Mathf.PerlinNoise(x * 0.15f + 5f, z * 0.15f) * 0.1f;
            for (int l = 0; l < d.terrainLayers.Length; l++) a2[zi, xi, l] *= 0.25f;
            a2[zi, xi, lMeadow] += 0.75f * (1f - straw) * 0.8f; a2[zi, xi, lLush] += 0.75f * (1f - straw) * 0.2f; a2[zi, xi, lDamp] += 0.75f * straw;
            painted++;
            break;
        }
    }
d.SetAlphamaps(0, 0, a2);
int dr = d.detailResolution; var names = new System.Collections.Generic.List<string>();
int dx0 = (int)((bb.min.x - o.x) / size.x * dr), dz0 = (int)((bb.min.z - o.z) / size.z * dr), dw = (int)(bb.size.x / size.x * dr), dh = (int)(bb.size.z / size.z * dr);
int mown = 0;
for (int pI = 0; pI < d.detailPrototypes.Length; pI++)
{
    var dp = d.detailPrototypes[pI]; string nm = dp.prototype != null ? dp.prototype.name : (dp.prototypeTexture != null ? dp.prototypeTexture.name : "?");
    bool tall = nm.Contains("Tall") || nm.Contains("Flower") || nm.Contains("Fern") || nm.Contains("Heather") || nm.Contains("Bluebell") || nm.Contains("Buttercup") || nm.Contains("Parsley") || nm.Contains("Clover") == false && nm.Contains("Grass") == false;
    names.Add(nm + (tall ? "(cut)" : "(thin)"));
    var layer = d.GetDetailLayer(dx0, dz0, dw, dh, pI);
    for (int zi = 0; zi < dh; zi++)
        for (int xi = 0; xi < dw; xi++)
        {
            float x = o.x + (dx0 + xi + 0.5f) / dr * size.x, z = o.z + (dz0 + zi + 0.5f) / dr * size.z;
            bool inside = false; for (int f = 0; f < fields.Length; f++) if (InField(f, x, z, -0.4f)) inside = true;
            if (!inside) continue;
            layer[zi, xi] = tall ? 0 : (layer[zi, xi] * 2) / 3; mown++;
        }
    d.SetDetailLayer(dx0, dz0, pI, layer);
}
// ---- the remaps: saves since 2026-12-04 (130,835 trees) and those from before (through the remap made that day) ----
const string remapPath = "Assets/_Project/Resources/Terrain Tree Remaps.asset";
var remaps = UnityEditor.AssetDatabase.LoadAssetAtPath<TerrainTreeRemaps>(remapPath);
int newCount = kept.Count;
var fresh = new System.Collections.Generic.List<TerrainTreeRemaps.Remap>();
foreach (var rm in remaps.Remaps)
{
    if (rm.terrain != d) { fresh.Add(rm); continue; }
    if (rm.toCount != before.Length) continue; // older chains end here too: rebuilt below
    var composed = new int[rm.newIndexOf.Length];
    for (int i = 0; i < composed.Length; i++) composed[i] = rm.newIndexOf[i] < 0 ? -1 : newIndex[rm.newIndexOf[i]];
    fresh.Add(new TerrainTreeRemaps.Remap { terrain = d, fromCount = rm.fromCount, toCount = newCount, newIndexOf = composed });
}
fresh.Add(new TerrainTreeRemaps.Remap { terrain = d, fromCount = before.Length, toCount = newCount, newIndexOf = newIndex });
remaps.Remaps.Clear(); remaps.Remaps.AddRange(fresh);
UnityEditor.EditorUtility.SetDirty(remaps);
UnityEditor.EditorUtility.SetDirty(d);
UnityEditor.AssetDatabase.SaveAssets();
return "fence " + fence + ", hesjer " + racks + ", walls " + walls + ", cairns " + cairns + ", foundation stones " + stones + "; removed " + removed + "; trees " + before.Length + " -> " + newCount + "; remaps " + fresh.Count + "; painted " + painted + ", mown cells " + mown + "; details " + string.Join(", ", names);
