using UnityEngine;

/// <summary>
/// A torch that burns charcoal (the user, 2026-11-21: "Torches should need coal to work, it can automatically take from player or haven
/// inventory and automatically stops burning during the day. They start again when it gets dark"). At dusk each torch takes its night's
/// fuel (Per Night of Fuel) from the bag and the chests at home (MaterialPool), and burns until dawn: its light, its glow and the lit ground
/// night creatures keep out of (VisibilitySource). By day it is out. With nothing to burn it stays dark, and the Haven says how many stand
/// dark once a night. A scaffold or a ruin stays dark too. Which night it was fed for is saved, so a load at night doesn't charge it twice.
/// In a friend's Haven the torches burn as they look: the fuel is the host's to pay.
/// </summary>
[DisallowMultipleComponent]
public sealed class TorchFuel : MonoBehaviour, ISaveable
{
    private const float CheckSeconds = 0.5f;
    private const float Hysteresis = 0.06f;
    // An unfed torch asks the stores again only now and then: a ring of wall torches with no charcoal searched the bag and every
    // chest twice a second all night.
    private const float RetrySeconds = 8f;

    [Tooltip("What it burns: Charcoal.")]
    [SerializeField] private ItemDefinition fuel;
    [Tooltip("How much a night of burning takes.")]
    [SerializeField, Min(1)] private int perNight = 1;
    [Tooltip("The flame's light (switched off while out).")]
    [SerializeField] private GameObject flame;
    [Tooltip("The glowing flame mesh (hidden while out).")]
    [SerializeField] private Renderer glow;
    [Tooltip("Darkness (0 day, 1 night) at which it is lit; it goes out a little below it, so a wavering dusk doesn't blink it.")]
    [SerializeField, Range(0f, 1f)] private float lightAt = 0.35f;

    private static int warnedNight = -1;
    private static int darkCount;
    private static int darkCountNight = -1;
    private static int forecastNight = -1;
    private static readonly System.Collections.Generic.List<TorchFuel> torches = new System.Collections.Generic.List<TorchFuel>();
    // Warn while this many nights or fewer of charcoal are left (the systems review, 2026-11-21: say it before the light fails).
    private const int WarnWithNights = 2;

    private int fedNight = -1;
    private int countedDarkNight = -1;
    private float nextFeedTry;
    private bool lit = true;
    private float nextCheck;
    private VisibilitySource sight;
    private Construction building;

    // Entering Play doesn't reload scripts in this project: the last session's night counts go with it.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewPlaySession()
    {
        warnedNight = -1;
        darkCount = 0;
        darkCountNight = -1;
        forecastNight = -1;
        torches.Clear();
    }

    private void OnEnable() => torches.Add(this);

    private void OnDisable() => torches.Remove(this);

    /// <summary>True while it burns.</summary>
    public bool IsLit => lit;

    /// <summary>Every torch in the scene (the Keeper's view's light overlay).</summary>
    public static System.Collections.Generic.IReadOnlyList<TorchFuel> All => torches;

    /// <summary>How far its light reaches when it burns (its VisibilitySource), 0 without one.</summary>
    public float LightRadius => sight != null ? sight.Radius : 0f;

    /// <summary>False on a scaffold or a ruin: it never lights there, fed or not.</summary>
    public bool CanBurn => building == null || building.IsStanding;

    /// <summary>True once it is dark enough for it to be lit (its own Light At).</summary>
    public bool WantsLight => NightSettings.Darkness >= lightAt;

    /// <summary>How many torches found nothing to burn this night (0 for a night none went dark).</summary>
    public static int DarkTonight => darkCountNight == Night ? darkCount : 0;

    /// <summary>
    /// How many nights the fuel at hand (the bag and the chests at home) lasts every standing torch (the Keeper's view's forecast);
    /// int.MaxValue with no torch to feed. <paramref name="burning"/> is what they take a night, <paramref name="burnt"/> what they burn.
    /// </summary>
    public static int NightsLeft(out int burning, out ItemDefinition burnt)
    {
        burning = 0;
        burnt = null;
        foreach (TorchFuel torch in torches)
        {
            if (torch != null && torch.fuel != null && (torch.building == null || torch.building.IsStanding))
            {
                burnt ??= torch.fuel;
                burning += torch.fuel == burnt ? torch.perNight : 0;
            }
        }

        Player player = Player.Current;
        int have = burnt == null ? 0 : player != null ? MaterialPool.For(player.gameObject).Have(burnt)
            : GameSession.Stash != null ? GameSession.Stash.Items.Count(burnt) : 0;
        return NightsOf(have, burning);
    }

    /// <summary>Nights <paramref name="have"/> lasts at <paramref name="perNight"/> a night; int.MaxValue for none a night. Pure, for tests.</summary>
    public static int NightsOf(int have, int perNight) => perNight > 0 ? Mathf.Max(0, have) / perNight : int.MaxValue;

    /// <summary>True when tonight's fuel has been taken.</summary>
    public bool IsFed => fedNight == Night;

    public ItemDefinition Fuel => fuel;
    public int PerNight => perNight;

    /// <summary>The night it was last fed for (a wall torch's wall saves it: WallFittings).</summary>
    public int FedNight
    {
        get => fedNight;
        set => fedNight = value;
    }

    /// <summary>
    /// Which night it is: counted from dusk, not from dawn. The day count turns at 06:00 while a torch still burns into the morning,
    /// which charged it again at dawn (the review of 2026-11-21).
    /// </summary>
    public static int Night => GameSession.Here.DaysPassed - (AtmosphereConditions.Hour < 12f ? 1 : 0);

    private void Awake()
    {
        sight = GetComponent<VisibilitySource>();
        building = GetComponent<Construction>();
        nextCheck = Time.time + Random.value * CheckSeconds;
    }

    private void Start() => Show(Wanted());

    private void Update()
    {
        if (Time.time < nextCheck)
        {
            return;
        }

        nextCheck = Time.time + CheckSeconds;
        Show(Wanted());
    }

    // Lit at night, standing, and fed for this night (fed now if it can be).
    private bool Wanted()
    {
        float dark = NightSettings.Darkness;
        bool night = lit ? dark >= lightAt - Hysteresis : dark >= lightAt;
        if (!night || (building != null && !building.IsStanding))
        {
            return false;
        }

        if (HavenVisit.InHostsHaven)
        {
            return true;
        }

        if (IsFed)
        {
            return true;
        }

        if (Time.time < nextFeedTry)
        {
            return false;
        }

        nextFeedTry = Time.time + RetrySeconds;
        return TryFeed();
    }

    /// <summary>Takes tonight's fuel from the bag and the chests at home. False (and a word once a night) when there is none.</summary>
    public bool TryFeed()
    {
        if (fuel == null)
        {
            fedNight = Night;
            return true;
        }

        Player player = Player.Current;
        if (player != null && MaterialPool.For(player.gameObject).TrySpend(null, new[] { new ItemAmount(fuel, perNight) }))
        {
            fedNight = Night;
            StoreFlows.Used(fuel, perNight);
            ForecastOnce(player);
            return true;
        }

        if (darkCountNight != Night)
        {
            darkCountNight = Night;
            darkCount = 0;
        }

        // Each torch counts itself once a night, however often it asks again.
        if (countedDarkNight != Night)
        {
            countedDarkNight = Night;
            darkCount++;
        }

        if (warnedNight != Night && player != null && Place.AtHome)
        {
            // A moment later, so every torch has counted itself.
            warnedNight = Night;
            Invoke(nameof(SayDark), 1f);
        }

        return false;
    }

    // Once a night, after the first torch is fed: how many nights the charcoal at hand lasts all the torches, said while it is few.
    private void ForecastOnce(Player player)
    {
        if (forecastNight == Night || !Place.AtHome)
        {
            return;
        }

        forecastNight = Night;
        int burning = 0;
        foreach (TorchFuel torch in torches)
        {
            if (torch != null && torch.fuel == fuel && (torch.building == null || torch.building.IsStanding))
            {
                burning += torch.perNight;
            }
        }

        int left = MaterialPool.For(player.gameObject).Have(fuel);
        // This torch has paid tonight already; the others still take theirs from what is left.
        int nights = burning > 0 ? Mathf.Max(0, left - (burning - perNight)) / burning : int.MaxValue;
        if (nights <= WarnWithNights)
        {
            GameMessages.Post(nights == 0
                    ? $"The last {fuel.DisplayName} is burning: tomorrow some torches stay dark. Leave oak in the campfire to make more."
                    : $"{fuel.DisplayName} for {nights} more night{(nights == 1 ? "" : "s")}: {burning} a night for your torches. Leave oak in the campfire to make more.",
                MessageKind.Warning);
        }
    }

    private void SayDark()
    {
        HavenLog.Note($"{darkCount} torch{(darkCount == 1 ? "" : "es")} stood dark: nothing to burn.", "Lantern", transform.position);
        GameMessages.Post($"{darkCount} torch{(darkCount == 1 ? "" : "es")} stand{(darkCount == 1 ? "s" : "")} dark tonight: they burn {fuel.DisplayName}, taken from your bag or chests at dusk. Leave oak in the campfire to make more.",
            MessageKind.Warning);
    }

    private void Show(bool on)
    {
        if (on == lit)
        {
            return;
        }

        lit = on;
        if (flame != null)
        {
            flame.SetActive(on);
        }

        if (glow != null)
        {
            glow.enabled = on;
        }

        if (sight != null)
        {
            sight.enabled = on;
        }
    }

    public string SaveKey => "torch-fuel";

    [System.Serializable]
    private struct SavedState
    {
        public int fedNight;
    }

    public string CaptureState() => JsonUtility.ToJson(new SavedState { fedNight = fedNight });

    public void RestoreState(string state)
    {
        if (!string.IsNullOrEmpty(state))
        {
            fedNight = JsonUtility.FromJson<SavedState>(state).fedNight;
        }
    }
}
