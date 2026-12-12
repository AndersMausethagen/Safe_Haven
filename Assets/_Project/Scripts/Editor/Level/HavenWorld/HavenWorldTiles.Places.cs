using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

/// <summary>
/// What stands by the world's ways on its tiles, under "World Places": the map's places and the scenes beside its paths, a mark at each
/// boundary stone and fork with the signs before it, and the known sources of the raids' Traces, with the rules the portal asks by. It
/// stands on the ground as the ways and the water left it, so it is laid after them and goes with them. Nothing is stood on the
/// Haven's own tile (it stays as it is until the Haven moves over, step 5); creatures and what is gathered are step 6.
/// </summary>
public static partial class HavenWorldTiles
{
    public const string PlacesName = "World Places";

    private static string StandPlaces(HavenWorldMap map, Terrain haven, Scene scene)
    {
        List<Terrain> terrains = WorldTerrains(scene, haven).ToList();
        Vector3 Ground(Vector2 at)
        {
            foreach (Terrain terrain in terrains)
            {
                Vector3 corner = terrain.GetPosition(), size = terrain.terrainData.size;
                if (at.x >= corner.x && at.y >= corner.z && at.x < corner.x + size.x && at.y < corner.z + size.z)
                {
                    return new Vector3(at.x, corner.y + terrain.SampleHeight(new Vector3(at.x, 0f, at.y)), at.y);
                }
            }

            return new Vector3(at.x, haven.GetPosition().y, at.y);
        }

        GameObject Stand(GameObject prefab, Transform parent, string name, Vector2 at, float turn)
        {
            if (prefab == null || map.KeepsHaven(at))
            {
                return null;
            }

            var made = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            made.name = name;
            made.transform.SetPositionAndRotation(Ground(at), Quaternion.Euler(0f, turn, 0f));
            // Each part on the ground where it stands, as the Haven's own places are stood.
            foreach (Transform part in made.transform)
            {
                Vector3 position = part.position;
                position.y = Ground(new Vector2(position.x, position.z)).y + part.localPosition.y;
                part.position = position;
            }

            return made;
        }

        var root = new GameObject(PlacesName).transform;
        root.SetParent(haven.transform.parent, false);
        Transform Group(string name)
        {
            var group = new GameObject(name).transform;
            group.SetParent(root, false);
            return group;
        }

        int places = 0, scenes = 0, signs = 0, stones = 0, sources = 0;
        Transform under = Group("Places");
        foreach (HavenWorldPlan.Poi place in map.Places.Where(place => !map.Todays.ContainsKey(place)))
        {
            places += Stand(place.Rule.prefab, under, place.Rule.name, place.At, place.Turn) != null ? 1 : 0;
        }

        under = Group("Boundary Stones");
        // The Haven's parts have their stones from the atlas, stood by the game (TerritorySpawner).
        foreach ((int land, Vector2 at) in map.Stones.Where(stone => !map.OfTheHaven(stone.land)))
        {
            stones += Stand(map.Recipe.stoneLook, under, $"Stone of {map.LandName(land)}", at, 0f) != null ? 1 : 0;
        }

        under = Group("Signs");
        foreach (HavenWorldMap.WaySign sign in map.Signs)
        {
            List<GameObject> looks = sign.Fore ? map.Land(sign.Land).foreSigns : map.Land(sign.Land).forkMarks;
            signs += Stand(looks[sign.Kind], under, sign.Fore ? "Before the Fork" : "Fork", sign.At, sign.Turn) != null ? 1 : 0;
        }

        under = Group("Scenes");
        foreach (HavenWorldPlan.Placed small in map.Scenes)
        {
            GameObject prefab = map.Land(small.Set).trailScenes[small.Kind];
            scenes += Stand(prefab, under, prefab != null ? prefab.name : "", small.At, small.Turn) != null ? 1 : 0;
        }

        under = Group("Trace Sources");
        foreach (HavenWorldMap.Source source in map.Sources)
        {
            if (!map.KeepsHaven(source.At))
            {
                GameObject look = Stand(source.Rule.look, under, source.Rule.name, source.At, source.Turn);
                StandFind(source, look, Ground, under);
                sources++;
            }
        }

        if (map.Recipe.raidWays.Count > 0)
        {
            // One set in the scene (RaidTraceRules.Current is whichever was enabled last): the loop test's, or an older one, goes.
            foreach (RaidTraceRules old in haven.gameObject.scene.GetRootGameObjects().SelectMany(each => each.GetComponentsInChildren<RaidTraceRules>(true)).ToList())
            {
                UnityEngine.Object.DestroyImmediate(old);
            }

            var rules = new GameObject("Raid Trace Rules").AddComponent<RaidTraceRules>();
            rules.transform.SetParent(root, false);
            CopyRules(map.Recipe, rules);
        }

        string ring = map.RemakesHaven ? "; " + StandRing(map, haven, scene, Ground) : "";
        return $"stood: {places} places, {stones} boundary stones, {signs} signs, {scenes} scenes, {sources} Trace sources{ring}";
    }

    // The thing to take, at the side of its look that faces the road (the look itself stays when it is taken).
    private static void StandFind(HavenWorldMap.Source source, GameObject look, System.Func<Vector2, Vector3> ground, Transform parent)
    {
        Vector2 forward = HavenWorldPlan.Dir(source.Turn), at = source.At;
        if (look != null)
        {
            Bounds bounds = default;
            foreach (Renderer drawn in look.GetComponentsInChildren<Renderer>())
            {
                if (bounds.size == Vector3.zero)
                {
                    bounds = drawn.bounds;
                }
                else
                {
                    bounds.Encapsulate(drawn.bounds);
                }
            }

            at += forward * (Mathf.Abs(forward.x) * bounds.extents.x + Mathf.Abs(forward.y) * bounds.extents.z + 0.3f);
        }

        var go = new GameObject(source.Rule.trace.DisplayName, typeof(Interactable), typeof(LandFind));
        go.transform.SetParent(parent, false);
        go.transform.position = ground(at) + Vector3.up * 0.1f;
        var data = new SerializedObject(go.GetComponent<LandFind>());
        data.FindProperty("id").stringValue = "source." + source.Rule.trace.Id;
        data.FindProperty("title").stringValue = source.Rule.name;
        data.FindProperty("verb").stringValue = source.Rule.verb;
        data.FindProperty("item").objectReferenceValue = source.Rule.trace;
        data.FindProperty("renews").boolValue = true;
        data.FindProperty("takenLine").stringValue = source.Rule.takenLine;
        data.ApplyModifiedPropertiesWithoutUndo();
    }

    /// <summary>The recipe's rules on a scene's component.</summary>
    internal static void CopyRules(HavenWorldMapRecipe recipe, RaidTraceRules rules)
    {
        var data = new SerializedObject(rules);
        data.FindProperty("waysReplaceTheWard").boolValue = recipe.waysReplaceTheWard;
        SerializedProperty raids = data.FindProperty("raids");
        raids.arraySize = recipe.raidWays.Count;
        for (int i = 0; i < recipe.raidWays.Count; i++)
        {
            RaidTraceRules.Entry from = recipe.raidWays[i];
            SerializedProperty to = raids.GetArrayElementAtIndex(i), imprints = to.FindPropertyRelative("imprints");
            to.FindPropertyRelative("raid").objectReferenceValue = from.raid;
            to.FindPropertyRelative("whereToLook").stringValue = from.whereToLook;
            imprints.arraySize = from.imprints.Count;
            for (int k = 0; k < from.imprints.Count; k++)
            {
                imprints.GetArrayElementAtIndex(k).FindPropertyRelative("tier").intValue = from.imprints[k].tier;
                imprints.GetArrayElementAtIndex(k).FindPropertyRelative("until").objectReferenceValue = from.imprints[k].until;
            }
        }

        data.ApplyModifiedPropertiesWithoutUndo();
    }
}
