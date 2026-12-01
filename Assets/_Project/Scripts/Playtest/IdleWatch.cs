using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

/// <summary>
/// A playtest probe (the user's list of 2026-11-30: "NPCs just stand still and stare", made measurable): watches the Haven's people for
/// a while and logs everyone free for shared work and doing nothing while work waits that they could take (a mark, a scaffold needing
/// hands, a dry plot, finished work at a bench nobody staffs). Started from the CLI or a test with <see cref="Begin"/>; writes
/// IdleWatch/IdleWatch.csv in the game's data folder and keeps a one-line <see cref="Summary"/>. Never saves the game, changes nothing it watches.
/// </summary>
public sealed class IdleWatch : MonoBehaviour
{
    private const float Every = 2f;

    private float until;
    private float nextLook;
    private int looks;
    private int peopleLooks;
    private int idleWhileWork;
    private readonly Dictionary<string, int> idleBy = new Dictionary<string, int>();
    private readonly StringBuilder csv = new StringBuilder("time,hour,who,activity,free,doing,why,marks,scaffolds,dry,waiting\n");

    /// <summary>The last watch's result in a line ("" before any).</summary>
    public static string Summary { get; private set; } = "";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => Summary = "";

    /// <summary>Watches for <paramref name="seconds"/> of game time (Play only). Returns false outside Play.</summary>
    public static bool Begin(float seconds)
    {
        if (!Application.isPlaying)
        {
            return false;
        }

        var watch = new GameObject("Idle Watch").AddComponent<IdleWatch>();
        watch.until = Time.time + Mathf.Max(1f, seconds);
        Summary = "watching";
        return true;
    }

    private void Update()
    {
        if (Time.time >= until)
        {
            Finish();
            return;
        }

        if (Time.time < nextLook)
        {
            return;
        }

        nextLook = Time.time + Every;
        looks++;
        int marks = 0;
        foreach (RingOrder ring in GameSession.Here.Rings)
        {
            marks += ring.IsMark ? 1 : 0;
        }

        int scaffolds = 0;
        foreach (BuildingObject building in BuildingObject.Active)
        {
            scaffolds += building != null && building.TryGetComponent(out Construction site) && site.Paid && site.WorkLeft > 0f ? 1 : 0;
        }

        int dry = 0;
        int waiting = 0;
        foreach (CraftingStation station in CraftingStation.Active)
        {
            StationQueue queue = station != null ? GameSession.Here.Workshops.Find(station.Id) : null;
            if (queue == null)
            {
                continue;
            }

            dry += station.Type == CraftingStationType.Farm && Fields.WantsWater(queue, FarmSettings.Current) ? 1 : 0;
            waiting += WorkerProduction.HasWorkToTakeBack(queue) ? 1 : 0;
        }

        bool work = marks + scaffolds + dry + waiting > 0;
        float hour = FindAnyObjectByType<DayNightCycle>() is DayNightCycle clock ? clock.Hour : -1f;
        foreach (ResidentLife life in ResidentLife.All)
        {
            if (life == null || !life.isActiveAndEnabled || !life.TryGetComponent(out ResidentNpc npc) || npc.Resident == null)
            {
                continue;
            }

            peopleLooks++;
            bool doing = life.IsBuilding || life.IsFelling || life.IsHauling || life.IsFetchingWater || life.IsTakingWorkBack;
            bool free = life.FreeForSharedWork();
            string why = KeeperReadouts.PersonWhy(npc.Record, life, out _) ?? "";
            bool idle = work && free && !doing && life.Activity == ResidentActivity.Work;
            if (idle)
            {
                idleWhileWork++;
                idleBy.TryGetValue(npc.Resident.DisplayName, out int count);
                idleBy[npc.Resident.DisplayName] = count + 1;
            }

            csv.Append(Time.time.ToString("0.0", CultureInfo.InvariantCulture)).Append(',')
                .Append(hour.ToString("0.00", CultureInfo.InvariantCulture)).Append(',')
                .Append(npc.Resident.DisplayName).Append(',').Append(life.Activity).Append(',').Append(free).Append(',').Append(doing).Append(',')
                .Append('"').Append(why.Replace("\"", "'")).Append('"').Append(',')
                .Append(marks).Append(',').Append(scaffolds).Append(',').Append(dry).Append(',').Append(waiting).Append('\n');
        }
    }

    private void Finish()
    {
        var who = new List<string>();
        foreach (KeyValuePair<string, int> one in idleBy)
        {
            who.Add($"{one.Key} {one.Value}");
        }

        Summary = $"{looks} looks, {peopleLooks} person-looks; free and idle at work while work waited: {idleWhileWork}"
                  + (who.Count > 0 ? $" ({string.Join(", ", who)})" : "");
        try
        {
            // Its own folder: the Playtests folder is for real runs' logs.
            string folder = Path.Combine(Application.persistentDataPath, "IdleWatch");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "IdleWatch.csv"), csv.ToString());
        }
        catch (System.Exception exception) when (exception is IOException || exception is System.UnauthorizedAccessException)
        {
            Debug.LogWarning($"IdleWatch: could not write its log ({exception.Message}).");
        }
        finally
        {
            // Gone either way: an error left it finishing (and failing) every frame (review 2026-12-01).
            Destroy(gameObject);
        }

        Debug.Log("IdleWatch: " + Summary);
    }
}
