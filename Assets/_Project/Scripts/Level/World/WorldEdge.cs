using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The edge of the Haven's world (Docs/HavenWorldMapPlan_2026-12-11.md §6, step 4): a line in the thicket before the deep forest that the
/// player never crosses, however they move (a dodge, a blink, a blow). It is kept by the line itself, each frame after they have moved and
/// before the camera follows, not by invisible walls: arrows, the pointer, the camera and what is thrown meet nothing that isn't there.
/// Whoever is stopped slides along it, as along a wall. Horses, creatures and people keep to the NavMesh, which ends there too. The portal
/// says once what lies beyond. Laid by HavenWorldTiles; a scene without one has no such edge.
/// </summary>
[DefaultExecutionOrder(-150)] // after every mover's Update, before the cameras and the poses of the body
public sealed class WorldEdge : MonoBehaviour
{
    /// <summary>The journal's mark that the portal has told of the edge.</summary>
    public const string ToldMark = "edge:told";

    // Farther past the line than this, the player is set down on the ground inside it (a save from before the line) rather than moved.
    private const float Far = 3f;

    [Tooltip("The line, against the clock seen from above (x and z), the last point joined to the first. Laid by Make World Tiles.")]
    [SerializeField, HideInInspector] private List<Vector2> line = new List<Vector2>();

    private WorldOutline outline;
    private float nextWord;

    public static WorldEdge Current { get; private set; }

    public WorldOutline Outline => outline ??= new WorldOutline(line);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => Current = null;

    private void OnEnable() => Current = this;

    private void OnDisable()
    {
        if (Current == this)
        {
            Current = null;
        }
    }

    /// <summary>Lays the line (the editor's).</summary>
    public void Lay(IEnumerable<Vector2> points)
    {
        line = new List<Vector2>(points);
        outline = null;
    }

    /// <summary>A point of the world brought inside its edge (x and z; the height stays); as it is in a scene without one.</summary>
    public static Vector3 Keep(Vector3 point)
    {
        if (Current == null)
        {
            return point;
        }

        Vector2 kept = Current.Outline.Keep(new Vector2(point.x, point.z));
        return new Vector3(kept.x, point.y, kept.y);
    }

    private void LateUpdate()
    {
        Player player = Player.Current;
        if (player == null || Outline.Contains(new Vector2(player.transform.position.x, player.transform.position.z)))
        {
            return;
        }

        Vector3 at = player.transform.position, kept = Keep(at);
        if ((kept - at).sqrMagnitude < 0.0001f)
        {
            return; // on the line itself
        }

        if ((kept - at).sqrMagnitude > Far * Far)
        {
            if (Terrains.LandHeight(kept, out float ground))
            {
                kept.y = ground;
            }

            player.GetComponent<PlayerPersistence>().MoveTo(new PlayerPose(kept, player.transform.eulerAngles.y));
            return;
        }

        // In the saddle the horse keeps to the NavMesh, and the rider goes with it.
        if (player.TryGetComponent(out PlayerRiding riding) && riding.IsRiding)
        {
            return;
        }

        if (player.TryGetComponent(out CharacterController body) && body.enabled)
        {
            body.Move(kept - at);
        }
        else
        {
            player.transform.position = kept;
        }

        Tell(player);
    }

    // Once for a character, when they first come up against it; never over talk or a fight (asked again a little later then).
    private void Tell(Player player)
    {
        if (Time.unscaledTime < nextWord || HavenVisit.IsVisiting || !GameOptions.PortalVoice.On)
        {
            return;
        }

        nextWord = Time.unscaledTime + 2f;
        JournalRecord journal = GameSession.Progress.Journal;
        if (journal.HasNoticed(ToldMark) || !PortalLines.CanHear(player.gameObject) || DialogueBox.BarkWouldInterrupt || MonsterAI.AnyHuntingPlayerSide()
            || !PortalVoiceSettings.Current.TryPick(PortalMoment.WorldEdge, null, 0, false, out PortalVoiceLine word) || !PortalLines.Say(word.text))
        {
            return;
        }

        journal.NoteNoticed(ToldMark);
        PortalLines.Log(word.id, true, "the world's edge");
    }
}
