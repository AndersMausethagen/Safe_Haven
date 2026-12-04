// Prologue: what stood where the river now runs (River.cs, 2026-12-04: the river hugs the road 6.5-10 m to its south). The third
// running horse started at (-191,-12) and the third boar ran to (-272,-13): both now in the water. The horse starts on the road's
// south edge, the boar runs to the near bank. Idempotent (sets the places).
UnityEngine.Transform Child(string parent, string n) { var p = UnityEngine.GameObject.Find(parent); if (p == null) throw new System.Exception("no " + parent); foreach (var t in p.GetComponentsInChildren<UnityEngine.Transform>(true)) if (t.name == n) return t; throw new System.Exception("no " + n); }
var meadow = UnityEngine.GameObject.Find("Meadow Terrain").GetComponent<UnityEngine.Terrain>();
float Ground(float x, float z) => meadow.SampleHeight(new UnityEngine.Vector3(x, 0, z)) + meadow.transform.position.y;
var sb = new System.Text.StringBuilder();
void Move(UnityEngine.Transform t, float x, float z) { UnityEditor.Undo.RecordObject(t, "River-side spots"); var was = t.position; t.position = new UnityEngine.Vector3(x, Ground(x, z), z); sb.Append(t.name + " " + was.ToString("F0") + " -> " + t.position.ToString("F0") + "; "); }
Move(Child("Running Animals", "Running Horse 2"), -195f, -7f);
Move(Child("Prologue Meadow", "Running Boar 2 Goes To"), -281f, -1.5f);
UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(meadow.gameObject.scene);
return sb.ToString();
