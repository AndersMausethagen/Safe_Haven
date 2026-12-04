// Prologue: the meadow and forest terrains meet at x -100 without a step (PrologueMeadowTests' seam check). Where the ravine's walls
// and the river's banks cross the seam the two sides can be built a little apart (after River.cs narrowed the banks, 2026-12-04:
// up to 1.4 m over nine rows). The meadow's edge column takes the forest's height there, blended back over 5 samples. Re-runnable.
var m = UnityEngine.GameObject.Find("Meadow Terrain").GetComponent<UnityEngine.Terrain>(); var r = UnityEngine.GameObject.Find("Raid Terrain").GetComponent<UnityEngine.Terrain>();
var d = m.terrainData; int res = d.heightmapResolution; const int Blend = 5;
UnityEditor.Undo.RegisterCompleteObjectUndo(d, "Seam stitch");
var h = d.GetHeights(res - 1 - Blend, 0, Blend + 1, res);
int fixedRows = 0;
for (int row = 0; row < res; row++)
{
    float z = m.transform.position.z + row * d.size.z / (res - 1);
    float forest = r.SampleHeight(new UnityEngine.Vector3(r.transform.position.x, 0, z)) + r.transform.position.y;
    float edge = m.transform.position.y + h[row, Blend] * d.size.y;
    float diff = forest - edge;
    if (UnityEngine.Mathf.Abs(diff) < 0.02f) continue;
    for (int c = 0; c <= Blend; c++) h[row, c] += diff * (c / (float)Blend) / d.size.y;
    fixedRows++;
}
d.SetHeights(res - 1 - Blend, 0, h);
UnityEditor.EditorUtility.SetDirty(d);
return "stitched " + fixedRows + " rows";
