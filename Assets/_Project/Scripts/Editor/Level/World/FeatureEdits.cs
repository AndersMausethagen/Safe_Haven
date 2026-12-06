using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Hand edits on World Builder objects that survive rebuilds (World Tools research item 2, after Unreal 5.8's PCG manual
/// editing). Removing (World: Select › Delete or Thin out), replacing (World: Select › Replace) or moving (the Move,
/// Rotate and Scale tools, World: Select › Reapply or Drop) an object a feature made is written to the feature's
/// <see cref="GeneratedEdits"/>; every rebuild makes the objects again and then applies the edits.
/// <para>An edit is keyed by where the builder put the object: the path of containers under the feature's Generated
/// root, the prefab and its spot on the ground (to 10 cm). The builder is seeded, so an unchanged stretch makes the same
/// objects in the same spots and the edits find them; where the shape changed they no longer match (counted on the
/// feature, and cleared from its Inspector).</para>
/// </summary>
[InitializeOnLoad]
public static class FeatureEdits
{
    private const float Near = 0.01f;

    // Recording Move-tool edits waits for stable keys (the builders' shared random stream moves every object when one
    // knot moves): until then only World: Select records, through the opt-in below.
    internal static void ListenForMoves() => Undo.postprocessModifications += OnModifications;

    /// <summary>The feature and its Generated root when <paramref name="go"/> is one of the objects a feature made (a
    /// prefab instance under its Generated root); else nulls.</summary>
    public static (WorldFeature Feature, Transform Root) Owner(GameObject go)
    {
        if (go == null || !PrefabUtility.IsOutermostPrefabInstanceRoot(go))
        {
            return (null, null);
        }

        for (Transform t = go.transform.parent; t != null; t = t.parent)
        {
            if (t.name == WorldFeature.GeneratedName && t.parent != null && t.parent.TryGetComponent(out WorldFeature feature))
            {
                return (feature, t);
            }
        }

        return (null, null);
    }

    public static bool IsGenerated(GameObject go) => Owner(go).Feature != null;

    private static string PathOf(Transform t, Transform root)
    {
        var names = new List<string>();
        for (Transform p = t.parent; p != null && p != root; p = p.parent)
        {
            names.Add(p.name);
        }

        names.Reverse();
        return string.Join("/", names);
    }

    private static string Guid(GameObject go)
    {
        string path = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(go);
        return string.IsNullOrEmpty(path) ? go.name : AssetDatabase.AssetPathToGUID(path);
    }

    /// <summary>Where the builder put an object: its container path, prefab and spot (local x and z to 10 cm).</summary>
    public static string Key(Transform t, Transform root, Vector3 localPosition) =>
        $"{PathOf(t, root)}|{Guid(t.gameObject)}|{Mathf.RoundToInt(localPosition.x * 10f)}|{Mathf.RoundToInt(localPosition.z * 10f)}";

    /// <summary>The edit that already covers this live object (found by where it stands now), if any.</summary>
    private static GeneratedEdits.Edit EditAt(GeneratedEdits edits, Transform t, Transform root, Vector3 localPosition)
    {
        if (edits == null)
        {
            return null;
        }

        string path = PathOf(t, root) + "|";
        return edits.Edits.FirstOrDefault(e => !e.excluded && (e.moved || e.replacement != null)
                                               && e.key.StartsWith(path, System.StringComparison.Ordinal)
                                               && (e.position - localPosition).sqrMagnitude < Near * Near)
               ?? edits.Edits.FirstOrDefault(e => e.key == Key(t, root, localPosition));
    }

    private static GeneratedEdits.Edit EditFor(WorldFeature feature, Transform t, Transform root, Vector3 localPosition)
    {
        GeneratedEdits edits = feature.GetComponent<GeneratedEdits>();
        if (edits == null)
        {
            edits = Undo.AddComponent<GeneratedEdits>(feature.gameObject);
        }

        Undo.RecordObject(edits, "Edit World Builder object");
        GeneratedEdits.Edit edit = EditAt(edits, t, root, localPosition);
        if (edit == null)
        {
            edit = new GeneratedEdits.Edit { key = Key(t, root, localPosition) };
            edits.Edits.Add(edit);
        }

        EditorUtility.SetDirty(edits);
        return edit;
    }

    // ------------------------------------------------------------------ recording

    /// <summary>The object is about to be removed by hand: it stays removed through rebuilds. False when it is no
    /// World Builder object.</summary>
    public static bool Exclude(GameObject go)
    {
        (WorldFeature feature, Transform root) = Owner(go);
        if (feature == null)
        {
            return false;
        }

        GeneratedEdits.Edit edit = EditFor(feature, go.transform, root, go.transform.localPosition);
        edit.excluded = true;
        edit.replacement = null;
        edit.moved = false;
        return true;
    }

    /// <summary><paramref name="made"/> took the place of <paramref name="old"/> (both in the same container): rebuilds
    /// make it as that prefab, at its pose.</summary>
    public static bool Replaced(GameObject old, GameObject made)
    {
        (WorldFeature feature, Transform root) = Owner(old);
        if (feature == null || made == null)
        {
            return false;
        }

        GeneratedEdits.Edit edit = EditFor(feature, old.transform, root, old.transform.localPosition);
        edit.replacement = PrefabUtility.GetCorrespondingObjectFromSource(made);
        Pose(edit, made.transform);
        return true;
    }

    /// <summary>The object was moved, turned or resized by hand from <paramref name="before"/> (its local position then):
    /// rebuilds put it where it is now.</summary>
    public static bool Moved(GameObject go, Vector3 before)
    {
        (WorldFeature feature, Transform root) = Owner(go);
        if (feature == null)
        {
            return false;
        }

        GeneratedEdits.Edit edit = EditFor(feature, go.transform, root, before);
        if (edit.excluded)
        {
            return false;
        }

        Pose(edit, go.transform);
        return true;
    }

    private static void Pose(GeneratedEdits.Edit edit, Transform t)
    {
        edit.moved = true;
        edit.position = t.localPosition;
        edit.rotation = t.localRotation;
        edit.scale = t.localScale;
    }

    /// <summary>Forgets the feature's hand edits (the next build makes everything as the builder would).</summary>
    public static int Clear(WorldFeature feature, bool onlyUnmatched)
    {
        GeneratedEdits edits = feature != null ? feature.GetComponent<GeneratedEdits>() : null;
        if (edits == null)
        {
            return 0;
        }

        Undo.RecordObject(edits, "Clear hand edits");
        int before = edits.Edits.Count;
        if (onlyUnmatched)
        {
            HashSet<string> live = LiveKeys(feature);
            edits.Edits.RemoveAll(e => !live.Contains(e.key));
        }
        else
        {
            edits.Edits.Clear();
        }

        edits.Unmatched = 0;
        EditorUtility.SetDirty(edits);
        return before - edits.Edits.Count;
    }

    private static HashSet<string> LiveKeys(WorldFeature feature)
    {
        var keys = new HashSet<string>();
        GeneratedEdits edits = feature.GetComponent<GeneratedEdits>();
        Transform root = feature.GeneratedRoot(false);
        if (root == null)
        {
            return keys;
        }

        foreach (Transform t in Instances(root))
        {
            GeneratedEdits.Edit edit = EditAt(edits, t, root, t.localPosition);
            keys.Add(edit != null ? edit.key : Key(t, root, t.localPosition));
        }

        // Removed ones have no live object; they still match while their spot is still made (unknown until a build).
        foreach (GeneratedEdits.Edit e in edits != null ? edits.Edits.Where(e => e.excluded) : Enumerable.Empty<GeneratedEdits.Edit>())
        {
            keys.Add(e.key);
        }

        return keys;
    }

    // ------------------------------------------------------------------ applying (after each build of a feature's objects)

    /// <summary>The feature's hand edits on the objects just made under <paramref name="root"/>. Returns how many applied.</summary>
    public static int Apply(WorldFeature feature, Transform root)
    {
        GeneratedEdits edits = feature.GetComponent<GeneratedEdits>();
        if (edits == null || edits.Edits.Count == 0 || root == null)
        {
            return 0;
        }

        var byKey = new Dictionary<string, GeneratedEdits.Edit>();
        foreach (GeneratedEdits.Edit e in edits.Edits)
        {
            byKey[e.key] = e;
        }

        int applied = 0;
        foreach (Transform t in Instances(root))
        {
            if (!byKey.TryGetValue(Key(t, root, t.localPosition), out GeneratedEdits.Edit edit))
            {
                continue;
            }

            applied++;
            if (edit.excluded)
            {
                Undo.DestroyObjectImmediate(t.gameObject);
                continue;
            }

            Transform target = t;
            if (edit.replacement != null)
            {
                var made = (GameObject)PrefabUtility.InstantiatePrefab(edit.replacement, t.gameObject.scene);
                Undo.RegisterCreatedObjectUndo(made, "Build World");
                made.transform.SetParent(t.parent, false);
                made.transform.SetSiblingIndex(t.GetSiblingIndex());
                made.transform.localPosition = t.localPosition;
                made.transform.localRotation = t.localRotation;
                made.transform.localScale = t.localScale;
                Undo.DestroyObjectImmediate(t.gameObject);
                target = made.transform;
            }

            if (edit.moved)
            {
                target.localPosition = edit.position;
                target.localRotation = edit.rotation;
                target.localScale = edit.scale;
            }
        }

        edits.Unmatched = edits.Edits.Count - applied;
        return applied;
    }

    /// <summary>The objects a feature made: the prefab instances under its Generated root (inside containers too).</summary>
    private static List<Transform> Instances(Transform root)
    {
        var found = new List<Transform>();
        var stack = new Stack<Transform>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            foreach (Transform child in stack.Pop())
            {
                if (PrefabUtility.IsOutermostPrefabInstanceRoot(child.gameObject))
                {
                    found.Add(child);
                }
                else
                {
                    stack.Push(child);
                }
            }
        }

        return found;
    }

    // ------------------------------------------------------------------ the Move, Rotate and Scale tools

    private static readonly Dictionary<Transform, Vector3> movedFrom = new Dictionary<Transform, Vector3>();

    /// <summary>A World Builder object moved, turned or resized by hand (not by a build): remembered once the change has
    /// settled (after the drag, and after Stick to Ground set it down).</summary>
    private static UndoPropertyModification[] OnModifications(UndoPropertyModification[] modifications)
    {
        if (WorldBuilder.Building || EditorApplication.isPlayingOrWillChangePlaymode)
        {
            return modifications;
        }

        foreach (UndoPropertyModification modification in modifications)
        {
            PropertyModification before = modification.previousValue;
            if (!(before?.target is Transform t) || !before.propertyPath.StartsWith("m_Local", System.StringComparison.Ordinal)
                || movedFrom.ContainsKey(t) || !IsGenerated(t.gameObject))
            {
                continue;
            }

            // Its local position before this change: the current one with the axes the change recorded put back.
            Vector3 from = t.localPosition;
            foreach (UndoPropertyModification m in modifications)
            {
                PropertyModification p = m.previousValue;
                if (p?.target == t && float.TryParse(p.value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v))
                {
                    if (p.propertyPath == "m_LocalPosition.x") from.x = v;
                    else if (p.propertyPath == "m_LocalPosition.y") from.y = v;
                    else if (p.propertyPath == "m_LocalPosition.z") from.z = v;
                }
            }

            movedFrom[t] = from;
            if (movedFrom.Count == 1)
            {
                EditorApplication.delayCall += RecordMoves;
            }
        }

        return modifications;
    }

    private static void RecordMoves()
    {
        if (GUIUtility.hotControl != 0)
        {
            EditorApplication.delayCall += RecordMoves; // still dragging: once it is let go
            return;
        }

        foreach (KeyValuePair<Transform, Vector3> moved in movedFrom.ToList())
        {
            if (moved.Key != null)
            {
                Moved(moved.Key.gameObject, moved.Value);
            }
        }

        movedFrom.Clear();
    }
}
