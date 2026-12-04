// Prologue: the river's bank beside the road (the user, 2026-12-04: the river moved to hug the road "so it can be seen from the
// player's camera"; then "reshape the bank"). The road ran on a terrace 3-6 m above the water (the river can't rise above its lake),
// so beside the road the bank was a rock cut with a strip of water at the screen's foot. Between x -305 and -140 the road is brought
// down to ~2 m over the water: south of it a grassy bank to the water, north of it the ground easing back up to where it was over
// 12 m (a gentle rise the camera, which looks north, reads well). Only ever lowered; faded in and out at both ends.
// What stood on the lowered ground (props, story spots, markers, the handcart) goes down with it. Then the meadow is rebuilt (the
// road, river and groves on the new ground). Run once (it lowers from the ground as it finds it). Rebake the NavMesh afterwards.
var t = UnityEngine.GameObject.Find("Meadow Terrain").GetComponent<UnityEngine.Terrain>();
var d = t.terrainData; var o = t.transform.position; var size = d.size;
WorldFeature road = null; RiverFeature river = null;
foreach (var f in UnityEngine.Object.FindObjectsByType<WorldFeature>(UnityEngine.FindObjectsInactive.Include)) { if (f.name == "The Old Road (Meadow)") road = f; if (f.name == "River to the Forest") river = (RiverFeature)f; }
// The road's line and the river's level by x (sampled once).
var roadZ = new System.Collections.Generic.SortedList<int, float>();
for (float s = 0f; s <= 1f; s += 0.0005f) { var p = road.transform.TransformPoint((UnityEngine.Vector3)UnityEngine.Splines.SplineUtility.EvaluatePosition(road.Spline, s)); int k = UnityEngine.Mathf.RoundToInt(p.x); if (!roadZ.ContainsKey(k)) roadZ[k] = p.z; }
float RoadZ(float x) { int k = UnityEngine.Mathf.RoundToInt(x); for (int dk = 0; dk < 6; dk++) { if (roadZ.ContainsKey(k + dk)) return roadZ[k + dk]; if (roadZ.ContainsKey(k - dk)) return roadZ[k - dk]; } return 0f; }
var waterAt = new System.Collections.Generic.List<UnityEngine.Vector2>();
for (int i = 0; i < river.Spline.Count; i++) { var p = river.transform.TransformPoint((UnityEngine.Vector3)river.Spline[i].Position); waterAt.Add(new UnityEngine.Vector2(p.x, p.y)); }
float Water(float x) { for (int i = 0; i + 1 < waterAt.Count; i++) { var a = waterAt[i]; var b = waterAt[i + 1]; if (x >= a.x && x <= b.x) return UnityEngine.Mathf.Lerp(a.y, b.y, (x - a.x) / UnityEngine.Mathf.Max(0.01f, b.x - a.x)); } return 12.5f; }
const float X0 = -305f, X1 = -140f, Fade = 14f, Above = 1.3f, RoadHalf = 3.5f, Verge = 12f;
UnityEditor.Undo.RegisterCompleteObjectUndo(d, "River bank");
int hr = d.heightmapResolution; float cellX = size.x / (hr - 1), cellZ = size.z / (hr - 1);
int x0 = UnityEngine.Mathf.Clamp((int)((X0 - Fade - o.x) / cellX), 0, hr - 1), x1 = UnityEngine.Mathf.Clamp((int)((X1 + Fade - o.x) / cellX), 0, hr - 1);
int z0 = UnityEngine.Mathf.Clamp((int)((-40f - o.z) / cellZ), 0, hr - 1), z1 = UnityEngine.Mathf.Clamp((int)((45f - o.z) / cellZ), 0, hr - 1);
var h = d.GetHeights(x0, z0, x1 - x0 + 1, z1 - z0 + 1);
var before = (float[,])h.Clone();
int lowered = 0; float deepest = 0f;
for (int zi = 0; zi <= z1 - z0; zi++)
    for (int xi = 0; xi <= x1 - x0; xi++)
    {
        float x = o.x + (x0 + xi) * cellX, z = o.z + (z0 + zi) * cellZ;
        float w = UnityEngine.Mathf.SmoothStep(0f, 1f, UnityEngine.Mathf.InverseLerp(X0 - Fade, X0, x)) * (1f - UnityEngine.Mathf.SmoothStep(0f, 1f, UnityEngine.Mathf.InverseLerp(X1, X1 + Fade, x)));
        if (w <= 0f) continue;
        float s = z - RoadZ(x); // metres north of the road's middle
        if (s < -RoadHalf - 6f || s > RoadHalf + Verge) continue;
        float y = o.y + h[zi, xi] * size.y;
        float road = Water(x) + Above;
        float target;
        if (s < -RoadHalf) target = UnityEngine.Mathf.Lerp(Water(x) + 0.2f, road, UnityEngine.Mathf.InverseLerp(-RoadHalf - 6f, -RoadHalf, s)); // the bank down to the water
        else if (s <= RoadHalf) target = road;                                                                                                  // the road
        else target = UnityEngine.Mathf.Lerp(road, y, UnityEngine.Mathf.SmoothStep(0f, 1f, (s - RoadHalf) / Verge));                            // easing back up
        if (target >= y) continue;
        float ny = UnityEngine.Mathf.Lerp(y, target, w);
        h[zi, xi] = (ny - o.y) / size.y;
        lowered++; deepest = UnityEngine.Mathf.Max(deepest, y - ny);
    }
d.SetHeights(x0, z0, h);
// What stood on the ground there goes down with it: the topmost object near the old ground at its place.
float Old(float x, float z) { int xi = UnityEngine.Mathf.Clamp(UnityEngine.Mathf.RoundToInt((x - o.x) / cellX) - x0, 0, x1 - x0), zi = UnityEngine.Mathf.Clamp(UnityEngine.Mathf.RoundToInt((z - o.z) / cellZ) - z0, 0, z1 - z0); return o.y + before[zi, xi] * size.y; }
float New(float x, float z) => t.SampleHeight(new UnityEngine.Vector3(x, 0, z)) + o.y;
int moved = 0; var names = new System.Text.StringBuilder();
void Visit(UnityEngine.Transform tr)
{
    if (tr.GetComponent<UnityEngine.Terrain>() != null || tr.GetComponent<UnityEngine.Camera>() != null || tr.GetComponent<UnityEngine.Rendering.Volume>() != null) return;
    var p = tr.position;
    bool feature = tr.GetComponent<WorldFeature>() != null || tr.GetComponent<UnityEngine.Splines.SplineContainer>() != null;
    if (!feature && p.x > X0 - Fade && p.x < X1 + Fade && p.z > -40f && p.z < 45f && (p.x != 0f || p.z != 0f))
    {
        float was = Old(p.x, p.z), now = New(p.x, p.z);
        if (now < was - 0.02f && UnityEngine.Mathf.Abs(p.y - was) < 1.5f)
        {
            UnityEditor.Undo.RecordObject(tr, "River bank");
            tr.position = p + UnityEngine.Vector3.up * (now - was);
            moved++; if (names.Length < 400) names.Append(tr.name + " ");
            return;
        }
    }
    for (int i = 0; i < tr.childCount; i++) Visit(tr.GetChild(i));
}
foreach (var root in t.gameObject.scene.GetRootGameObjects()) Visit(root.transform);
foreach (var ter in new[] { t, UnityEngine.GameObject.Find("Raid Terrain").GetComponent<UnityEngine.Terrain>() }) WorldBuilder.RebuildTerrain(ter);
UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(t.gameObject.scene);
return "lowered " + lowered + " samples (deepest " + deepest.ToString("F1") + " m); moved down " + moved + ": " + names;
