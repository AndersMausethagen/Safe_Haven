using UnityEngine;

/// <summary>
/// Shows a floating number whenever the Damageable on this object is hit. The numbers come from the scene's
/// PrefabPool rather than living under the target, so they finish their animation even when the hit destroys it.
/// </summary>
[RequireComponent(typeof(Damageable))]
[OnAFriendsCopy(CopyRule.Same, "shows the blows struck here")]
public sealed class DamageNumberSpawner : MonoBehaviour
{
    [SerializeField] private DamageNumber prefab;
    [Tooltip("Height above the target's pivot where numbers appear, in meters.")]
    [SerializeField] private float height = 2.2f;
    [Tooltip("Random sideways offset so quick hits don't stack on top of each other.")]
    [SerializeField, Min(0f)] private float spread = 0.4f;

    private Damageable damageable;
    // The number any spawner floats: for words over things that have none (a node's clean cut).
    private static DamageNumber anyPrefab;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession() => anyPrefab = null;

    /// <summary>Floats a word at a point in the world, using the floating number of any spawner in the game. False when there is none.</summary>
    public static bool ShowAt(Vector3 position, string text, Color color)
    {
        if (anyPrefab == null)
        {
            foreach (DamageNumberSpawner spawner in FindObjectsByType<DamageNumberSpawner>())
            {
                if (spawner.prefab != null)
                {
                    anyPrefab = spawner.prefab;
                    break;
                }
            }
        }

        if (anyPrefab == null)
        {
            return false;
        }

        PrefabPool.Spawn(anyPrefab, position, Quaternion.identity).ShowText(text, color);
        return true;
    }

    private void Awake()
    {
        damageable = GetComponent<Damageable>();
    }

    private void OnEnable()
    {
        damageable.Damaged += OnDamaged;
    }

    private void OnDisable()
    {
        damageable.Damaged -= OnDamaged;
    }

    private void OnDamaged(DamageInfo info, DamageResult result)
    {
        if (!GameOptions.DamageNumbers.On)
        {
            return;
        }

        if (prefab == null || result.Damage <= 0f)
        {
            return;
        }

        DamageNumber.Kind kind = KindOf(gameObject, info.Source != null ? info.Source.gameObject : null, Player.Current != null ? Player.Current.gameObject : null);
        float share = result.Damage / damageable.MaxHealth;
        // Blows of one kind in quick succession (a staff's fan, a flurry, a sweep's ticks) count up in one number.
        if (lastNumber != null && lastNumber.Owner == this && lastNumber.isActiveAndEnabled && lastKind == kind
            && Time.unscaledTime - lastNumberAt < MergeSeconds)
        {
            lastNumber.Add(result, share);
            lastNumberAt = Time.unscaledTime;
            return;
        }

        lastNumber = PrefabPool.Spawn(prefab, SpawnPoint(), Quaternion.identity);
        lastNumber.Show(result, kind, share, this);
        lastKind = kind;
        lastNumberAt = Time.unscaledTime;
    }

    /// <summary>Whose blow a number over <paramref name="target"/> shows: the player struck (Taken), the player's own blow (Mine), or
    /// someone else's.</summary>
    public static DamageNumber.Kind KindOf(GameObject target, GameObject source, GameObject localPlayer)
    {
        if (target != null && Player.IsPlayer(target))
        {
            return DamageNumber.Kind.Taken;
        }

        return source != null && localPlayer != null && source.transform.root == localPlayer.transform.root
            ? DamageNumber.Kind.Mine : DamageNumber.Kind.Others;
    }

    private const float MergeSeconds = 0.25f;
    private DamageNumber lastNumber;
    private DamageNumber.Kind lastKind;
    private float lastNumberAt = float.NegativeInfinity;

    /// <summary>Floats a word over the target, such as "Dodged".</summary>
    public void ShowText(string text, Color color)
    {
        if (prefab == null)
        {
            return;
        }

        // The same word again at once (two wolves' blows dodged together): one is read, two drawn over each other are not.
        if (text == lastWord && Time.unscaledTime - lastWordAt < SameWordSeconds)
        {
            return;
        }

        lastWord = text;
        lastWordAt = Time.unscaledTime;
        PrefabPool.Spawn(prefab, SpawnPoint(), Quaternion.identity).ShowText(text, color);
    }

    // What floats up close together steps upwards instead of landing on what is already there ("DDodged": the HUD review of
    // 2026-11-18); the sideways spread alone left them over each other.
    private const float StackSeconds = 0.6f;
    private const float StackStep = 0.35f;
    private const int MostStacked = 3;
    private const float SameWordSeconds = 0.35f;
    private float lastSpawnAt = float.NegativeInfinity;
    private int stacked;
    private string lastWord;
    private float lastWordAt = float.NegativeInfinity;

    // Words and numbers start above the creature's health bar: from just under it, "Dodged" was struck through by the
    // bar (the UI review of 2026-12-07).
    private const float AboveBar = 0.45f;
    private WorldHealthBar bar;
    private bool barLooked;

    private float StartHeight()
    {
        if (!barLooked)
        {
            barLooked = true;
            bar = GetComponentInChildren<WorldHealthBar>(true);
        }

        return bar != null ? Mathf.Max(height, bar.Height + AboveBar) : height;
    }

    private Vector3 SpawnPoint()
    {
        stacked = Time.unscaledTime - lastSpawnAt < StackSeconds ? (stacked + 1) % (MostStacked + 1) : 0;
        lastSpawnAt = Time.unscaledTime;
        Vector2 offset = Random.insideUnitCircle * spread;
        return transform.position + Vector3.up * (StartHeight() + stacked * StackStep) + new Vector3(offset.x, 0f, offset.y);
    }
}
