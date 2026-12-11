using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Notes in the playtest log when the player walks into a land beside the Haven and how long they stay (map-plan step 1.5: the walking
/// share and the lands entered, read off a run's log). The land is a flat rectangle in world metres (x, z), so remaking the land's
/// terrain leaves it working. Writes nothing else. Which lands were entered is kept across scene loads for the session (a raid's return
/// reloads home, and coming back is not a first visit).
/// </summary>
[DisallowMultipleComponent]
public sealed class LandTileLog : MonoBehaviour
{
    private const float CheckInterval = 1f;

    [Tooltip("The land's name in the log: \"Misty Woods\".")]
    [SerializeField] private string landName = "Land";
    [Tooltip("The land's ground in world metres: x and y are its west and south edges (x, z), width and height its size.")]
    [SerializeField] private Rect area = new Rect(500f, -500f, 1000f, 1000f);

    // The lands entered this session, by scene and name.
    private static readonly HashSet<string> Entered = new HashSet<string>();

    private bool inside;
    private float enteredAt;
    private float nextCheck;

    public string LandName => landName;
    public Rect Area => area;

    private string Key => gameObject.scene.path + "|" + landName;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetEntered() => Entered.Clear();

    /// <summary>Whether <paramref name="point"/> stands over <paramref name="land"/> (x, z), at any height.</summary>
    public static bool Over(Rect land, Vector3 point) => land.Contains(new Vector2(point.x, point.z));

    private void Update()
    {
        if (Time.time < nextCheck || Player.Current == null)
        {
            return;
        }

        nextCheck = Time.time + CheckInterval;
        bool now = Over(area, Player.Current.transform.position);
        if (now == inside)
        {
            return;
        }

        inside = now;
        if (inside)
        {
            enteredAt = Time.time;
            PlaytestLogger.Note(PlaytestLog.LandEntered, landName, 0, Entered.Add(Key) ? "first" : "again");
        }
        else
        {
            PlaytestLogger.Note(PlaytestLog.LandLeft, landName, Mathf.RoundToInt(Time.time - enteredAt));
        }
    }
}
