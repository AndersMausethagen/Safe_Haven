using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>World Tools › Place's own shelves (World Tools review 2026-12-09, UX 7): Favourites the user stars (right-click
/// a picture) and the Recent ones picked to place, kept per user in EditorPrefs by the prefab's GUID.</summary>
public static class PlaceFavourites
{
    public const string FavouritesShelf = "★ Favourites";
    public const string RecentShelf = "Recent";
    private const string FavouritesKey = "SafeHaven.Place.Favourites";
    private const string RecentKey = "SafeHaven.Place.Recent";
    private const int RecentCount = 16;

    // Kept in memory: every picture asks on every repaint, and EditorPrefs reads the registry.
    private static readonly Dictionary<string, List<string>> cache = new Dictionary<string, List<string>>();

    private static List<string> Read(string key)
    {
        if (!cache.TryGetValue(key, out List<string> guids))
        {
            cache[key] = guids = EditorPrefs.GetString(key, "").Split('|').Where(guid => guid.Length > 0).ToList();
        }

        return new List<string>(guids);
    }

    /// <summary>Reads the shelves from EditorPrefs again (a test that put the user's own back).</summary>
    internal static void Forget()
    {
        cache.Clear();
        favouriteSet = null;
    }

    private static void Write(string key, IEnumerable<string> guids)
    {
        cache[key] = guids.ToList();
        favouriteSet = null;
        EditorPrefs.SetString(key, string.Join("|", cache[key]));
    }

    private static string Guid(GameObject prefab) =>
        prefab != null && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(prefab, out string guid, out long _) ? guid : null;

    private static HashSet<string> favouriteSet;

    /// <summary>Asked by every picture on every repaint: a set kept until the favourites change.</summary>
    public static bool IsFavourite(GameObject prefab)
    {
        string guid = Guid(prefab);
        favouriteSet ??= new HashSet<string>(Read(FavouritesKey));
        return guid != null && favouriteSet.Contains(guid);
    }

    /// <summary>By the catalogue's own path, without asking the asset database for the prefab's GUID.</summary>
    public static bool IsFavouritePath(string path)
    {
        favouriteSet ??= new HashSet<string>(Read(FavouritesKey));
        return !string.IsNullOrEmpty(path) && favouriteSet.Contains(AssetDatabase.AssetPathToGUID(path));
    }

    public static void Toggle(GameObject prefab)
    {
        string guid = Guid(prefab);
        if (guid == null)
        {
            return;
        }

        List<string> favourites = Read(FavouritesKey);
        if (!favourites.Remove(guid))
        {
            favourites.Add(guid);
        }

        Write(FavouritesKey, favourites);
    }

    /// <summary>The prefab was picked to place: first on the Recent shelf.</summary>
    public static void NoteUsed(GameObject prefab)
    {
        string guid = Guid(prefab);
        if (guid == null)
        {
            return;
        }

        List<string> recent = Read(RecentKey);
        recent.Remove(guid);
        recent.Insert(0, guid);
        Write(RecentKey, recent.Take(RecentCount));
    }

    /// <summary>The shelf's prefab GUIDs in their order (the latest first on Recent).</summary>
    public static List<string> Shelf(string shelf) => Read(shelf == RecentShelf ? RecentKey : FavouritesKey);

    public static bool IsShelf(string category) => category == FavouritesShelf || category == RecentShelf;
}
