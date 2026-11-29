using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Painted trees and rocks that can be felled or gathered (TerrainTreeFelling, TerrainNodeHarvesting) collide through small collider
/// tiles of their own instead of the terrain's collider. A TerrainCollider only notices that a painted tree was hidden (scale 0) when
/// it is rebuilt whole, which takes 90-470 ms on the Haven's 132,000 trees (measured 2026-11-29), so every felled tree and gathered
/// rock went on blocking, unseen (the user: "minable stones ... don't lose their collision after being mined").
/// <para>
/// On the terrain's runtime copy (RuntimeTerrain), those kinds are drawn from copies of their prefabs without colliders, and the
/// terrain collider is rebuilt once as the place comes up. Their colliders live on tiles of <see cref="TileSize"/> metres: a
/// TerrainCollider each, its own ground sunk far under the world and no Terrain to draw it, holding only those trees and rocks as the terrain
/// holds them. A thing hidden or shown again (<see cref="SetSolid"/>) or grown (<see cref="Refit"/>) changes its tile's copy, and the
/// tile alone is rebuilt at the frame's end (a hundred-odd trees, not 130,000). Each standing one also gave a GameObject collider
/// of its own in a first try: 68,000 of them took 15 s to make. Tiles are TerrainColliders, so code that asks "is this the terrain"
/// still finds them so; code that reads a prototype's prefab for its parts asks <see cref="Source"/> for the original.
/// </para>
/// Added by TerrainTreeFelling and TerrainNodeHarvesting when they look at a terrain (<see cref="Ensure"/>); nothing to set up.
/// </summary>
[DisallowMultipleComponent]
public sealed class PaintedColliders : MonoBehaviour
{
    /// <summary>Metres a collider tile spans.</summary>
    public const float TileSize = 64f;

    // How far under the terrain a tile's own ground lies.
    private const float Sunk = 1000f;

    private sealed class Tile
    {
        public TerrainCollider Collider;
        public TerrainData Data;
        public readonly List<TreeInstance> Building = new List<TreeInstance>();
        public bool Dirty;
    }

    // The original prefab of each collider-less copy made here.
    private static readonly Dictionary<GameObject, GameObject> sources = new Dictionary<GameObject, GameObject>();

    private readonly Dictionary<long, Tile> tiles = new Dictionary<long, Tile>();
    private readonly List<Tile> dirty = new List<Tile>();
    private Terrain terrain;
    private TerrainData builtFor;
    private int builtCount;
    // Per prototype of the terrain: its prototype on the tiles, or -1 when it collides through the terrain (or not at all).
    private int[] tilePrototype = new int[0];
    private TreePrototype[] tilePrototypes = new TreePrototype[0];
    // Per painted thing: its tile and its index there (null: none).
    private Tile[] tileOf = new Tile[0];
    private int[] localOf = new int[0];
    private Transform holder;
    private Transform templates;

    /// <summary>How many painted things collide through the tiles here.</summary>
    public int Count { get; private set; }

    /// <summary>How many collider tiles there are.</summary>
    public int TileCount => tiles.Count;

    // The tiles' colliders, to tell them from a terrain's own.
    private static readonly HashSet<Collider> tileColliders = new HashSet<Collider>();

    /// <summary>True for a collider tile's (a painted tree's or rock's), not a terrain's ground.</summary>
    public static bool IsTile(Collider collider) => collider != null && tileColliders.Contains(collider);

    /// <summary>The prefab a painted prototype was made from: its own when it wasn't copied here.</summary>
    public static GameObject Source(GameObject prefab) => prefab != null && sources.TryGetValue(prefab, out GameObject original) ? original : prefab;

    /// <summary>
    /// Gives the painted trees and rocks of <paramref name="terrain"/> that can be felled or gathered their collider tiles, once for its
    /// data (again for trees added since, or for new data). Null when the terrain paints none.
    /// </summary>
    public static PaintedColliders Ensure(Terrain terrain)
    {
        // A raid map lays its woods in over several frames, changing the trees and prototypes as it goes: made once it is done.
        if (terrain == null || terrain.terrainData == null || RaidMap.IsSettingUp)
        {
            return terrain != null && terrain.TryGetComponent(out PaintedColliders waiting) ? waiting : null;
        }

        if (!terrain.TryGetComponent(out PaintedColliders painted))
        {
            if (!PaintsAny(terrain.terrainData))
            {
                return null;
            }

            painted = terrain.gameObject.AddComponent<PaintedColliders>();
            painted.terrain = terrain;
        }

        painted.Build();
        return painted;
    }

    /// <summary>Painted thing <paramref name="index"/> collides as it stands now on the terrain (call after showing or hiding it there),
    /// or not at all (<paramref name="solid"/> false: hidden, or drawn by a stand-in with colliders of its own).</summary>
    public void SetSolid(int index, bool solid)
    {
        if (!Has(index))
        {
            return;
        }

        Tile tile = tileOf[index];
        TreeInstance mine = tile.Data.GetTreeInstance(localOf[index]);
        TreeInstance now = terrain.terrainData.GetTreeInstance(index);
        float width = solid ? now.widthScale : 0f;
        float height = solid ? now.heightScale : 0f;
        if (Mathf.Approximately(mine.widthScale, width) && Mathf.Approximately(mine.heightScale, height))
        {
            return;
        }

        mine.widthScale = width;
        mine.heightScale = height;
        tile.Data.SetTreeInstance(localOf[index], mine);
        MarkDirty(tile);
    }

    /// <summary>Painted thing <paramref name="index"/> changed its size on the terrain (a sapling grew): its collider follows.</summary>
    public void Refit(int index) => SetSolid(index, true);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        sources.Clear();
        tileColliders.Clear();
    }

    private bool Has(int index) =>
        builtFor != null && builtFor == terrain.terrainData && index >= 0 && index < builtCount && tileOf[index] != null;

    private static bool PaintsAny(TerrainData data)
    {
        foreach (TreePrototype prototype in data.treePrototypes)
        {
            if (IsSolidKind(Source(prototype.prefab)))
            {
                return true;
            }
        }

        return false;
    }

    // Felled or gathered, and solid.
    private static bool IsSolidKind(GameObject prefab) =>
        prefab != null && (prefab.GetComponent<ChoppableTree>() != null || TerrainNodeHarvesting.IsGatherable(prefab)) && HasSolid(prefab);

    private static bool HasSolid(GameObject prefab)
    {
        foreach (Collider part in prefab.GetComponentsInChildren<Collider>(true))
        {
            if (part.enabled && !part.isTrigger)
            {
                return true;
            }
        }

        return false;
    }

    private void Awake()
    {
        terrain = GetComponent<Terrain>();
    }

    // Each tile changed this frame rebuilt once: a TerrainCollider takes in a change to its trees only when it is switched on again.
    private void LateUpdate()
    {
        if (dirty.Count == 0)
        {
            return;
        }

        foreach (Tile tile in dirty)
        {
            tile.Dirty = false;
            if (tile.Collider != null)
            {
                tile.Collider.enabled = false;
                tile.Collider.enabled = true;
            }
        }

        dirty.Clear();
    }

    private void OnDestroy()
    {
        if (templates != null)
        {
            foreach (Transform copy in templates)
            {
                sources.Remove(copy.gameObject);
            }
        }

        DestroyTiles();
    }

    private void MarkDirty(Tile tile)
    {
        if (!tile.Dirty)
        {
            tile.Dirty = true;
            dirty.Add(tile);
        }
    }

    private void Build()
    {
        TerrainData data = terrain.terrainData;
        if (data == builtFor && data.treeInstanceCount == builtCount)
        {
            return;
        }

        if (data == builtFor && data.treeInstanceCount > builtCount && tilePrototype.Length == data.treePrototypes.Length && StillSwapped(data))
        {
            // Trees added since (a sapling planted): theirs too.
            AddFrom(builtCount, false);
            return;
        }

        var took = System.Diagnostics.Stopwatch.StartNew();
        DestroyTiles();
        // A remembered place's stones become gatherable first (PaintedGatheringSettings), so they are solid kinds here too.
        PaintedGatheringSettings.Apply(terrain);
        data = terrain.terrainData;
        if (!RuntimeTerrain.IsCopy(data))
        {
            RuntimeTerrain.Own(terrain);
            data = terrain.terrainData;
        }

        TreePrototype[] prototypes = data.treePrototypes;
        tilePrototype = new int[prototypes.Length];
        var onTiles = new List<TreePrototype>();
        bool swapped = false;
        for (int p = 0; p < prototypes.Length; p++)
        {
            tilePrototype[p] = -1;
            GameObject original = Source(prototypes[p].prefab);
            if (!IsSolidKind(original))
            {
                continue;
            }

            tilePrototype[p] = onTiles.Count;
            onTiles.Add(new TreePrototype { prefab = original, bendFactor = prototypes[p].bendFactor });
            if (prototypes[p].prefab == original)
            {
                prototypes[p].prefab = CopyWithoutColliders(original);
                swapped = true;
            }
        }

        tilePrototypes = onTiles.ToArray();
        if (swapped)
        {
            data.treePrototypes = prototypes;
            // Once, as the place comes up: the terrain lets go of the colliders those kinds had in it.
            if (terrain.TryGetComponent(out TerrainCollider ground) && ground.enabled)
            {
                ground.enabled = false;
                ground.enabled = true;
            }
        }

        builtFor = data;
        builtCount = 0;
        Count = 0;
        tileOf = new Tile[0];
        localOf = new int[0];
        AddFrom(0, true);
        Debug.Log($"[PaintedColliders] {terrain.name}: {Count} painted trees and rocks collide on {tiles.Count} tiles of their own, in {took.ElapsedMilliseconds} ms.");
    }

    // Every kind on the tiles still drawn from its collider-less copy: prototypes set again on the same data (a map laying itself out)
    // put the originals back, colliders and all, and then everything is made again.
    private bool StillSwapped(TerrainData data)
    {
        TreePrototype[] prototypes = data.treePrototypes;
        for (int p = 0; p < prototypes.Length && p < tilePrototype.Length; p++)
        {
            if (tilePrototype[p] >= 0 && (prototypes[p].prefab == null || !sources.ContainsKey(prototypes[p].prefab)))
            {
                return false;
            }
        }

        return true;
    }

    private GameObject CopyWithoutColliders(GameObject original)
    {
        foreach (KeyValuePair<GameObject, GameObject> made in sources)
        {
            if (made.Value == original && made.Key != null && templates != null && made.Key.transform.parent == templates)
            {
                return made.Key;
            }
        }

        if (templates == null)
        {
            var kept = new GameObject("Painted Prototypes");
            kept.SetActive(false);
            kept.transform.SetParent(transform, false);
            templates = kept.transform;
        }

        GameObject copy = Instantiate(original, templates);
        // Its name is the prefab's: a planted tree is saved by its prototype's name (PlantedTrees).
        copy.name = original.name;
        foreach (Collider part in copy.GetComponentsInChildren<Collider>(true))
        {
            DestroyImmediate(part);
        }

        if (copy.GetComponentInChildren<Collider>(true) != null)
        {
            // Something on it needs its collider (RequireComponent): the terrain would keep that one, and it would block when hidden.
            Debug.LogWarning($"[PaintedColliders] {original.name} keeps a collider in its painted copy (another part requires it): it still blocks once felled or gathered.", original);
        }

        sources[copy] = original;
        return copy;
    }

    // The things from index `from` on, onto their tiles: all at once as the place comes up (`whole`), else one by one (a sapling).
    private void AddFrom(int from, bool whole)
    {
        TerrainData data = terrain.terrainData;
        int count = data.treeInstanceCount;
        System.Array.Resize(ref tileOf, count);
        System.Array.Resize(ref localOf, count);
        // All of them copied once as the place comes up; one by one for a sapling (a copy of every tree is 5 MB on the Haven).
        TreeInstance[] trees = whole ? data.treeInstances : null;
        Vector3 size = data.size;
        Vector3 origin = terrain.GetPosition();
        var touched = new List<Tile>();
        for (int i = from; i < count; i++)
        {
            TreeInstance tree = whole ? trees[i] : data.GetTreeInstance(i);
            int kind = tree.prototypeIndex >= 0 && tree.prototypeIndex < tilePrototype.Length ? tilePrototype[tree.prototypeIndex] : -1;
            if (kind < 0)
            {
                continue;
            }

            Vector3 at = origin + Vector3.Scale(tree.position, size);
            Tile tile = TileAt(at, size.y, origin.y, out Vector3 corner);
            // As it stands on the terrain (a hidden one at scale 0, so it collides with nothing until it is shown again), at its height
            // in the world over the tile's sunken ground.
            TreeInstance copy = tree;
            copy.prototypeIndex = kind;
            copy.position = new Vector3((at.x - corner.x) / TileSize, (at.y - corner.y) / (size.y + Sunk), (at.z - corner.z) / TileSize);
            tileOf[i] = tile;
            if (whole)
            {
                localOf[i] = tile.Building.Count;
                tile.Building.Add(copy);
                if (!touched.Contains(tile))
                {
                    touched.Add(tile);
                }
            }
            else
            {
                localOf[i] = tile.Data.treeInstanceCount;
                tile.Data.SetTreeInstances(Append(tile.Data.treeInstances, copy), false);
                MarkDirty(tile);
            }

            Count++;
        }

        foreach (Tile tile in touched)
        {
            tile.Data.SetTreeInstances(tile.Building.ToArray(), false);
            tile.Building.Clear();
            // Made with its trees: the collider is switched on only now, so it builds them once.
            tile.Collider.enabled = true;
        }

        builtCount = count;
    }

    private static TreeInstance[] Append(TreeInstance[] trees, TreeInstance added)
    {
        var grown = new TreeInstance[trees.Length + 1];
        System.Array.Copy(trees, grown, trees.Length);
        grown[trees.Length] = added;
        return grown;
    }

    private Tile TileAt(Vector3 at, float height, float baseY, out Vector3 corner)
    {
        int x = Mathf.FloorToInt(at.x / TileSize), z = Mathf.FloorToInt(at.z / TileSize);
        corner = new Vector3(x * TileSize, baseY - Sunk, z * TileSize);
        long key = ((long)x << 32) ^ (uint)z;
        if (tiles.TryGetValue(key, out Tile tile))
        {
            return tile;
        }

        if (holder == null)
        {
            holder = new GameObject("Painted Colliders").transform;
            holder.SetParent(transform, false);
        }

        // Its own ground lies flat, Sunk metres under the terrain's lowest, where nothing goes, so only its trees and rocks are met.
        // (Holes would do it, but a TerrainData drops every tree standing on a hole.)
        var data = new TerrainData { name = $"Painted Colliders {x},{z}", heightmapResolution = 33 };
        data.size = new Vector3(TileSize, height + Sunk, TileSize);
        data.treePrototypes = tilePrototypes;
        var go = new GameObject($"Tile {x},{z}");
        go.layer = terrain.gameObject.layer;
        go.transform.SetParent(holder, false);
        go.transform.position = corner;
        var collider = go.AddComponent<TerrainCollider>();
        tileColliders.Add(collider);
        collider.enabled = false;
        collider.terrainData = data;
        tile = new Tile { Collider = collider, Data = data };
        tiles[key] = tile;
        return tile;
    }

    private void DestroyTiles()
    {
        foreach (Tile tile in tiles.Values)
        {
            tileColliders.Remove(tile.Collider);
            if (tile.Data != null)
            {
                Destroy(tile.Data);
            }
        }

        tiles.Clear();
        dirty.Clear();
        if (holder != null)
        {
            Destroy(holder.gameObject);
            holder = null;
        }
    }
}
