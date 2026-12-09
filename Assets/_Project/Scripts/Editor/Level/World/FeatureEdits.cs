using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Hand edits on World Builder objects that survive rebuilds (World Tools research item 2, after Unreal 5.8's PCG manual
/// editing). For a feature with Stable Spots on, each object it makes has a spot of its own, named at the end of the
/// object's name (" · L0:12:-4:0" for a layer, cell and spot; " · 3f2a9c1e:3:5" for a stage (its palette), knot span and
/// step). Removing it
/// (World: Select › Delete or Thin out), replacing it (World: Select › Replace) or moving, turning or resizing it (the
/// Move, Rotate and Scale tools; World: Select › Reapply or Drop) is written to the feature's <see cref="GeneratedEdits"/>,
/// and the builder applies the edits as it makes each spot (<see cref="Place"/>): a cleared spot keeps its room, so
/// nothing else grows into it; a moved one keeps its change from where the builder puts it, so it follows the line.
/// <para>The key lives in the name, not in a marker component: an added component would make every object look changed
/// to the rebuild (GeneratedObjects), replacing them all and losing their save ids.</para>
/// </summary>
[InitializeOnLoad]
public static class FeatureEdits
{
    /// <summary>Between an object's name and its spot.</summary>
    public const string Mark = " · ";

    static FeatureEdits()
    {
        Undo.postprocessModifications += OnModifications;
        ObjectChangeEvents.changesPublished += OnChanges;
        // Which spots stand, per feature, to tell a hand deletion from: taken when a scene opens and after each build.
        EditorApplication.delayCall += SnapshotAll;
        UnityEditor.SceneManagement.EditorSceneManager.sceneOpened += (_, __) => SnapshotAll();
        // An undo or redo puts objects back or takes them away: what stands is taken again then, so the change events it
        // sends afterwards find nothing missing (else an undone rebuild's spots would read as deleted by hand).
        Undo.undoRedoPerformed += SnapshotAll;
    }

    // ------------------------------------------------------------------ during a build (the builders call these)

    private static WorldFeature building;
    private static Dictionary<string, GeneratedEdits.Edit> buildingEdits;
    private static HashSet<string> seen;

    /// <summary>The feature's objects are about to be made: its edits by spot.</summary>
    public static void BeginBuild(WorldFeature feature)
    {
        building = feature;
        seen = new HashSet<string>();
        buildingEdits = new Dictionary<string, GeneratedEdits.Edit>();
        GeneratedEdits edits = feature != null ? feature.GetComponent<GeneratedEdits>() : null;
        if (edits != null)
        {
            // The build writes the poses it gave each spot: in the build's undo step, so undoing the build puts back the
            // poses the next hand move is measured from.
            Undo.RegisterCompleteObjectUndo(edits, "Build World");
            foreach (GeneratedEdits.Edit edit in edits.Edits)
            {
                buildingEdits[edit.key] = edit;
            }
        }
    }

    /// <summary>The feature's objects failed to be made: nothing of this build is kept (its partial spots would have
    /// counted as lost edits, and replaced what stands).</summary>
    public static void AbortBuild()
    {
        building = null;
        buildingEdits = null;
        seen = null;
    }

    /// <summary>The feature's objects are made: which spots were, for the Inspector's count of edits that no longer apply.</summary>
    public static void EndBuild()
    {
        GeneratedEdits edits = building != null ? building.GetComponent<GeneratedEdits>() : null;
        if (edits != null)
        {
            int lost = edits.Edits.Count(e => !seen.Contains(e.key)) - (edits.LastSeen != null ? edits.Edits.Count(e => !edits.LastSeen.Contains(e.key)) : 0);
            edits.LastSeen = seen;
            if (lost > 0)
            {
                Debug.LogWarning($"World Builder: {lost} hand edit(s) on {building.name} lost their spot (the shape changed there). " +
                                 "Undo the change to keep them, or clear them in its Inspector.", building);
            }
        }

        if (building != null && seen != null)
        {
            // What stands after this build: every spot it reached that is not kept clear.
            standing[building] = new HashSet<string>(seen.Where(k => !(buildingEdits.TryGetValue(k, out GeneratedEdits.Edit e) && e.excluded)));
        }

        building = null;
        buildingEdits = null;
        seen = null;
    }

    /// <summary>
    /// Makes the object for a spot the way <see cref="WorldScatter.Place"/> does, with the spot's hand edit: none when
    /// cleared (returns null; the caller still keeps its room), another prefab when replaced, the hand change on top of
    /// the builder's pose when moved. The object is named after its spot.
    /// </summary>
    public static GameObject Place(string key, ScatterPalette.Entry entry, Vector3 ground, Vector3 normal, Transform parent,
                                   System.Random random, float extraSink = 0f)
    {
        seen?.Add(key);
        GeneratedEdits.Edit edit = null;
        buildingEdits?.TryGetValue(key, out edit);
        if (edit != null && edit.excluded)
        {
            return null;
        }

        ScatterPalette.Entry use = entry;
        if (edit != null && edit.replacement != null)
        {
            use = new ScatterPalette.Entry
            {
                prefab = edit.replacement, weight = entry.weight, scale = entry.scale, alignToSlope = entry.alignToSlope,
                sink = entry.sink, randomYaw = entry.randomYaw,
            };
        }

        return Finish(WorldScatter.Place(use, ground, normal, parent, random, extraSink), use.prefab.name, key, edit);
    }

    /// <summary>
    /// Makes the object for a spot at an exact pose (a wall's piece, laid by its builder), with the spot's hand edit as
    /// <see cref="Place"/> does: none when cleared (null), another prefab at the same pose when replaced, the hand change
    /// on top when moved.
    /// </summary>
    /// <summary>A spot kept from the last build as it stands (not made again): counted as reached, so its hand edit is
    /// not reported lost. True when it has a hand move or replacement, which the builder must then leave as it is.</summary>
    public static bool KeptAsItStands(string key)
    {
        seen?.Add(key);
        return buildingEdits != null && buildingEdits.TryGetValue(key, out GeneratedEdits.Edit edit) && (edit.moved || edit.replacement != null);
    }

    public static GameObject PlaceAt(string key, GameObject prefab, Vector3 position, Quaternion rotation, Vector3 scale, Transform parent)
    {
        seen?.Add(key);
        GeneratedEdits.Edit edit = null;
        buildingEdits?.TryGetValue(key, out edit);
        if (edit != null && edit.excluded)
        {
            return null;
        }

        GameObject use = edit != null && edit.replacement != null ? edit.replacement : prefab;
        var made = (GameObject)PrefabUtility.InstantiatePrefab(use, parent);
        made.transform.SetPositionAndRotation(position, rotation);
        made.transform.localScale = scale;
        return Finish(made, use.name, key, edit);
    }

    /// <summary>
    /// A spot's object made and fitted by its builder (a cliff's piece, stood against the face): named for its spot, and its
    /// hand edit put on it as <see cref="Place"/> does: taken away when cleared (null), made as the other prefab at the same
    /// pose when replaced, the hand change on top when moved, its surface.
    /// </summary>
    public static GameObject Adopt(string key, GameObject made)
    {
        if (made == null)
        {
            return null;
        }

        seen?.Add(key);
        GeneratedEdits.Edit edit = null;
        buildingEdits?.TryGetValue(key, out edit);
        if (edit != null && edit.excluded)
        {
            Object.DestroyImmediate(made);
            return null;
        }

        GameObject source = PrefabUtility.GetCorrespondingObjectFromSource(made);
        if (edit != null && edit.replacement != null && edit.replacement != source)
        {
            var other = (GameObject)PrefabUtility.InstantiatePrefab(edit.replacement, made.transform.parent);
            other.transform.SetPositionAndRotation(made.transform.position, made.transform.rotation);
            other.transform.localScale = made.transform.localScale;
            Object.DestroyImmediate(made);
            made = other;
            source = edit.replacement;
        }

        return Finish(made, source != null ? source.name : made.name, key, edit);
    }

    private static GameObject Finish(GameObject made, string prefabName, string key, GeneratedEdits.Edit edit)
    {
        made.name = prefabName + Mark + key;
        if (edit != null && !string.IsNullOrEmpty(edit.surface))
        {
            PropSurfaces.Apply(made, edit.surface); // the surface chosen by hand, made again in it
        }

        if (edit != null)
        {
            Transform t = made.transform;
            edit.builtPosition = t.position;
            edit.builtRotation = t.rotation;
            edit.builtScale = t.lossyScale;
            edit.built = true;
            if (edit.moved)
            {
                SetWorld(t, Built(edit) * Matrix4x4.TRS(edit.position, edit.rotation, edit.scale));
            }
        }

        return made;
    }

    // ------------------------------------------------------------------ which objects are editable

    /// <summary>The feature and its spot when <paramref name="go"/> is an object a Stable Spots feature made; else nulls.</summary>
    public static (WorldFeature Feature, string Key) Owner(GameObject go)
    {
        if (go == null || !PrefabUtility.IsOutermostPrefabInstanceRoot(go))
        {
            return (null, null);
        }

        int mark = go.name.LastIndexOf(Mark, System.StringComparison.Ordinal);
        if (mark < 0)
        {
            return (null, null);
        }

        for (Transform t = go.transform.parent; t != null; t = t.parent)
        {
            if (t.name == WorldFeature.GeneratedName && t.parent != null && t.parent.TryGetComponent(out WorldFeature feature))
            {
                return feature.StableSpots ? (feature, go.name.Substring(mark + Mark.Length)) : (null, null);
            }
        }

        return (null, null);
    }

    public static bool IsEditable(GameObject go) => Owner(go).Feature != null;

    /// <summary>The objects of every Stable Spots feature in the scene (what World: Select can work on beside the props).</summary>
    public static List<GameObject> Editable(UnityEngine.SceneManagement.Scene scene)
    {
        var found = new List<GameObject>();
        foreach (WorldFeature feature in Object.FindObjectsByType<WorldFeature>(FindObjectsInactive.Include))
        {
            if (!feature.StableSpots || feature.gameObject.scene != scene)
            {
                continue;
            }

            Transform root = feature.GeneratedRoot(false);
            if (root == null)
            {
                continue;
            }

            var stack = new Stack<Transform>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                foreach (Transform child in stack.Pop())
                {
                    if (PrefabUtility.IsOutermostPrefabInstanceRoot(child.gameObject))
                    {
                        if (child.name.Contains(Mark))
                        {
                            found.Add(child.gameObject);
                        }
                    }
                    else
                    {
                        stack.Push(child);
                    }
                }
            }
        }

        return found;
    }

    // ------------------------------------------------------------------ recording

    private static GeneratedEdits.Edit EditFor(WorldFeature feature, string key)
    {
        GeneratedEdits edits = feature.GetComponent<GeneratedEdits>();
        if (edits == null)
        {
            edits = Undo.AddComponent<GeneratedEdits>(feature.gameObject);
        }

        Undo.RecordObject(edits, "Edit World Builder object");
        GeneratedEdits.Edit edit = edits.Edits.FirstOrDefault(e => e.key == key);
        if (edit == null)
        {
            edit = new GeneratedEdits.Edit { key = key };
            edits.Edits.Add(edit);
        }

        EditorUtility.SetDirty(edits);
        return edit;
    }

    /// <summary>A feature's own surface (WorldFeature › Surface) on its fresh objects, except where a hand surface was chosen
    /// for a spot (that one wins: it was made in it already). Returns how many changed.</summary>
    public static int ApplyFeatureSurface(WorldFeature feature, Transform root)
    {
        if (feature == null || root == null || string.IsNullOrEmpty(feature.Surface))
        {
            return 0;
        }

        GeneratedEdits edits = feature.GetComponent<GeneratedEdits>();
        List<BiomeSurfaces.Area> biomes = feature.Surface == PropSurfaces.FromBiome ? BiomeSurfaces.Areas(feature.gameObject.scene) : null;
        int changed = 0;
        foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
        {
            if (child == root || child.parent == null || child.GetComponent<Renderer>() == null && child.GetComponentInChildren<Renderer>(true) == null)
            {
                continue;
            }

            if (PrefabUtility.GetNearestPrefabInstanceRoot(child.gameObject) != child.gameObject)
            {
                continue; // one prop at a time, at its own root
            }

            string key = Owner(child.gameObject).Key;
            if (edits != null && key != null && edits.Edits.Any(e => e.key == key && !string.IsNullOrEmpty(e.surface)))
            {
                continue;
            }

            string surface = biomes != null ? BiomeSurfaces.At(biomes, child.position) : feature.Surface;
            changed += PropSurfaces.Apply(child.gameObject, surface) > 0 ? 1 : 0;
        }

        return changed;
    }

    /// <summary>The object was put in <paramref name="surface"/> by hand (World: Select): rebuilds make the spot's object in it
    /// (the review's A6: the next build put the as-made one back). False when it is no Stable Spots object.</summary>
    public static bool Surfaced(GameObject go, string surface)
    {
        (WorldFeature feature, string key) = Owner(go);
        if (feature == null)
        {
            return false;
        }

        GeneratedEdits.Edit edit = EditFor(feature, key);
        edit.surface = surface == PropSurfaces.AsMade ? null : surface;
        return true;
    }

    /// <summary>The object is about to be removed by hand: its spot stays clear through rebuilds. False when it is no
    /// Stable Spots object.</summary>
    public static bool Exclude(GameObject go)
    {
        (WorldFeature feature, string key) = Owner(go);
        return feature != null && Exclude(feature, key);
    }

    private static bool Exclude(WorldFeature feature, string key)
    {
        GeneratedEdits.Edit edit = EditFor(feature, key);
        edit.excluded = true;
        edit.replacement = null;
        edit.moved = false;
        return true;
    }

    /// <summary><paramref name="made"/> took the place of <paramref name="old"/> (same container): rebuilds make that
    /// prefab at the spot. <paramref name="made"/> is named after the spot.</summary>
    public static bool Replaced(GameObject old, GameObject made)
    {
        (WorldFeature feature, string key) = Owner(old);
        if (feature == null || made == null)
        {
            return false;
        }

        GeneratedEdits.Edit edit = EditFor(feature, key);
        GameObject source = PrefabUtility.GetCorrespondingObjectFromSource(made);
        edit.replacement = source != null ? source : made;
        made.name = edit.replacement.name + Mark + key;
        return true;
    }

    /// <summary>
    /// The object was moved, turned or resized by hand from <paramref name="before"/> (its world pose then): rebuilds
    /// put the same change on the builder's pose for the spot. The builder's pose is the one recorded at the spot's last
    /// build, or, for a spot never edited, where it stood before this change.
    /// </summary>
    public static bool Moved(GameObject go, Matrix4x4 before)
    {
        (WorldFeature feature, string key) = Owner(go);
        if (feature == null)
        {
            return false;
        }

        GeneratedEdits.Edit edit = EditFor(feature, key);
        if (edit.excluded)
        {
            return false;
        }

        if (!edit.built)
        {
            edit.builtPosition = before.GetColumn(3);
            edit.builtRotation = before.rotation;
            edit.builtScale = before.lossyScale;
            edit.built = true;
        }

        Matrix4x4 change = Built(edit).inverse * go.transform.localToWorldMatrix;
        edit.moved = true;
        edit.position = change.GetColumn(3);
        edit.rotation = change.rotation;
        edit.scale = change.lossyScale;
        return true;
    }

    private static Matrix4x4 Built(GeneratedEdits.Edit edit) => Matrix4x4.TRS(edit.builtPosition, edit.builtRotation, edit.builtScale);

    private static void SetWorld(Transform t, Matrix4x4 world)
    {
        t.SetPositionAndRotation(world.GetColumn(3), world.rotation);
        Vector3 scale = world.lossyScale;
        Vector3 parent = t.parent != null ? t.parent.lossyScale : Vector3.one;
        t.localScale = new Vector3(scale.x / parent.x, scale.y / parent.y, scale.z / parent.z);
    }

    /// <summary>Forgets the feature's hand edits: all, or only those whose spot the last build did not make (the shape
    /// changed there). Returns how many.</summary>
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
            if (edits.LastSeen == null)
            {
                return 0; // not built since the scene opened: unknown
            }

            edits.Edits.RemoveAll(e => !edits.LastSeen.Contains(e.key));
        }
        else
        {
            edits.Edits.Clear();
        }

        EditorUtility.SetDirty(edits);
        return before - edits.Edits.Count;
    }

    /// <summary>How many hand edits the feature has, and how many of them the last build found no spot for (-1: unknown).</summary>
    public static (int Count, int Unmatched) Count(WorldFeature feature)
    {
        GeneratedEdits edits = feature != null ? feature.GetComponent<GeneratedEdits>() : null;
        if (edits == null)
        {
            return (0, 0);
        }

        return (edits.Edits.Count, edits.LastSeen == null ? -1 : edits.Edits.Count(e => !edits.LastSeen.Contains(e.key)));
    }

    // ------------------------------------------------------------------ the Move, Rotate and Scale tools

    private static readonly Dictionary<Transform, Matrix4x4> movedFrom = new Dictionary<Transform, Matrix4x4>();
    private static int moveGroup;

    /// <summary>A Stable Spots object moved, turned or resized by hand (not by a build): recorded once the change has
    /// settled (after the drag, and after Stick to Ground set it down).</summary>
    private static UndoPropertyModification[] OnModifications(UndoPropertyModification[] modifications)
    {
        if (WorldBuilder.Building || EditorApplication.isPlayingOrWillChangePlaymode)
        {
            return modifications;
        }

        foreach (UndoPropertyModification modification in modifications)
        {
            PropertyModification changed = modification.previousValue;
            if (!(changed?.target is Transform t) || !changed.propertyPath.StartsWith("m_Local", System.StringComparison.Ordinal)
                || movedFrom.ContainsKey(t) || !IsEditable(t.gameObject))
            {
                continue;
            }

            movedFrom[t] = Before(t, modifications);
            if (movedFrom.Count == 1)
            {
                moveGroup = Undo.GetCurrentGroup();
                EditorApplication.delayCall += RecordMoves;
            }
        }

        return modifications;
    }

    /// <summary>The object's world pose before this change: its local pose now with the values the change recorded put back.</summary>
    private static Matrix4x4 Before(Transform t, UndoPropertyModification[] modifications)
    {
        Vector3 position = t.localPosition, scale = t.localScale;
        Quaternion rotation = t.localRotation;
        foreach (UndoPropertyModification m in modifications)
        {
            PropertyModification p = m.previousValue;
            if (p?.target != t || !float.TryParse(p.value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v))
            {
                continue;
            }

            switch (p.propertyPath)
            {
                case "m_LocalPosition.x": position.x = v; break;
                case "m_LocalPosition.y": position.y = v; break;
                case "m_LocalPosition.z": position.z = v; break;
                case "m_LocalRotation.x": rotation.x = v; break;
                case "m_LocalRotation.y": rotation.y = v; break;
                case "m_LocalRotation.z": rotation.z = v; break;
                case "m_LocalRotation.w": rotation.w = v; break;
                case "m_LocalScale.x": scale.x = v; break;
                case "m_LocalScale.y": scale.y = v; break;
                case "m_LocalScale.z": scale.z = v; break;
            }
        }

        Matrix4x4 parent = t.parent != null ? t.parent.localToWorldMatrix : Matrix4x4.identity;
        return parent * Matrix4x4.TRS(position, rotation.normalized, scale);
    }

    private static void RecordMoves()
    {
        if (GUIUtility.hotControl != 0)
        {
            EditorApplication.delayCall += RecordMoves; // still dragging: once it is let go
            return;
        }

        foreach (KeyValuePair<Transform, Matrix4x4> moved in movedFrom.ToList())
        {
            if (moved.Key != null)
            {
                Moved(moved.Key.gameObject, moved.Value);
            }
        }

        movedFrom.Clear();
        // The edit and the move are one undo step: one Ctrl+Z takes both back (else the first took only the edit, and the
        // next rebuild threw the move away while it still looked moved).
        Undo.CollapseUndoOperations(moveGroup);
    }

    // ------------------------------------------------------------------ the Delete key, the Hierarchy, Ctrl+D

    // The spots standing per Stable Spots feature, as last seen (after a build, a scene opening, or the last change).
    private static readonly Dictionary<WorldFeature, HashSet<string>> standing = new Dictionary<WorldFeature, HashSet<string>>();

    private static void SnapshotAll()
    {
        standing.Clear(); // features deleted since are dropped with it
        foreach (WorldFeature feature in Object.FindObjectsByType<WorldFeature>(FindObjectsInactive.Include))
        {
            if (feature.StableSpots)
            {
                standing[feature] = StandingKeys(feature);
            }
        }
    }

    /// <summary>The spots that have an object under the feature's Generated objects now.</summary>
    private static HashSet<string> StandingKeys(WorldFeature feature)
    {
        var keys = new HashSet<string>();
        Transform root = feature.GeneratedRoot(false);
        if (root == null)
        {
            return keys;
        }

        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            string key = Owner(t.gameObject).Key;
            if (key != null)
            {
                keys.Add(key);
            }
        }

        return keys;
    }

    /// <summary>The Stable Spots feature whose Generated objects hold this object (the Generated root itself or a
    /// container under it); null for anything else (the feature's own object, other objects).</summary>
    private static WorldFeature FeatureUnder(Object parent)
    {
        Transform t = parent is GameObject go ? go.transform : null;
        for (; t != null; t = t.parent)
        {
            if (t.name == WorldFeature.GeneratedName && t.parent != null && t.parent.TryGetComponent(out WorldFeature feature))
            {
                return feature.StableSpots ? feature : null;
            }
        }

        return null;
    }

    /// <summary>
    /// Objects removed or added by hand outside World: Select. A Stable Spots object deleted (the Delete key, the
    /// Hierarchy) clears its spot, in the same undo step: the spots its feature had standing and no longer has. A copy
    /// made under a feature's Generated objects (Ctrl+D), which the next rebuild would remove, moves to Level Props with
    /// the hand-placed props.
    /// </summary>
    private static void OnChanges(ref ObjectChangeEventStream stream)
    {
        if (WorldBuilder.Building || EditorApplication.isPlayingOrWillChangePlaymode)
        {
            return;
        }

        var touched = new HashSet<WorldFeature>();
        var destroyedUnder = new Dictionary<WorldFeature, int>();
        for (int i = 0; i < stream.length; i++)
        {
            ObjectChangeKind kind = stream.GetEventType(i);
            if (kind == ObjectChangeKind.DestroyGameObjectHierarchy)
            {
                stream.GetDestroyGameObjectHierarchyEvent(i, out DestroyGameObjectHierarchyEventArgs destroyed);
                WorldFeature feature = FeatureUnder(EditorUtility.EntityIdToObject(destroyed.parentEntityId));
                if (feature != null)
                {
                    touched.Add(feature);
                    destroyedUnder.TryGetValue(feature, out int count);
                    destroyedUnder[feature] = count + 1;
                }
            }
            else if (kind == ObjectChangeKind.CreateGameObjectHierarchy)
            {
                stream.GetCreateGameObjectHierarchyEvent(i, out CreateGameObjectHierarchyEventArgs created);
                if (EditorUtility.EntityIdToObject(created.entityId) is GameObject go && go != null)
                {
                    // Back under a feature (an undone deletion): its spot stands again.
                    WorldFeature feature = go.transform.parent != null ? FeatureUnder(go.transform.parent.gameObject) : null;
                    if (feature != null)
                    {
                        touched.Add(feature);
                    }

                    MoveCopyOut(go);
                }
            }
        }

        foreach (WorldFeature key in standing.Keys.Where(f => f == null).ToList())
        {
            standing.Remove(key); // features deleted since
        }

        foreach (WorldFeature feature in touched)
        {
            HashSet<string> now = StandingKeys(feature);
            if (standing.TryGetValue(feature, out HashSet<string> before))
            {
                List<string> gone = before.Where(k => !now.Contains(k)).ToList();
                destroyedUnder.TryGetValue(feature, out int deleted);
                // Only as many spots as objects were deleted here. More missing than that means the record was stale (an
                // undo, a build it did not see) or a whole container went: nothing is cleared on a guess.
                bool trustworthy = gone.Count > 0 && gone.Count <= deleted;
                if (gone.Count > 0 && !trustworthy)
                {
                    Debug.LogWarning($"World Builder: {gone.Count} spot(s) of {feature.name} went missing but only {deleted} deletion(s) were seen: " +
                                     "not counted as cleared by hand (use World: Select › Delete to clear spots).", feature);
                }

                if (trustworthy)
                {
                    int group = Undo.GetCurrentGroup();
                    foreach (string key in gone)
                    {
                        Exclude(feature, key);
                    }

                    Undo.CollapseUndoOperations(group);
                }
            }

            standing[feature] = now;
        }
    }

    /// <summary>A name that is no spot of the feature: no key, or a key Unity changed (Ctrl+D adds " (1)").</summary>
    private static bool IsCopyName(string name)
    {
        int mark = name.LastIndexOf(Mark, System.StringComparison.Ordinal);
        return mark < 0 || name.Substring(mark + Mark.Length).Contains(" ");
    }

    private static void MoveCopyOut(GameObject go)
    {
        if (!IsCopyName(go.name))
        {
            return; // its spot's own object (a build made it, or an undone delete brought it back)
        }

        for (Transform t = go.transform.parent; t != null; t = t.parent)
        {
            if (t.name != WorldFeature.GeneratedName || t.parent == null || !t.parent.TryGetComponent(out WorldFeature feature))
            {
                continue;
            }

            if (!feature.StableSpots)
            {
                return;
            }

            Transform props = PrefabPlacer.PropsFolder(go.scene, true);
            if (props == null)
            {
                return;
            }

            int group = Undo.GetCurrentGroup();
            Undo.SetTransformParent(go.transform, props, true, "Move copy to Level Props");
            int mark = go.name.IndexOf(Mark, System.StringComparison.Ordinal);
            if (mark >= 0)
            {
                Undo.RecordObject(go, "Move copy to Level Props");
                go.name = go.name.Substring(0, mark);
            }

            Undo.CollapseUndoOperations(group);
            Debug.Log($"World Builder: the copy {go.name} moved to {props.name} (the next rebuild of {feature.name} would have removed it).", go);
            return;
        }
    }
}

/// <summary>Random numbers of a spot's own (Stable Spots): the same for the same seed and spot in every session, so a
/// spot is made the same way on every rebuild whatever happens elsewhere.</summary>
public static class SpotRandom
{
    /// <summary>A stable hash of a name (FNV-1a; string.GetHashCode may differ between runs).</summary>
    public static int Hash(string text)
    {
        unchecked
        {
            uint hash = 2166136261;
            foreach (char c in text)
            {
                hash = (hash ^ c) * 16777619;
            }

            return (int)hash;
        }
    }

    public static System.Random For(int seed, int a, int b, int c)
    {
        unchecked
        {
            uint h = 2166136261;
            foreach (int v in new[] { seed, a, b, c })
            {
                h = (h ^ (uint)v) * 16777619;
                h ^= h >> 15;
                h *= 2246822519;
            }

            return new System.Random((int)(h ^ (h >> 13)));
        }
    }
}
